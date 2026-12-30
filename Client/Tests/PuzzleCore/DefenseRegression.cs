using System;
using System.Collections.Generic;
using Battle.Pivot;
using Puzzle.Core;

/// <summary>실시간 진행과 기록 재계산이 같은 방어 결과를 내는지, 조작한 기록을 서버 검증이 걸러내는지 확인한다.</summary>
internal static class DefenseRegression
{
    /// <summary>세 가지 배포 규칙에서 입력 간격에 따른 유지 시간과 자동 연쇄·단발 매칭의 회복 금지를 검증한다.</summary>
    private static void CheckPivotDrain()
    {
        foreach (string name in new[] { "LinkMatchRule", "ThreeMatchRule", "TapMatchRule" })
        {
            string json = System.IO.File.ReadAllText(System.IO.Path.Combine(AppContext.BaseDirectory, name + ".json"));
            using System.Text.Json.JsonDocument document = System.Text.Json.JsonDocument.Parse(json);
            string settings = document.RootElement.GetProperty("pivotSettings").GetRawText();
            System.Text.Json.JsonSerializerOptions options = new System.Text.Json.JsonSerializerOptions { IncludeFields = true };
            PivotSettings pivot = System.Text.Json.JsonSerializer.Deserialize<PivotSettings>(settings, options);
            int idle = MeasurePivot(pivot, 0);
            int slow = MeasurePivot(pivot, 51);
            int steady = MeasurePivot(pivot, 50);
            int fast = MeasurePivot(pivot, 25);
            int fastest = MeasurePivot(pivot, 1);
            if (idle != 250 || slow != idle || steady <= slow || fast <= steady || fastest < fast || fastest >= 750)
            {
                throw new InvalidOperationException($"{name} 피벗 소진 틱 {idle}, {slow}, {steady}, {fast}, {fastest}");
            }
            Console.WriteLine($"{name} 피벗 소진 틱 (미입력, 51, 50, 25, 1틱 간격) {idle}, {slow}, {steady}, {fast}, {fastest}");
        }
    }

    /// <summary><paramref name="settings"/>로 발동한 뒤 <paramref name="interval"/>틱 간격으로 매칭해 소진 시각을 잰다. 0은 자동 연쇄만 발생한다.</summary>
    private static int MeasurePivot(PivotSettings settings, int interval)
    {
        PivotMode pivot = new PivotMode(true, settings);
        pivot.AdvanceTick(75, 1);
        int previous = pivot.GaugeUnits;
        int ticks = 0;
        while (pivot.IsActive && ticks < 1000)
        {
            ticks++;
            bool match = interval > 0 && ticks % interval == 0;
            pivot.AdvanceTick(10, match ? 1 : 0);
            if (match)
            {
                if (pivot.GaugeUnits >= previous)
                {
                    throw new InvalidOperationException("연속 매칭으로 이전 성공 시점 이상의 잔량 회복");
                }
                previous = pivot.GaugeUnits;
            }
        }
        return ticks;
    }

    private const int BoardSize = 6;
    private static readonly string[] _colors = { "A", "B", "C" };
    // 게임 데이터의 정찰병 수치를 대신하는 검증용 값이다.
    internal static readonly CardPivotRules TestPivot = new CardPivotRules
    {
        Archer = new CardPivotSetting { Effect = CardPivotEffect.AttackSpeed, Percent = 20 },
        Wall = new CardPivotSetting { Effect = CardPivotEffect.DamageReduction, Percent = 20 },
        Trap = new CardPivotSetting { Effect = CardPivotEffect.RechargeSpeed, Percent = 20 }
    };
    internal static readonly BlockadePenalty TestPenalty = new BlockadePenalty { BonusSeconds = 5, MaxBonusDamage = 2 };
    private static readonly BattleDefenseRules _rules = new BattleDefenseRules(GameSpec.LogicFramesPerSecond, 12, 3, 3, 5, 200, TestPivot, TestPenalty);

