using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Puzzle.Core;
using Board = LobbyDefenseBoard;

/// <summary>실제 카드 데이터와 배치를 사용해 치료, 특성 발동, 저장 복원과 대전 재생을 확인한다.</summary>
internal static class CardRegression
{
    /// <summary><paramref name="passed"/>를 만족하지 않으면 <paramref name="caseName"/>을 보고한다.</summary>
    private static void Check(bool passed, string caseName)
    {
        if (!passed)
        {
            throw new InvalidOperationException(caseName);
        }
    }

    /// <summary>카드 목록을 초기화한 뒤 배포 문구와 실제 게임 규칙을 읽어 검증한다.</summary>
    internal static void Run()
    {
        string dir = AppContext.BaseDirectory;
        if (!LobbyUnit.IsLoaded)
        {
            Check(LobbyUnit.TryInitialize(File.ReadAllText(Path.Combine(dir, "LobbyUnitCatalog.xml")), out string loadError), loadError);
        }
        Check(LobbyStageRules.TryParse(File.ReadAllText(Path.Combine(dir, "LobbyStageRules.xml")), out LobbyStageRules rules, out string error), error);
        Check(LocalizationTable.TryParse(File.ReadAllText(Path.Combine(dir, "Localization.xml")), out LocalizationTable text, out error), error);
        CheckHaste(rules, true);
        CheckHaste(rules, false);
        CheckWaveTargets(rules, false);
        CheckWaveTargets(rules, true);
        CheckRecovery(rules);
        long midnight = 15 * 3600;
        Check(SpendingCosts.NextShopReset(midnight - 1) == midnight &&
            SpendingCosts.NextShopReset(midnight) == midnight + 86400 &&
            SpendingCosts.ShopDay(midnight) == SpendingCosts.ShopDay(midnight - 1) + 1, "한국 자정 상점 갱신 예약");
        string prices = File.ReadAllText(Path.Combine(dir, "SpendingCosts.xml"));
        Check(SpendingCosts.TryParse(prices, out SpendingCosts costs, out error), error);
        System.Xml.Linq.XDocument table = System.Xml.Linq.XDocument.Parse(prices);
        System.Xml.Linq.XElement reward = table.Root.Element("PuzzleReward");
        reward.SetAttributeValue("retryGold", "-1");
        Check(!SpendingCosts.TryParse(table.ToString(), out _, out _), "음수 완주 보상 거절");
        reward.SetAttributeValue("retryGold", "0");
        Check(SpendingCosts.TryParse(table.ToString(), out SpendingCosts free, out _) &&
            free.RetryGold == 0 && free.LifeReferenceGold == costs.LifeReferenceGold, "무료 재도전 보상만 끄기");
        table.Root.Element("CardDraw").SetAttributeValue("gold", ulong.MaxValue);
        Check(SpendingCosts.TryParse(table.ToString(), out SpendingCosts high, out _) &&
            high.TryGetDrawCost(1, out ulong price) && price == ulong.MaxValue &&
            !high.TryGetDrawCost(5, out _) && !high.TryGetDrawCost(10, out _), "묶음 구매 금액 초과 거절");
        table.Root.Element("Shop").Element("Item").SetAttributeValue("id", ulong.MaxValue);
        Check(!SpendingCosts.TryParse(table.ToString(), out _, out _), "범위를 벗어난 상품 번호 거절");
        costs.Apply();
        CheckPlacedMaterials(rules);
        CheckRetry(rules, 4);
        CheckRetry(rules, 5);
        CheckBlockadeContact(rules);
        CheckAttackBonus(rules);
        foreach (string language in new[] { "ko", "en" })
        {
            // 두 문구에 예전 체력 자리표시자가 남으면 실제 화면에서도 서식 오류가 난다.
            string changes = string.Format(text.Get(language, "heal.changes"), 31, 30);
            string stats = string.Format(text.Get(language, "inv.card_stats"), 17, 24);
            Check(changes.Contains("31") && changes.Contains("30"), language + " 회복약 수량");
            Check(stats.Contains("17") && stats.Contains("24"), language + " 카드 능력치");
        }
        HashSet<UnitTrait> traits = new HashSet<UnitTrait>();
        foreach (LobbyUnit unit in LobbyUnit.Catalog)
        {
            if (unit.AttackIntervalFrames == 0)
            {
                Check(unit.Trait == UnitTrait.None, unit.Key);
                continue;
            }
            Check(unit.Trait != UnitTrait.None && traits.Add(unit.Trait), unit.Key);
            foreach (string language in new[] { "ko", "en" })
            {
                foreach (string key in new[] { unit.Name + ".trait", unit.Name + ".hint", "trait.caption", "heal.ask" })
                {
                    Check(text.Get(language, key) != key, language + key);
                }
            }
            CheckBasicAttack(rules, unit);
            CheckBattle(rules, unit);
        }
        Check(traits.Count == 19, "공격 유닛별 고유 특성 누락");
        Console.WriteLine("방치형 반복 전투, 카드 체력·치료와 19종의 공격·특성 발동, 번역, 전장 복원·재생 검증 통과");
    }