    /// <summary>양쪽 전장의 길이 끊긴 경기에서 실시간 결과와 서버의 양쪽 재계산을 대조한다.</summary>
    private static void CheckBlockedMatch()
    {
        ReplayData opponent = PlaySolo(11, 5);
        BattleDefenseSnapshot mine = CreateDefense(6);
        BattleDefenseSnapshot theirs = opponent.playerDefense;
        foreach (BattleDefenseSnapshot field in new[] { mine, theirs })
        {
            field.RouteLength = -1;
            for (int y = 0; y < field.Height; y++)
            {
                field.Cards.Add(new BattleDefenseSnapshot.PlacedCard
                {
                    UnitKey = "wall",
                    Cell = y * field.Width + 4,
                    MaxHealth = 10,
                    RemainingHealth = 1
                });
            }
        }
        ReplayData record = PlayMatch(29, 7, opponent, mine, out BattleDefenseResult player, out BattleDefenseResult rival);
        record.opponentDefense = theirs;
        Expect(BattleVerdict.Valid, record, opponent, "양쪽 봉쇄를 해제한 경기");
        BattleDefenseRules saved = BattleDefenseRules.ForReplay(record);
        if (player.Spawned == 0 || rival.Spawned == 0 ||
            !player.Matches(BattleDefenseReplay.Run(mine, record.playerFieldSummons, saved)) ||
            !rival.Matches(BattleDefenseReplay.Run(theirs, record.opponentFieldSummons, saved)))
        {
            throw new InvalidOperationException("양쪽 봉쇄의 저장 수치와 방어 재생 불일치");
        }
        record.playerFieldResult.Checksum++;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "봉쇄 판정 결과 변경");
    }

    /// <summary>한 판을 실시간 방식으로 진행해 기록을 만들고 재계산·변조·배치 순서 검증을 차례로 수행한다.</summary>
    internal static void Run()
    {
        CheckPivotDrain();
        // 60초 안에 양쪽에서 피벗을 발동하는 입력을 사용한다.
        ReplayData opponent = PlaySolo(11, 2);
        ReplayData record = PlayMatch(29, 2, opponent, CreateDefense(6), out BattleDefenseResult livePlayer, out BattleDefenseResult liveOpponent);
        if (livePlayer.Spawned == 0 || liveOpponent.Spawned == 0 || livePlayer.Defeated == 0 || livePlayer.Survivors == 0)
        {
            throw new InvalidOperationException("검증용 경기에서 소환·처치·생존이 모두 일어나지 않아 판정을 확인할 수 없음");
        }
        Expect(BattleVerdict.Valid, record, opponent, "정상 기록");
        CheckOpponentId(record, opponent);
        Expect(BattleVerdict.Valid, record, opponent, "같은 기록의 두 번째 재계산");
        BattleSimulation.Verify(record, Spec(record), opponent, Spec(opponent), _rules, true, out BattleDefenseResult player, out BattleDefenseResult rival);
        if (!player.Matches(livePlayer) || !rival.Matches(liveOpponent))
        {
            throw new InvalidOperationException("실시간 진행과 기록 재계산의 방어 결과 불일치");
        }
        Expect(BattleVerdict.Valid, PlaySolo(11, 5), null, "첫 기록 도전");
        CheckIndependentPivots(opponent);
        CheckExpandedDefense(opponent);
        CheckBlockedMatch();
        CheckTrapClock();
        CheckRandomSequence();
        CheckReturnReward();
        CheckRewardAssets();
        CheckCurrencySpending();
        CheckLegacyRandom(opponent);
        CheckLegacyDuration();
        CheckSameReplay(opponent);
        CheckTampering(record, opponent);
        CheckServerRules(record, opponent);
        CheckDefenseReplay(record, opponent);
        CheckCardOrder(record, opponent);
        CheckAttackArea();
    }

    /// <summary>경기 <paramref name="record"/>의 상대 ID를 <paramref name="opponent"/>와 대조하고 구형 기록의 빈 값 호환을 확인한다.</summary>
    private static void CheckOpponentId(ReplayData record, ReplayData opponent)
    {
        string id = opponent.recordId;
        record.opponentRecordId = "other";
        Expect(BattleVerdict.OpponentMismatch, record, opponent, "상대 ID 변경");
        record.opponentRecordId = "";
        Expect(BattleVerdict.OpponentMismatch, record, opponent, "상대 ID 누락");
        opponent.recordId = null;
        Expect(BattleVerdict.Valid, record, opponent, "ID가 없는 구형 상대");
        record.opponentRecordId = id;
        Expect(BattleVerdict.OpponentMismatch, record, opponent, "구형 상대 ID 추가");
        opponent.recordId = id;
    }

    /// <summary>골드와 다이아의 무료 우선 차감과 잔액 부족 시 원자성을 검사한다.</summary>
    private static void CheckCurrencySpending()
    {
        (ulong free, ulong paid, ulong cost, bool success, ulong freeLeft, ulong paidLeft)[] cases =
        {
            (10, 7, 0, true, 10, 7),
            (10, 7, 3, true, 7, 7),
            (10, 7, 10, true, 0, 7),
            (10, 7, 15, true, 0, 2),
            (0, 7, 7, true, 0, 0),
            (10, 7, 18, false, 10, 7),
            (10, 7, ulong.MaxValue, false, 10, 7),
            (1, ulong.MaxValue, ulong.MaxValue, true, 0, 1)
        };
        foreach ((ulong free, ulong paid, ulong cost, bool success, ulong freeLeft, ulong paidLeft) in cases)
        {
            bool spent = CurrencyBalance.TrySpend(free, paid, cost, out ulong remainingFree, out ulong remainingPaid);
            if (spent != success || remainingFree != freeLeft || remainingPaid != paidLeft)
            {
                throw new InvalidOperationException($"무료 {free}, 유료 {paid}, 비용 {cost}의 차감 결과 불일치");
            }
        }
    }

    /// <summary>보상 번호와 보유 재화의 대응, 개별 포인트의 대상 카드와 잘못된 키 거부를 검사한다.</summary>
    private static void CheckRewardAssets()
    {
        AssetType[] expected = { AssetType.None, AssetType.FreeGold, AssetType.PaidGold, AssetType.FreeDia,
            AssetType.PaidDia, AssetType.Life, AssetType.AllCardPoint, AssetType.CardPoint };
        for (int id = 0; id < expected.Length; id++)
        {
            if (((RewardType)id).ToAssetType() != expected[id])
            {
                throw new InvalidOperationException($"보상 번호 {id}의 적립 재화 불일치");
            }
        }
        if (RewardKey.Parse("all_CardPoint", out string common) != RewardType.AllCardPoint || common != null ||
            RewardKey.Parse("cardPoint/Prefab/LobbyTurtle", out string target) != RewardType.CardPoint || target != "Prefab/LobbyTurtle" ||
            RewardKey.Parse("cardPoint", out _) != RewardType.None || RewardKey.Parse("cardPoint/", out _) != RewardType.None ||
            ((RewardType)999).ToAssetType() != AssetType.None)
        {
            throw new InvalidOperationException("보상 종류 또는 대상 카드 식별 오류");
        }
    }

    /// <summary>마름모·직사각형·십자의 판정 칸과 방어선 버전별 공격 범위 복원·검증을 확인한다.</summary>
    private static void CheckAttackArea()
    {
        AttackArea diamond = AttackArea.Diamond(2);
        AttackArea upLeft = new AttackArea(AttackShape.Rect, 1, 0, 1, 0);
        AttackArea wide = new AttackArea(AttackShape.Rect, 2, 2, 1, 1);
        AttackArea cross = new AttackArea(AttackShape.Cross, 1, 1, 1, 1);
        bool shapes = !diamond.Contains(0, 0) && diamond.Contains(1, -1) && diamond.Contains(-2, 0) && !diamond.Contains(2, 1) &&
            upLeft.Contains(-1, -1) && upLeft.Contains(-1, 0) && upLeft.Contains(0, -1) && !upLeft.Contains(1, 0) && !upLeft.Contains(0, 1) &&
            wide.Contains(2, 1) && wide.Contains(-2, -1) && !wide.Contains(3, 0) && !wide.Contains(0, 2) &&
            cross.Contains(1, 0) && cross.Contains(0, -1) && !cross.Contains(1, 1) && wide.Columns == 5 && wide.Rows == 3;
        if (!shapes || !diamond.IsValid(19) || new AttackArea(AttackShape.Diamond, 2, 1, 2, 2).IsValid(19) || wide.IsValid(1))
        {
            throw new InvalidOperationException("공격 범위의 셀 판정 또는 검증 오류");
        }
        BattleDefenseSnapshot field = CreateDefense(5);
        BattleDefenseSnapshot.PlacedCard archer = field.Cards[0];
        AttackArea current = field.GetAttackArea(archer);
        field.Version = 2;
        // 셀 모양이 없던 버전 2는 사거리 반경의 마름모로 읽는다.
        AttackArea legacy = field.GetAttackArea(archer);
        bool legacyValid = field.IsValid();
        field.Version = BattleDefenseSnapshot.CurrentVersion;
        archer.ReachLeft = 0;
        bool brokenDiamond = field.IsValid();
        archer.AttackShape = (int)AttackShape.Rect;
        archer.ReachRight = 0;
        archer.ReachUp = 0;
        archer.ReachDown = 0;
        bool emptyAttacker = field.IsValid();
        if (!current.Contains(3, 0) || !legacy.Contains(0, 3) || legacy.Contains(2, 2) || !legacyValid || brokenDiamond || emptyAttacker)
        {
            throw new InvalidOperationException("방어선 버전별 공격 범위 복원 또는 검증 오류");
        }
    }

    /// <summary>현재 난수열이 다른 언어로 계산해 둔 기준값과 같은지 확인한다. 서버 이식본도 같은 값을 내야 한다.</summary>
    private static void CheckRandomSequence()
    {
        CheckSequence(42, 0, 1000, 741, 159, 278, 344, 38, 868);
        CheckSequence(-7, -50, 50, -8, -3, 40, -35, 6, 30);
        CheckSequence(0, int.MinValue, int.MaxValue, 1646307384, -294085015, -2033951465);
        PuzzleRandom random = new PuzzleRandom(5);
        int first = random.Next(0, 1000);
        random.SetSeed(5);
        if (random.Next(0, 1000) != first || random.Next(3, 3) != 3)
        {
            throw new InvalidOperationException("시드 재설정 또는 빈 범위의 난수 오류");
        }
    }

    /// <summary>복귀 정산이 사양의 예시 금액을 내고, 나눠서 정산해도 한 번에 정산한 것과 같은 합계와 이월값이 되는지 확인한다.</summary>
    private static void CheckReturnReward()
    {
        // 웨이브 하나에 30초 걸리는 배치로 1시간 비우면 120웨이브가 쌓이고, 구형 90초 대전의 미정산 4,500틱은 기존 비율로 15골드다.
        ReturnReward hour = new ReturnReward(3600, 3, 0, 90 * GameSpec.LogicFramesPerSecond, 30);
        if (hour.IdleUnits != 120 || hour.PuzzleGold != 15 || hour.IdleRemainder != 0 || hour.PendingPuzzleFrames != 0)
        {
            throw new InvalidOperationException("복귀 정산의 기준 금액 오류");
        }
        ReturnReward whole = new ReturnReward(10000, 7, 0, 1000, 3600);
        ReturnReward first = new ReturnReward(3333, 7, 0, 450, 3600);
        ReturnReward second = new ReturnReward(6667, 7, first.IdleRemainder, first.PendingPuzzleFrames + 550, 3600);
        if (whole.IdleUnits != 2 || whole.IdleRemainder != 2800 || first.IdleUnits + second.IdleUnits != whole.IdleUnits || second.IdleRemainder != whole.IdleRemainder ||
            first.PuzzleGold + second.PuzzleGold != whole.PuzzleGold || second.PendingPuzzleFrames != whole.PendingPuzzleFrames ||
            new ReturnReward(long.MaxValue, 0, 59, 0, 3600).IdleUnits != 0 || new ReturnReward(long.MaxValue, 1, 3599, 0, 3600).IdleUnits < 1)
        {
            throw new InvalidOperationException("복귀 정산의 이월 또는 분할 합계 오류");
        }
        // 게임 데이터 버전은 BOM과 줄바꿈 방식에 흔들리지 않고 내용이 바뀌면 달라진다.
        string version = GameDataVersion.Compute(new[] { "a\nb", "c", "d", "e" });
        if (version.Length != 64 || version != GameDataVersion.Compute(new[] { "\uFEFFa\r\nb", "c", "d", "e" }) ||
            version == GameDataVersion.Compute(new[] { "a\nb", "c", "d", "f" }) || version == GameDataVersion.Compute(new[] { "a\nbc", "", "d", "e" }))
        {
            throw new InvalidOperationException("게임 데이터 버전 계산 오류");
        }
        string fingerprint = GameDataVersion.BattleFingerprint("a\nb", "stage");
        if (fingerprint != GameDataVersion.BattleFingerprint("\uFEFFa\r\nb", "stage") ||
            fingerprint == GameDataVersion.BattleFingerprint("a\nb", "other") ||
            fingerprint == GameDataVersion.BattleFingerprint("other", "stage"))
        {
            throw new InvalidOperationException("규칙과 맵 지문 계산 오류");
        }
    }

    /// <summary><paramref name="seed"/>의 난수열이 <paramref name="min"/> 이상 <paramref name="max"/> 미만에서 <paramref name="expected"/> 순서로 나오는지 확인한다.</summary>
    private static void CheckSequence(int seed, int min, int max, params int[] expected)
    {
        PuzzleRandom random = new PuzzleRandom(seed);
        foreach (int value in expected)
        {
            int actual = random.Next(min, max);
            if (actual != value)
            {
                throw new InvalidOperationException($"시드 {seed} 난수열 불일치: 기대 {value}, 실제 {actual}");
            }
        }
    }

    /// <summary>난수열 버전이 없는 구형 기록이 당시 난수열로 재생되고, 현재 기록 <paramref name="current"/>와는 다른 보드가 되는지 확인한다.</summary>
    private static void CheckLegacyRandom(ReplayData current)
    {
        ReplayData legacy = PlaySolo(11, 5, true);
        Expect(BattleVerdict.UnsupportedRules, legacy, null, "구형 난수열로 새로 제출한 기록");
        Expect(BattleVerdict.Valid, PlayMatch(29, 7, legacy, CreateDefense(6), out _, out _), legacy, "구형 난수열 기록을 상대로 한 경기");
        if (legacy.randomVersion != 0 || legacy.ComputeInputHash() == current.ComputeInputHash())
        {
            throw new InvalidOperationException("구형 난수열 기록이 현재 기록과 구분되지 않음");
        }
        legacy.randomVersion = PuzzleRandom.CurrentVersion;
        Expect(BattleVerdict.ReplayMismatch, legacy, null, "난수열 버전 조작");
    }

    /// <summary>구형 90초 퍼즐은 기록 끝까지 재생되지만 현재 대전의 상대로는 선택할 수 없다.</summary>
    private static void CheckLegacyDuration()
    {
        ReplayData legacy = PlaySolo(11, GameSpec.BattleFrameCount);
        legacy.timeLimit = 90;
        legacy.frameCount = 4500;
        using ReplayRunner runner = ReplayRunner.TryCreate(legacy, Spec(legacy), out string error);
        if (runner == null || legacy.HasCompatibleBattleRules(legacy.pivotSettings))
        {
            throw new InvalidOperationException($"구형 대전 길이 판정 오류 {error}");
        }
        for (int frame = 0; frame < 4500; frame++)
        {
            runner.Advance();
        }
        if (!runner.ResultValid || runner.Frame != 4500)
        {
            throw new InvalidOperationException("구형 퍼즐 재생이 4,500틱에 완료되지 않음");
        }
    }

    /// <summary>같은 시드와 입력으로 다시 플레이한 기록이 <paramref name="first"/>와 같은 입력 해시와 점수를 내는지 확인한다.</summary>
    private static void CheckSameReplay(ReplayData first)
    {
        ReplayData second = PlaySolo(11, 2);
        if (second.finalScore != first.finalScore || second.ComputeInputHash() != first.ComputeInputHash() ||
            PlaySolo(12, 2).ComputeInputHash() == first.ComputeInputHash())
        {
            throw new InvalidOperationException("입력 해시가 같은 플레이를 식별하지 못함");
        }
    }

    /// <summary><paramref name="record"/>와 <paramref name="opponent"/>의 결과·규칙·상대·입력을 하나씩 바꿔 각각의 거부 사유를 확인한다.</summary>
    private static void CheckTampering(ReplayData record, ReplayData opponent)
    {
        record.playerFieldResult.Survivors--;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "생존 수 조작");
        record.playerFieldResult.Survivors++;

        record.opponentFieldResult.Checksum++;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "진행 검증값 조작");
        record.opponentFieldResult.Checksum--;

        record.CardPivot.Trap.Percent++;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "카드 피벗 배율 조작");
        record.CardPivot.Trap.Percent--;
        record.CardPivot.Wall.Effect = CardPivotEffect.AttackSpeed;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "카드 피벗 유형 조작");
        record.CardPivot.Wall.Effect = _rules.CardPivot.Wall.Effect;
        record.GhostAttack++;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "봉쇄 피해 조작");
        record.GhostAttack--;
        record.defenseRuleVersion--;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "이전 방어 판정으로 새 경기 제출");
        record.defenseRuleVersion++;
        record.ScoutHealth++;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "정찰병 체력 조작");
        record.ScoutHealth--;

        // 게임 데이터의 체력을 바꾸면 같은 입력에서도 전투 결과가 달라져야 한다.
        BattleDefenseRules tougher = new BattleDefenseRules(_rules.ScoutStepFrames, _rules.ScoutHealth * 3, 3, 3, 5, 200, TestPivot, TestPenalty);
        record.ScoutHealth = tougher.ScoutHealth;
        if (BattleSimulation.Verify(record, Spec(record), opponent, Spec(opponent), tougher, true, out _, out _) != BattleVerdict.DefenseMismatch)
        {
            throw new InvalidOperationException("정찰병 체력 데이터가 전투 결과에 반영되지 않음");
        }
        record.ScoutHealth = _rules.ScoutHealth;

        record.playerDefense.Cards[0].Attack += 100;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "내 카드 공격력 조작");
        record.playerDefense.Cards[0].Attack -= 100;

        // 기록의 상대 방어선은 상대 기록과 별개의 복사본이므로 한쪽만 약화시킬 수 있다.
        record.opponentDefense.Cards[0].Attack = 0;
        Expect(BattleVerdict.OpponentMismatch, record, opponent, "상대 방어선 약화");
        record.opponentDefense.Cards[0].Attack = opponent.playerDefense.Cards[0].Attack;

        Expect(BattleVerdict.OpponentMismatch, record, PlaySolo(12, 5), "다른 상대 기록으로 바꿔치기");

        // 임의의 탭은 빗나갈 수 있으므로 상대 전장에 첫 정찰병을 보낸 탭을 제거한다.
        ulong firstSummon = record.opponentFieldSummons.entries[0].frame;
        int removedIndex = record.inputs.FindLastIndex(input => input.frame <= firstSummon);
        InputRecord removed = record.inputs[removedIndex];
        record.inputs.RemoveAt(removedIndex);
        Expect(BattleVerdict.ReplayMismatch, record, opponent, "입력 삭제");
        record.inputs.Insert(removedIndex, removed);
        Expect(BattleVerdict.Valid, record, opponent, "원래 값으로 복구한 기록");
    }

    /// <summary>정상인 <paramref name="record"/>와 <paramref name="opponent"/>에서 서버 데이터와 어긋난 버전·피벗·퍼즐 종류·방어선 제거와 상대 재생 실패의 판정을 확인한다.</summary>
    private static void CheckServerRules(ReplayData record, ReplayData opponent)
    {
        record.numericRuleVersion = 0;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "구형 득점 규칙으로 제출");
        record.numericRuleVersion = ReplayData.CurrentNumericRuleVersion;

        record.comboRuleVersion = 0;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "구형 콤보 규칙으로 제출");
        record.comboRuleVersion = ReplayData.CurrentComboRuleVersion;

        record.pivotSettings.Capacity = 1;
        Expect(BattleVerdict.UnsupportedRules, record, opponent, "피벗 설정 조작");
        record.pivotSettings = CreatePivot();

        record.puzzleType = PuzzleType.ThreeMatch;
        Expect(BattleVerdict.InvalidRecord, record, opponent, "퍼즐 종류 조작");
        record.puzzleType = PuzzleType.TapMatch;

        // 방어선과 전투 결과를 함께 지워 감점을 피하려는 기록은 계정에 방어선이 있으면 거부한다.
        BattleDefenseSnapshot defense = record.playerDefense;
        record.playerDefense = null;
        record.hasDefenseResult = false;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "내 방어선 제거");
        BattleSummonTimeline playerSummons = record.playerFieldSummons;
        BattleSummonTimeline opponentSummons = record.opponentFieldSummons;
        record.playerFieldSummons = null;
        record.opponentFieldSummons = null;
        if (BattleSimulation.Verify(record, Spec(record), opponent, Spec(opponent), _rules, false, out _, out _) != BattleVerdict.Valid)
        {
            throw new InvalidOperationException("방어선이 없는 계정의 경기가 거부됨");
        }
        record.playerDefense = defense;
        record.hasDefenseResult = true;
        record.playerFieldSummons = playerSummons;
        record.opponentFieldSummons = opponentSummons;

        // 첫 기록의 방어선은 다음 도전자의 전장이 되므로 빠지거나 잘못된 배치, 전투 없는 기록의 소환 기록을 받지 않는다.
        ReplayData solo = PlaySolo(11, 5);
        solo.playerFieldSummons = new BattleSummonTimeline();
        solo.playerFieldSummons.Add(10, 1);
        Expect(BattleVerdict.DefenseMismatch, solo, null, "전투 없는 기록의 소환 기록");
        solo.playerFieldSummons = null;
        solo.playerDefense.Entrance = -1;
        Expect(BattleVerdict.InvalidRecord, solo, null, "첫 기록의 잘못된 방어선");
        solo.playerDefense = null;
        Expect(BattleVerdict.DefenseMismatch, solo, null, "첫 기록의 방어선 제거");

        // 서버 데이터가 바뀌어 상대 기록만 재현되지 않으면 제출자의 부정과 구분한다.
        GameSpec changed = Spec(opponent);
        changed.randomSeed++;
        if (BattleSimulation.Verify(record, Spec(record), opponent, changed, _rules, true, out _, out _) != BattleVerdict.OpponentReplayFailed)
        {
            throw new InvalidOperationException("상대 기록의 재생 실패가 따로 판정되지 않음");
        }
        Expect(BattleVerdict.Valid, record, opponent, "서버 규칙 검사 뒤 복구한 기록");
    }

    /// <summary><paramref name="record"/>의 방어선과 소환 기록만으로 퍼즐 없이 재생한 전장이 실시간 결과와 같고, 소환 기록 조작이 걸러지는지 확인한다.</summary>
    private static void CheckDefenseReplay(ReplayData record, ReplayData opponent)
    {
        BattleDefenseResult player = BattleDefenseReplay.Run(record.playerDefense, record.playerFieldSummons, _rules);
        BattleDefenseResult rival = BattleDefenseReplay.Run(record.opponentDefense, record.opponentFieldSummons, _rules);
        if (!player.Matches(record.playerFieldResult) || !rival.Matches(record.opponentFieldResult))
        {
            throw new InvalidOperationException("방어 리플레이가 실시간 경기의 전장 결과와 다름");
        }
        // 화면용으로 한 틱씩 진행해도 한 번에 끝까지 돌린 결과와 같아야 한다.
        BattleDefenseReplay stepped = new BattleDefenseReplay(record.playerDefense, record.playerFieldSummons, _rules);
        while (!stepped.IsComplete)
        {
            stepped.Advance();
        }
        if (!stepped.Field.Result.Matches(player) || stepped.Frame != GameSpec.BattleFrameCount)
        {
            throw new InvalidOperationException("방어 리플레이의 틱 단위 진행 결과가 다름");
        }

        List<ulong> pivots = record.playerFieldSummons.pivotFrames;
        if (pivots.Count == 0 || record.opponentFieldSummons.pivotFrames.Count == 0)
        {
            throw new InvalidOperationException("양쪽 보드의 카드 피벗 발동 기록 누락");
        }
        pivots[0]++;
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "피벗 전환 시점 조작");
        pivots[0]--;

        SummonRecord first = record.playerFieldSummons.entries[0];
        record.playerFieldSummons.entries[0] = new SummonRecord { frame = first.frame, count = first.count + 1 };
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "소환 기록 조작");
        record.playerFieldSummons.entries[0] = first;

        int lastIndex = record.opponentFieldSummons.entries.Count - 1;
        SummonRecord last = record.opponentFieldSummons.entries[lastIndex];
        record.opponentFieldSummons.entries.RemoveAt(lastIndex);
        Expect(BattleVerdict.DefenseMismatch, record, opponent, "소환 기록 삭제");
        record.opponentFieldSummons.entries.Add(last);
        Expect(BattleVerdict.Valid, record, opponent, "소환 기록을 복구한 기록");
    }

    /// <summary>카드 목록의 나열 순서만 뒤집은 <paramref name="record"/>가 같은 배치로 인정되고 같은 결과를 내는지 확인한다.</summary>
    private static void CheckCardOrder(ReplayData record, ReplayData opponent)
    {
        record.playerDefense.Cards.Reverse();
        record.opponentDefense.Cards.Reverse();
        Expect(BattleVerdict.Valid, record, opponent, "카드 나열 순서 변경");
    }

    /// <summary><paramref name="record"/>를 <paramref name="opponent"/>와 재계산한 판정이 <paramref name="expected"/>가 아니면 <paramref name="label"/>과 함께 알린다.</summary>
    private static void Expect(BattleVerdict expected, ReplayData record, ReplayData opponent, string label)
    {
        GameSpec opponentSpec = opponent == null ? null : Spec(opponent);
        BattleVerdict verdict = BattleSimulation.Verify(record, Spec(record), opponent, opponentSpec, _rules, true, out _, out _);
        if (verdict != expected)
        {
            throw new InvalidOperationException($"{label}: 기대 {expected}, 실제 {verdict}");
        }
    }

    /// <summary><paramref name="seed"/> 보드를 <paramref name="inputGap"/>틱마다 눌러 혼자 완주한 첫 기록을 만든다. <paramref name="legacyRandom"/>이면 구형 난수열로 플레이한다.</summary>
    private static ReplayData PlaySolo(int seed, int inputGap, bool legacyRandom = false)
    {
        IPuzzleBoard board = StartBoard(seed, out BattlePivotSession pivot, legacyRandom);
        BattleSimulation simulation = new BattleSimulation(board, pivot, null, CreateDefense(4), null, _rules);
        Play(board, simulation, inputGap);
        pivot.Dispose();
        ReplayData record = CreateRecord(board, seed, CreateDefense(4));
        if (legacyRandom)
        {
            record.randomVersion = 0;
        }
        return record;
    }

    /// <summary><paramref name="seed"/> 보드에서 <paramref name="inputGap"/>틱마다 입력해 <paramref name="defense"/>로 <paramref name="opponent"/>와 겨룬다.
    /// 내 결과 <paramref name="playerField"/>와 상대 결과 <paramref name="opponentField"/>를 기록에도 담는다.</summary>
    private static ReplayData PlayMatch(int seed, int inputGap, ReplayData opponent, BattleDefenseSnapshot defense,
        out BattleDefenseResult playerField, out BattleDefenseResult opponentField)
    {
        IPuzzleBoard board = StartBoard(seed, out BattlePivotSession pivot);
        ReplayRunner runner = ReplayRunner.TryCreate(opponent, Spec(opponent), out string error);
        if (runner == null)
        {
            throw new InvalidOperationException($"상대 기록 재생 준비 실패: {error}");
        }
        BattleSimulation simulation = new BattleSimulation(board, pivot, runner, defense, opponent.playerDefense, _rules);
        Play(board, simulation, inputGap);
        pivot.Dispose();
        if (!runner.IsComplete || !runner.ResultValid)
        {
            throw new InvalidOperationException("실시간 경기에서 상대 기록의 종료 틱 또는 점수 불일치");
        }
        runner.Dispose();
        playerField = simulation.PlayerField.Result;
        opponentField = simulation.OpponentField.Result;
        ReplayData record = CreateRecord(board, seed, defense);
        record.opponentDefense = CreateDefense(opponent.playerDefense.Cards[0].Attack);
        record.opponentRecordId = opponent.recordId;
        record.opponentInputHash = opponent.ComputeInputHash();
        record.hasDefenseResult = true;
        record.playerFieldResult = playerField;
        record.opponentFieldResult = opponentField;
        record.playerFieldSummons = simulation.PlayerFieldSummons;
        record.opponentFieldSummons = simulation.OpponentFieldSummons;
        return record;
    }

    /// <summary>플레이 화면처럼 틱 사이에 <paramref name="inputGap"/>틱마다 칸을 차례로 누르며 <paramref name="simulation"/>을 종료까지 진행한다.</summary>
    private static void Play(IPuzzleBoard board, BattleSimulation simulation, int inputGap)
    {
        for (int tick = 0; tick < GameSpec.BattleFrameCount; tick++)
        {
            if (tick % inputGap == 0)
            {
                int step = tick / inputGap;
                board.Input(new GridPos(step % BoardSize, step / BoardSize % BoardSize));
                board.InputEnd();
            }
            simulation.Advance();
        }
        if (board.State != BoardState.Finish || simulation.Frame != GameSpec.BattleFrameCount)
        {
            throw new InvalidOperationException("검증용 경기가 총 틱 수에 끝나지 않음");
        }
    }

    /// <summary><paramref name="seed"/>로 탭 매치 대전 보드를 열고 현재 피벗 규칙의 <paramref name="pivot"/>을 연결한다. <paramref name="legacyRandom"/>이면 구형 난수열을 쓴다.</summary>
    private static IPuzzleBoard StartBoard(int seed, out BattlePivotSession pivot, bool legacyRandom = false)
    {
        GameSpec spec = new GameSpec
        {
            mode = GameMode.Battle,
            randomSeed = seed,
            UseLegacyRandom = legacyRandom,
            rule = CreateRule(),
            blocks = CreateBlocks(),
            stageData = CreateStage()
        };
        spec.rule.timeLimit = GameSpec.BattleDurationSeconds;
        IPuzzleBoard board = new TapMatchPuzzleBoard();
        board.Initialize(spec);
        pivot = new BattlePivotSession(board, spec.mode, CreatePivot());
        return board;
    }

    /// <summary><paramref name="record"/>를 서버와 같은 방법으로 재생할 사양을 만든다.</summary>
    private static GameSpec Spec(ReplayData record)
    {
        GameSpec spec = ReplayRunner.BuildSpec(record, CreateRule(), CreateBlocks(), CreateStage());
        spec.pivotSettings = CreatePivot();
        return spec;
    }

    /// <summary>검증용 탭 매치 규칙을 만든다.</summary>
    private static RuleData CreateRule() => new RuleData { puzzleType = PuzzleType.TapMatch, boardShape = BoardShape.Quadrangle };

    /// <summary>주변 한 겹 파괴까지 켠 검증용 피벗 규칙을 만든다.</summary>
    private static PivotSettings CreatePivot() => new PivotSettings { SquareNeighborClear = true, RefillPercentPerRapidCombo = 15 };

    /// <summary>세 가지 색 블럭의 정의를 만든다.</summary>
    private static List<BlockData> CreateBlocks()
    {
        List<BlockData> blocks = new List<BlockData>();
        foreach (string id in _colors)
        {
            blocks.Add(new BlockData { blockId = id, inputType = new List<string> { "Swap", "Touch", "Link" } });
        }
        return blocks;
    }

    /// <summary>모든 칸이 세 색 중 하나를 시드 난수로 보충하는 6×6 스테이지를 만든다.</summary>
    private static StageData CreateStage()
    {
        StageData stage = new StageData { stage_width = BoardSize, stage_height = BoardSize, cells = new List<CellData>() };
        for (int y = 0; y < BoardSize; y++)
        {
            for (int x = 0; x < BoardSize; x++)
            {
                stage.cells.Add(new CellData
                {
                    x = x,
                    y = y,
                    block_id = _colors[(x / 2 + y) % _colors.Length],
                    cell_type = (int)CellType.Generator,
                    generator_block_ids = new List<string>(_colors)
                });
            }
        }
        return stage;
    }

    /// <summary>매칭이 잦은 <paramref name="opponent"/>의 피벗이 한 번만 입력한 내 방어선으로 넘어오지 않는지 확인한다.</summary>
    private static void CheckIndependentPivots(ReplayData opponent)
    {
        ReplayData match = PlayMatch(29, GameSpec.BattleFrameCount, opponent, CreateDefense(6), out _, out _);
        if (match.playerFieldSummons.pivotFrames.Count != 0 || match.opponentFieldSummons.pivotFrames.Count == 0)
        {
            throw new InvalidOperationException("피벗이 발동한 보드와 방어선이 다름");
        }
        Expect(BattleVerdict.Valid, match, opponent, "상대만 피벗을 발동한 경기");

        IPuzzleBoard board = StartBoard(11, out BattlePivotSession pivot);
        BattleSummonCounter counter = new BattleSummonCounter(board.Objective);
        ulong stop = BattleDefenseRules.StopFrame;
        BattleSummonTimeline boundary = new BattleSummonTimeline();
        boundary.Add(stop - 1, 1);
        if (!boundary.IsValid())
        {
            throw new InvalidOperationException("소환 종료 직전 틱을 거부함");
        }
        boundary.Add(stop, 1);
        if (boundary.IsValid())
        {
            throw new InvalidOperationException("소환 종료 틱에 신규 정찰병을 허용함");
        }
        if (counter.Take(stop, true) != 0 || counter.Take(stop + 1, false) != 0 ||
            counter.Timeline.pivotFrames.Count != 2 || !counter.Timeline.IsValid())
        {
            throw new InvalidOperationException("소환 중단 후에도 피벗 전환을 기록해야 함");
        }
        pivot.Dispose();
    }

    /// <summary>트랩 발동 직후와 초 경계에서 로비 공용 재충전 배지의 남은 초를 검증한다.</summary>
    private static void CheckTrapClock()
    {
        BattleDefenseSnapshot defense = CreateDefense(1);
        defense.Cards.RemoveAt(0);
        BattleDefenseSnapshot.PlacedCard trap = defense.Cards[0];
        BattleSummonField field = new BattleSummonField(defense, _rules);
        const int ticks = GameSpec.LogicFramesPerSecond;
        int triggered = -1;
        ulong next = ulong.MaxValue;
        int version = field.TrapVersion;
        int shown = 0;
        int updates = 0;
        for (int tick = 0; tick < 20 * ticks; tick++)
        {
            field.Advance((ulong)tick, tick == 0 ? 1 : 0);
            if (triggered < 0 && field.LastHits[trap.Cell].HasHit)
            {
                triggered = tick;
            }
            int expected = triggered < 0 ? 0 : Math.Max(0, trap.RechargeSeconds - (tick - triggered) / ticks);
            if (version != field.TrapVersion || field.TrapClock >= next)
            {
                version = field.TrapVersion;
                shown = field.RechargeSecondsLeft(trap.Cell, out next);
                updates++;
            }
            if (shown != expected || field.RechargeSecondsLeft(trap.Cell) != expected || field.IsTrapReady(trap.Cell) != (expected == 0))
            {
                throw new InvalidOperationException($"트랩 재충전 표시 불일치 {tick}틱");
            }
        }
        if (triggered < 0 || !field.IsTrapReady(trap.Cell) || updates != trap.RechargeSeconds + 1)
        {
            throw new InvalidOperationException("검증용 트랩이 발동과 재충전을 마치지 못함");
        }
    }

    /// <summary>확장 전의 <paramref name="opponent"/>와 30×15 방어선의 대전을 재현하고 범위 밖 좌표와 크기를 거부한다.</summary>
    private static void CheckExpandedDefense(ReplayData opponent)
    {
        BattleDefenseSnapshot defense = CreateDefense(5, 30, 15);
        defense.Cards[0].Cell = 449;
        if (defense.IsValid())
        {
            throw new InvalidOperationException("도착 구역에 카드가 허용됨");
        }
        defense.Version = 5;
        if (!defense.IsValid())
        {
            throw new InvalidOperationException("기존 단일 출구 기록 복원 실패");
        }
        defense.Version = BattleDefenseSnapshot.CurrentVersion;
        defense.Cards[0].Cell = 446;
        if (!defense.IsValid() || defense.Entrance != 210 || defense.Exit != 239)
        {
            throw new InvalidOperationException("확장된 방어선의 마지막 배치 칸 복원 실패");
        }
        ReplayData match = PlayMatch(29, 7, opponent, defense, out BattleDefenseResult player, out BattleDefenseResult rival);
        if (player.Spawned == 0 || rival.Spawned == 0)
        {
            throw new InvalidOperationException("크기가 다른 두 전장에 정찰병이 소환되지 않음");
        }
        Expect(BattleVerdict.Valid, match, opponent, "30×15 전장과 20×10 상대 기록의 양쪽 방어 결과");
        defense.Version = 2;
        if (defense.IsValid())
        {
            throw new InvalidOperationException("고정 크기 기록에서 확장 전장이 허용됨");
        }
        defense.Version = BattleDefenseSnapshot.CurrentVersion;
        defense.Cards[0].Cell = 450;
        if (defense.IsValid())
        {
            throw new InvalidOperationException("전장을 벗어난 카드가 허용됨");
        }
        defense.Cards[0].Cell = 446;
        defense.Height = int.MaxValue;
        if (defense.IsValid())
        {
            throw new InvalidOperationException("전장 크기 상한 검사 실패");
        }
    }

    /// <summary><paramref name="width"/>열 <paramref name="height"/>행 전장에 길막 유닛, 트랩과 공격력 <paramref name="archerAttack"/>의 사수를 둔다.</summary>
    private static BattleDefenseSnapshot CreateDefense(int archerAttack, int width = 20, int height = 10)
    {
        int entrance = width * ((height - 1) / 2);
        const int zoneColumns = 3;
        return new BattleDefenseSnapshot
        {
            Version = BattleDefenseSnapshot.CurrentVersion,
            SpawnZoneColumns = zoneColumns,
            ExitZoneColumns = zoneColumns,
            Width = width,
            Height = height,
            Entrance = entrance,
            Exit = entrance + width - 1,
            RouteLength = width - zoneColumns,
            Cards = new List<BattleDefenseSnapshot.PlacedCard>
            {
                new BattleDefenseSnapshot.PlacedCard
                {
                    UnitKey = "archer", IsRanged = true, Cell = entrance - width + 6, Attack = archerAttack, MaxHealth = 10, RemainingHealth = 10,
                    Range = 3, ReachLeft = 3, ReachRight = 3, ReachUp = 3, ReachDown = 3,
                    AttackIntervalFrames = GameSpec.LogicFramesPerSecond
                },
                new BattleDefenseSnapshot.PlacedCard
                {
                    UnitKey = "trap", Cell = entrance + 10, Attack = 4, MaxHealth = 10, RemainingHealth = 10,
                    StunSeconds = 2, RechargeSeconds = 3
                },
                new BattleDefenseSnapshot.PlacedCard
                {
                    UnitKey = "wall", Cell = entrance + 15, Attack = 1, MaxHealth = 10, RemainingHealth = 10, Range = 1
                }
            }
        };
    }

    /// <summary>종료한 <paramref name="board"/>의 입력과 점수, 시작 <paramref name="seed"/>, 내 <paramref name="defense"/>를 현재 형식의 완주 기록으로 묶는다.</summary>
    private static ReplayData CreateRecord(IPuzzleBoard board, int seed, BattleDefenseSnapshot defense)
    {
        ReplayData record = new ReplayData
        {
            formatVersion = ReplayData.CurrentFormatVersion,
            comboRuleVersion = ReplayData.CurrentComboRuleVersion,
            numericRuleVersion = ReplayData.CurrentNumericRuleVersion,
            mode = GameMode.Battle,
            timeLimit = GameSpec.BattleDurationSeconds,
            frameCount = GameSpec.BattleFrameCount,
            finalScore = board.Objective.CurrentScore,
            puzzleType = PuzzleType.TapMatch,
            ruleAddress = "TapMatchRule",
            stageAddress = "Stage",
            randomSeed = seed,
            randomVersion = PuzzleRandom.CurrentVersion,
            inputs = board.GetRecordedInputs(),
            inputEnds = board.GetRecordedInputEnds(),
            pivotSettings = CreatePivot(),
            playerDefense = defense,
            recordId = $"record-{seed}"
        };
        _rules.WriteTo(record);
        return record;
    }
}