    /// <summary><paramref name="rules"/>의 일반 도전과 정비 전투(<paramref name="idle"/>)에서 소환 시각이 같은 두 웨이브의 표적을 구별한다.</summary>
    private static void CheckWaveTargets(LobbyStageRules rules, bool idle)
    {
        Board board = new Board(rules, 1, null);
        int cell = board.Entrance - board.Width + 3;
        Place(board, cell + 1, "Rabbit");
        Place(board, cell, "Prefab/LobbyRoster/ChickEgg");
        // 1단계 첫 두 마리가 사라진 뒤 6초째 세 번째 적을 출현 즉시 처치한다.
        Board.Progress state = board.Save;
        state.Monsters.Clear();
        state.Seconds = 5;
        state.Spawned = 2;
        if (idle)
        {
            state.Result = Board.StageResult.TimedOut;
            state.IdleSpawned = 2;
            state.IdleTime = 5;
            state.IdleLastSpawnTime = 3;
        }
        else
        {
            state.StageTime = 5;
            state.LastSpawnTime = 3;
        }
        board = new Board(rules, 1, state);
        board.Tick();
        Board.Monster previous = board.Defeated.Single();
        Board.Monster next = board.Monsters.Single();
        Check(previous.SpawnSecond == next.SpawnSecond && board.CompletedWaves == 1, "같은 초에 웨이브 교체");
        // 두 사수의 사거리 안에서 새 표적과 같은 표적에 대한 첫 두 사격의 차이를 측정한다.
        next.Cell = previous.Cell;
        next.Health = next.MaxHealth = 100;
        next.Stun = 2;
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        Board.Progress saved = JsonSerializer.Deserialize<Board.Progress>(JsonSerializer.Serialize(state, options), options);
        Check(saved.TryRestoreLayout(rules), "웨이브 경계 복원");
        Board restored = new Board(rules, 1, saved);
        board.Tick();
        restored.Tick();
        Check(next.Health == 100 - 22 - 6, $"새 표적의 병아리 첫 공격 누락 (정비 {idle})");
        Check(board.CardAt(cell + 1).Skill.NextShot == 410, $"새 표적에 토끼 연속 사격 적용 (정비 {idle})");
        board.Tick();
        restored.Tick();
        Check(next.Health == 100 - 22 - 6 - 22, "같은 표적의 병아리 일반 공격 두 번");
        Check(JsonSerializer.Serialize(state, options) == JsonSerializer.Serialize(saved, options), "웨이브 전환 후 복원 결과 불일치");
    }

    /// <summary><paramref name="rules"/>의 1초 주기 아군에게 <paramref name="frogFirst"/> 순서와 관계없이 두 번 가속이 적용되는지 확인한다.</summary>
    private static void CheckHaste(LobbyStageRules rules, bool frogFirst)
    {
        Board board = new Board(rules, 1, null);
        int left = board.Entrance + 7 + board.Width;
        string frog = LobbyUnit.Catalog.Single(unit => unit.Trait == UnitTrait.Haste).Key;
        string crab = LobbyUnit.Catalog.Single(unit => unit.Trait == UnitTrait.Claw).Key;
        Place(board, left, frogFirst ? frog : crab);
        Place(board, left + 1, frogFirst ? crab : frog);
        int ally = frogFirst ? left + 1 : left;
        BattleSummonField battle = new BattleSummonField(board.CaptureDefense(), new BattleDefenseRules(50, 80, 3, 3, 5, 200, DefenseRegression.TestPivot, rules.Penalty));
        const int second = GameSpec.LogicFramesPerSecond;
        for (int elapsed = 1; elapsed <= 6; elapsed++)
        {
            board.Tick();
            for (int tick = (elapsed - 1) * second; tick < elapsed * second; tick++)
            {
                battle.Advance((ulong)tick, 0);
            }
            long next = elapsed == 6 ? elapsed * second + 1 : elapsed * second + second / 2;
            Check(((ITraitField)board).StateAt(ally).NextShot == next, $"로비 가속 순서 {frogFirst}, {elapsed}초");
            Check(((ITraitField)battle).StateAt(ally).NextShot == next, $"대전 가속 순서 {frogFirst}, {elapsed}초");
        }
    }

    /// <summary><paramref name="rules"/>의 전투 중 배치 경고와 재료 소비 전후의 보유량·경로를 검증한다.</summary>
    private static void CheckPlacedMaterials(LobbyStageRules rules)
    {
        Board board = new Board(rules, 1, null);
        int direct = board.RouteLength;
        int cell = board.Entrance + 5;
        Place(board, cell, "Rabbit");
        Place(board, cell + 1, "Rabbit");
        LobbyCard first = board.CardAt(cell);
        LobbyCard second = board.CardAt(cell + 1);
        int total = board.Cards.Count;
        ulong cost = SpendingCosts.Current.CardFusionGold;
        board.Save.Gold = cost;
        Check(board.Started && !board.Finished && board.RouteLength > direct, "합성 전 우회 경로");
        Check(board.TryFuse(first, second) == null && !board.TrySalvage(first), "배치 경고 미확인");
        board.Save.Gold = cost - 1;
        Check(board.TryFuse(first, second, true) == null && board.CardAt(cell) == first &&
            board.CardAt(cell + 1) == second && board.Cards.Count == total, "잔액 부족 시 두 배치 보존");
        board.Save.Gold = cost;
        LobbyCard result = board.TryFuse(first, second, true);
        Check(result != null && result.Cell == -1 && board.Gold == 0 && board.Cards.Count == total - 1 &&
            !board.HasUnit(cell) && !board.HasUnit(cell + 1) && board.RouteLength == direct, "배치 합성과 경로 복원");
        Check(board.PlaceCard(cell, result) && board.TrySalvage(result, true), "합성 결과 재배치와 분해");
        Check(!board.HasUnit(cell) && board.RouteLength == direct && !board.TrySalvage(result, true) &&
            board.CardPointFor(result) == result.SalvageCardPoint, "분해 중복 방지와 경로 복원");
        Place(board, cell, "Trap");
        Check(board.TrySalvage(board.CardAt(cell), true) && !board.HasUnit(cell) &&
            board.RouteLength == direct, "트랩 분해 후 통행 유지");
    }

    /// <summary><paramref name="rules"/>에서 파괴·회수된 카드의 회복과 첫 클리어 보상을 확인한다.</summary>
    private static void CheckRecovery(LobbyStageRules rules)
    {
        Board wall = new Board(rules, 1, null);
        for (int row = 0; row < wall.Height; row++)
        {
            Place(wall, row * wall.Width + 4, "Prefab/LobbyRoster/ArmadilloAmber");
        }
        LobbyCard broken = wall.CardAt(wall.Entrance + 4);
        broken.RemainingHealth = 1;
        for (int seconds = 0; seconds < 10 && broken.Cell >= 0; seconds++)
        {
            wall.Tick();
        }
        Check(broken.Cell < 0 && broken.RemainingHealth == 0 && broken.NeedsTreatment && wall.HealthVersion > 0, "봉쇄 파괴와 체력 변경");
        Check(!wall.PlaceCard(wall.Entrance + 4, broken), "파괴 직후 재배치 금지");
        Board board = new Board(rules, 1, null);
        LobbyCard rabbit = board.Save.Cards.Single(card => card.UnitKey == "Rabbit");
        int cell = board.Entrance + 5;
        Check(board.PlaceCard(cell, rabbit), "최초 배치");
        board.Save.Result = Board.StageResult.Breached;
        board.Save.Escaped = 1;
        board.Save.Monsters.Clear();
        rabbit.RemainingHealth = 1;
        Check(board.TryRecall(rabbit) && rabbit.RecoveryEndUtc == 0 && rabbit.RemainingHealth == 1, "회수한 부상 보존");
        Check(board.Save.TryRestoreLayout(rules) && !board.PlaceCard(cell, rabbit), "저장 복원 후 부상 재배치 차단");
        Check(board.Save.Potions == 0 && !board.TryHeal(rabbit, 10), "신규 계정은 회복약 없이 시작");
        board.Save.Potions = 2;
        ulong stock = board.Save.Potions;
        Check(board.TryHeal(rabbit, 10) && rabbit.RemainingHealth == 11 && board.Save.Potions == stock - 1, "회복약 한 개 차감");
        if (rabbit.NeedsTreatment)
        {
            Check(!board.PlaceCard(cell, rabbit), "부분 치료 후 배치 거부");
            board.Save.Potions30 = 1;
            Check(board.TryHeal(rabbit, 30) && board.Save.Potions30 == 0, "30 회복약 사용");
        }
        Check(!board.TryHeal(rabbit, 10) && board.Save.Potions == stock - 1, "완치 후 재사용 차단");
        Check(LobbyUnit.Growth.ClearPotionPower(1) == 10 && LobbyUnit.Growth.ClearPotionPower(4) == 30 &&
            LobbyUnit.Growth.ClearPotionPower(7) == 50 && LobbyUnit.Growth.ClearPotionPower(10) == 100, "최초 클리어 회복약 종류");
        rabbit.RemainingHealth = 0;
        board.Save.Potions = 0;
        Check(!board.TryHeal(rabbit, 10) && !board.PlaceCard(cell, rabbit), "회복약 없이 부상과 배치 제한 유지");
        rabbit.RecoveryMaxHealth = rabbit.TotalHealth;
        rabbit.RecoveryEndUtc = 1900;
        board.Save.RecoveryVersion = 1;
        board.Save.MigrateRecovery(1000);
        int partial = rabbit.TotalHealth / 2;
        board.Save.MigrateRecovery(100000);
        Check(rabbit.RemainingHealth == partial && rabbit.RecoveryEndUtc == 0 && rabbit.NeedsTreatment, "구형 회복 이관은 한 번만 적용");
        board.Save.Potions100 = 1;
        Check(board.TryHeal(rabbit, 100) && board.PlaceCard(cell, rabbit), "인벤토리 치료 후 재배치");
        Board first = new Board(rules, 1, null);
        foreach (LobbyCard card in first.Cards)
        {
            int offset = 9;
            if (card.UnitKey == "Rabbit")
            {
                offset -= first.Width;
            }
            else if (card.UnitKey == "Trap")
            {
                offset += first.Width * 2;
            }
            Check(first.PlaceCard(first.Entrance + offset, card), "시작 카드 배치");
        }
        while (!first.Finished && first.RemainingTime > 0)
        {
            first.Tick();
        }
        Check(first.Monsters.Count == 0, "정비 중 유령이 배치 칸을 막음");
        first.Tick();
        Check(first.Cards.All(card => first.ContactAt(card.Cell).Target == null) && first.GhostExitSecond < 0,
            "정비 중 마지막 공격 또는 유령 퇴장 반복");
        Check(first.Cleared && first.Save.Potions == 1, "첫 클리어 보상 중복");
        CheckIdleCombat(first, rules);
    }

    /// <summary>클리어한 <paramref name="board"/>와 <paramref name="rules"/>로 복원한 전장의 반복 전투와 다음 도전을 대조한다.</summary>
    private static void CheckIdleCombat(Board board, LobbyStageRules rules)
    {
        int waves = board.IdleWaves;
        int completed = board.CompletedWaves;
        int stageTime = board.Save.StageTime;
        ulong potions = board.Save.Potions;
        ulong gold = board.Gold;
        Check(board.Monsters.Count > 0 && board.Save.IdleSpawned > 0, "정비 중 자동 소환 누락");
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        string saved = JsonSerializer.Serialize(board.Save, options);
        Board.Progress progress = JsonSerializer.Deserialize<Board.Progress>(saved, options);
        Check(progress.TryRestoreLayout(rules), "반복 전투 저장본 거부");
        Board restored = new Board(rules, 1, progress);
        for (int tick = 0; tick < 300 && board.CompletedWaves < completed + 4; tick++)
        {
            board.Tick();
            restored.Tick();
        }
        Check(board.CompletedWaves == completed + 4 && board.IdleWaves == waves && board.Gold > gold, "반복 처치 골드와 서버 방치 보상 분리");
        Check(board.Cleared && board.Stage == 1 && board.Save.StageTime == stageTime &&
            board.Save.Potions == potions, "정비 중 도전 결과 변경 또는 최초 보상 중복");
        Check(JsonSerializer.Serialize(board.Save, options) == JsonSerializer.Serialize(restored.Save, options),
            "반복 전투 복원 후 결과 불일치");
        board.Tick();
        Check(board.StartNextAttempt() && board.Stage == 2 && board.Save.IdleTime == 0 &&
            board.Monsters.Count == 1 && board.Save.Spawned == 1 && board.IdleWaves == waves, "도전 전환 시 적이나 보상 중복");
        Board failed = new Board(rules, 1, null);
        Place(failed, failed.Entrance + 3 * failed.Width + 5, "Prefab/LobbyTurtle");
        for (int second = 0; second < 75; second++)
        {
            failed.Tick();
        }
        Check(failed.Finished && !failed.Cleared && failed.IdleWaves == 0 && failed.Save.IdleTime > 0 &&
            failed.StartNextAttempt() && failed.Stage == 1, "돌파한 웨이브 적립 또는 재도전 오류");
    }

    /// <summary><paramref name="rules"/>에서 실패 후 <paramref name="idleSeconds"/>초 정비해도 트랩과 유령이 새 도전 기준으로 동작하는지 확인한다.</summary>
    private static void CheckRetry(LobbyStageRules rules, int idleSeconds)
    {
        Board board = new Board(rules, 1, null);
        int trap = board.Entrance + 3;
        Place(board, trap, "TrapFire");
        while (!board.Finished && board.RemainingTime > 0)
        {
            board.Tick();
        }
        Check(board.Save.Result == Board.StageResult.Breached, "불 트랩 단독 배치의 돌파 조건");
        for (int second = 0; second < idleSeconds; second++)
        {
            board.Tick();
        }
        Check(!board.IsCharged(trap), "정비 중 불 트랩 발동 누락");
        Place(board, board.Entrance + 10, "Prefab/LobbyRoster/BeaverLog");
        Check(board.StartNextAttempt() && board.IsCharged(trap), $"정비 {idleSeconds}초 후 트랩 재충전 이월");
        ulong gold = board.Gold;
        while (!board.Finished && board.RemainingTime > 0)
        {
            board.Tick();
            if (board.Save.StageTime == 4)
            {
                Check(!board.IsCharged(trap) && board.Gold == gold + rules.KillGold, "재도전 첫 적 처치 또는 재충전 누락");
            }
            if (board.Save.StageTime <= rules.GhostSpawnSeconds)
            {
                int expected = board.Save.StageTime == rules.GhostSpawnSeconds ? 1 : 0;
                Check(board.Monsters.Count(enemy => enemy.Ghost) == expected, $"정비 {idleSeconds}초 후 유령 소환 시각 오류");
            }
        }
        Check(board.Cleared, $"정비 {idleSeconds}초 후 같은 배치로 재도전 실패");
    }

    /// <summary><paramref name="rules"/>의 봉쇄 지점에서 산호게가 같은 초에 피해를 주고받으면 피격 동작을 우선하는지 확인한다.</summary>
    private static void CheckBlockadeContact(LobbyStageRules rules)
    {
        Board board = new Board(rules, 1, null);
        board.Save.Stage = 3;
        board.Save.HighestClearedStage = 2;
        int cell = board.Entrance + 4;
        for (int row = 0; row < board.Height; row++)
        {
            int target = row * board.Width + 4;
            Place(board, target, target == cell ? "Prefab/LobbyRoster/CrabCoral" : "Prefab/LobbyRoster/ArmadilloAmber");
        }
        LobbyCard crab = board.CardAt(cell);
        Board.Monster first = board.Monsters[0];
        for (int second = 0; second < 10; second++)
        {
            int health = crab.RemainingHealth;
            int enemyHealth = first.Health;
            board.Tick();
            if (crab.RemainingHealth < health && first.Health < enemyHealth)
            {
                Board.UnitContact contact = board.ContactAt(cell);
                Check(contact.Second == board.Seconds && contact.Defending && contact.Target == first,
                    "같은 초의 근접 공격이 봉쇄 피격 동작을 덮어씀");
                return;
            }
        }
        Check(false, "산호게의 동시 공격과 피격 미발생");
    }

    /// <summary><paramref name="rules"/>에서 공격 주기별 보정과 등급·강화·합성 원점 보존, 배틀 배치의 공격력을 확인한다.</summary>
    private static void CheckAttackBonus(LobbyStageRules rules)
    {
        foreach (LobbyUnit unit in LobbyUnit.Catalog)
        {
            Board board = new Board(rules, 1, null);
            int cell = board.Entrance + 6;
            Place(board, cell, unit.Key);
            LobbyCard card = board.CardAt(cell);
            card.Attack = 6;
            card.Defense = 3;
            if (unit.AttackIntervalFrames == 0)
            {
                Check(card.TotalAttack == unit.BaseAttack + 6, "트랩·방벽 원점 유지 " + unit.Key);
                continue;
            }
            card.AttackGrowth = 1;
            int expected = (int)Math.Round(6m * unit.AttackIntervalFrames / 60m, MidpointRounding.AwayFromZero);
            Check(card.AttackBonus == expected && card.TotalAttack == unit.BaseAttack + expected + 1, "공격 보정 " + unit.Key);
            Check(card.BonusTotal == 9 && card.StarCount == 1 && card.TotalDefense == unit.BaseDefense + 3, "등급·방어 보존 " + unit.Key);
            Check(board.CaptureDefense().Cards.Single().Attack == card.TotalAttack, "전장 공격력 " + unit.Key);
            LobbyCard fused = LobbyCard.CreateFusionResult(card, new LobbyCard { UnitKey = unit.Key }, 0);
            Check(fused.Attack == 6 && fused.AttackGrowth == 1 && fused.TotalAttack == card.TotalAttack, "합성 이중 보정 " + unit.Key);
        }
        Check(new LobbyCard { UnitKey = "Prefab/LobbyRoster/ChickEgg", Attack = 6 }.AttackBonus == 4 &&
            new LobbyCard { UnitKey = "Rabbit", Attack = 6 }.AttackBonus == 6 &&
            new LobbyCard { UnitKey = "Prefab/LobbyRoster/RhinoMelon", Attack = 6 }.AttackBonus == 12, "공격 보너스 초당 5");
        Console.WriteLine("공격 보너스 6점 검증 통과 — 병아리 +4, 토끼 +6, 코뿔소 +12, 초당 +5");
    }

    /// <summary><paramref name="rules"/>에서 공격 유닛 <paramref name="unit"/>이 직접 피해와 연출 정보를 함께 남기는지 확인한다.</summary>
    private static void CheckBasicAttack(LobbyStageRules rules, LobbyUnit unit)
    {
        Board board = new Board(rules, 1, null);
        int target = board.Entrance + 7;
        int cell = target + (unit.Area.Up > 0 ? board.Width : -board.Width);
        Place(board, cell, unit.Key);
        Board.Monster enemy = board.Monsters[0];
        enemy.Health = enemy.MaxHealth = 500;
        enemy.Stun = 10;
        enemy.Cell = target;
        if (unit.Visual == LobbyUnit.VisualStyle.TurtleRig)
        {
            enemy.Cell++;
            board.Tick();
            board.Tick();
            Check(enemy.Health == 500, "새싹거북 대각선 공격");
            enemy.Cell = target - board.Width;
        }
        for (int second = 0; second < 4 && enemy.Health == 500; second++)
        {
            board.Tick();
        }
        Board.UnitContact contact = board.ContactAt(cell);
        Check(enemy.Health < 500 && contact.Target == enemy && !contact.Defending &&
            contact.Second == board.Seconds, "직접 피해 또는 공격 동작 누락 " + unit.Key);
    }

    /// <summary><paramref name="board"/>의 <paramref name="cell"/>에 <paramref name="key"/> 한 장을 배치한다.</summary>
    private static void Place(Board board, int cell, string key)
    {
        LobbyCard card = new LobbyCard { UnitKey = key };
        Check(card.ResolveUnit(), key);
        card.Recover();
        board.Save.Cards.Add(card);
        Check(board.PlaceCard(cell, card), key);
    }

    /// <summary><paramref name="rules"/>로 만든 전장에서 <paramref name="unit"/>의 특성만 껐을 때 전투가 달라지는지 확인한다.</summary>
    private static void CheckBattle(LobbyStageRules rules, LobbyUnit unit)
    {
        Board board = new Board(rules, 1, null);
        int lane = board.Entrance + 7;
        int cell = lane + (unit.Area.Up > 0 ? board.Width : -board.Width);
        Place(board, cell, unit.Key);
        Place(board, cell + 1, "Rabbit");
        Place(board, lane, "Trap");
        BattleDefenseSnapshot defense = board.CaptureDefense();
        BattleDefenseSnapshot blank = board.CaptureDefense();
        BattleDefenseSnapshot.PlacedCard changed = blank.Cards.Single(card => card.Cell == cell);
        changed.Trait = UnitTrait.None;
        Check(defense.IsValid() && !BattleDefenseSnapshot.HasSameContent(defense, blank), "특성 변조 " + unit.Key);
        BattleSummonTimeline timeline = new BattleSummonTimeline();
        BattleDefenseRules battle = new BattleDefenseRules(50, 80, 3, 3, 5, 200, DefenseRegression.TestPivot, rules.Penalty);
        BattleSummonField live = new BattleSummonField(defense, battle);
        for (ulong frame = 0; frame < GameSpec.BattleFrameCount; frame++)
        {
            int count = frame < 800 && frame % 50 == 0 ? 2 : 0;
            if (count > 0)
            {
                timeline.Add(frame, count);
            }
            live.Advance(frame, count);
        }
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        BattleDefenseSnapshot saved = JsonSerializer.Deserialize<BattleDefenseSnapshot>(JsonSerializer.Serialize(defense, options), options);
        saved.Cards.Reverse();
        Check(live.Result.Matches(BattleDefenseReplay.Run(saved, timeline, battle)), "재생 불일치 " + unit.Key);
        Check(!live.Result.Matches(BattleDefenseReplay.Run(blank, timeline, battle)), "특성 발동 누락 " + unit.Key);
        blank.Version = 4;
        Check(!blank.IsValid(), "이전 배치에 특성 삽입");
        foreach (BattleDefenseSnapshot.PlacedCard card in blank.Cards)
        {
            card.Trait = UnitTrait.None;
        }
        Check(blank.IsValid(), "과거 배치 호환");
        for (int second = 0; second < 8; second++)
        {
            board.Tick();
        }
        Board.Progress progress = JsonSerializer.Deserialize<Board.Progress>(JsonSerializer.Serialize(board.Save, options), options);
        Check(progress.TryRestoreLayout(rules), "로비 저장 복원");
        Board restored = new Board(rules, 1, progress);
        for (int second = 0; second < 12; second++)
        {
            board.Tick();
            restored.Tick();
        }
        Check(JsonSerializer.Serialize(board.Save, options) == JsonSerializer.Serialize(restored.Save, options), "로비 재접속 불일치 " + unit.Key);
    }
}
