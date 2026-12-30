using System;
using System.Linq;
using Puzzle.Core;
using Board = LobbyDefenseBoard;

/// <summary>속성 트랩이 길과 적의 순서를 유지하면서 발동하는지 확인한다.</summary>
internal static partial class DefenseRouteRegression
{
    /// <summary><paramref name="board"/>를 <paramref name="second"/>초까지 진행한다.</summary>
    private static void Until(Board board, int second)
    {
        while (!board.Finished && board.Seconds < second)
        {
            board.Tick();
        }
        Require(board.Seconds == second, $"트랩 검사 중 {board.Seconds}초에 조기 종료");
    }

    /// <summary><paramref name="field"/> 시작 시 <paramref name="count"/>마리를 동시에 내보내고
    /// <paramref name="end"/> 프레임까지 진행한다.</summary>
    private static void Advance(BattleSummonField field, int count, int end)
    {
        for (int frame = 0; frame <= end; frame++)
        {
            field.Advance((ulong)frame, frame == 0 ? count : 0);
        }
    }

    /// <summary><paramref name="rules"/>의 로비와 <paramref name="battle"/>의 정찰병으로 배치 안내, 복원, 연계 피해와 동시 처치를 검사한다.</summary>
    private static void CheckElements(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        int[] visits = new int[board.Width * board.Height];
        LobbyCard fire = new LobbyCard { UnitKey = "TrapFire" };
        Require(board.PreviewCard(129, fire, out _) == 17 && board.TraceApproaches(true, visits, 129, fire) == 0 &&
            visits[129] == 1 && visits[189] == 0, "후속 적의 트랩 통과 경로");
        board.Save.Result = Board.StageResult.Cleared;
        Require(board.ApproachCount == 6, "클리어 뒤 정비 시 다음 도전 경로 누락");
        board.Save.Result = Board.StageResult.Active;
        board.Save.Stage = 2;
        Require(board.ApproachCount == 6 && board.PreviewCard(149, fire, out _) == 17 &&
            board.TraceApproaches(true, visits, 149, fire) == 0 && visits[149] == 1, "두 번째 웨이브의 여섯 번째 길 누락");
        LobbyCard rabbit = new LobbyCard { UnitKey = Rabbit };
        Require(board.PreviewCard(69, rabbit, out _) == 17 && board.TraceApproaches(true, visits, 69, rabbit) == 4, "기본 공격 기회 안내");
        foreach (int column in new[] { 5, 8 })
        {
            board = new Board(rules, 11, null);
            board.Save.Stage = 2;
            Place(board, 4, 5, "TrapWater");
            Place(board, column, 5, "TrapFire");
            BattleDefenseSnapshot snapshot = board.CaptureDefense();
            Board.Monster first = board.Monsters[0];
            Until(board, 4);
            Require(first.MaxHealth - first.Health == 3 && first.WetUntil == 8, "물 자체 피해와 젖음");
            Until(board, column);
            int damage = column == 5 ? 57 : 39;
            Require(first.MaxHealth - first.Health == damage && first.Cell == 79 + column, "물과 불의 연계 또는 만료 시각");
            BattleSummonField field = new BattleSummonField(snapshot, battle);
            BattleSummonField replay = new BattleSummonField(snapshot, battle);
            Advance(field, 1, 350);
            Advance(replay, 1, 350);
            Require(field.Result.Checksum == replay.Result.Checksum && (column == 5 ? field.Result.Defeated == 1 :
                field.Monsters.Single().Health == battle.ScoutHealth - damage), "배틀 물과 불 연계 재생");
        }
        CheckIce(rules, battle);
        CheckGroups(rules, battle);
        CheckElementTactics(rules);
        Console.WriteLine("속성 트랩 5종의 배치 안내·발동·연계·동시 처치·저장과 배틀 재생 검증 통과");
    }

    /// <summary><paramref name="rules"/>의 2스테이지에서 여섯 장의 능력치를 고정하고 마비 위치와 물·불의 순서만 바꾼다.</summary>
    private static int[] CheckElementTactics(LobbyStageRules rules)
    {
        int[] wins = new int[3];
        for (int seed = 1; seed <= 200; seed++)
        {
            for (int variant = 0; variant < wins.Length; variant++)
            {
                Board board = new Board(rules, seed, null);
                board.Save.Stage = 2;
                Require(board.PlaceCard(89, board.Cards.Single(card => card.UnitKey == "Prefab/LobbyTurtle")) &&
                    board.PlaceCard(68, board.Cards.Single(card => card.UnitKey == Rabbit)) &&
                    board.PlaceCard(variant == 0 ? 129 : 148, board.Cards.Single(card => card.UnitKey == Trap)), "2스테이지 시작 배치");
                foreach ((string key, int cell) in new[] { (Rabbit, 88), ("TrapWater", variant == 1 ? 156 : 155), ("TrapFire", variant == 1 ? 155 : 156) })
                {
                    LobbyCard card = new LobbyCard { UnitKey = key, Attack = 5, Defense = 5, Health = 5 };
                    card.Recover();
                    board.Save.Cards.Add(card);
                    Require(board.PlaceCard(cell, card), $"추가 배치 {key}");
                }
                while (!board.Finished && board.RemainingTime > 0)
                {
                    board.Tick();
                }
                if (board.Cleared)
                {
                    wins[variant]++;
                }
            }
        }
        Console.WriteLine($"2스테이지 200세트 클리어 수, 마비 (10,7) 물→불 {wins[0]}회, 마비 (9,8) 불→물 {wins[1]}회, 물→불 {wins[2]}회");
        Require(wins[2] > wins[1] && wins[2] > wins[0], "마비 배치와 젖음 순서의 이점 확인 필요");
        return wins;
    }

    /// <summary><paramref name="rules"/>에서 감속 중 복원한 적과 <paramref name="battle"/>에서 같은 길을 걷는 정찰병이 세 걸음만 느려진다.</summary>
    private static void CheckIce(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        LobbyCard ice = Place(board, 4, 5, "TrapIce");
        BattleDefenseSnapshot snapshot = board.CaptureDefense();
        BattleDefenseSnapshot changed = board.CaptureDefense();
        changed.Cards.Single().EffectValue++;
        Require(changed.IsValid() && !BattleDefenseSnapshot.HasSameContent(snapshot, changed), "감속 수치 변조 누락");
        changed.Version = 3;
        Require(!changed.IsValid(), "구형 기록에 속성 트랩 허용");
        changed.Version = 4;
        changed.Cards.Single().Effect = (TrapEffect)99;
        Require(!changed.IsValid(), "알 수 없는 속성 허용");
        Board legacy = new Board(rules, 11, null);
        Place(legacy, 4, 5, Trap);
        BattleDefenseSnapshot old = legacy.CaptureDefense();
        old.Version = 3;
        Require(old.IsValid(), "이전 마비 트랩 기록 거부");
        BattleSummonField field = new BattleSummonField(snapshot, battle);
        for (int second = 1; second <= 11; second++)
        {
            board.Tick();
            int end = (second - 1) * battle.ScoutStepFrames;
            for (int frame = Math.Max(0, end - battle.ScoutStepFrames + 1); frame <= end; frame++)
            {
                field.Advance((ulong)frame, frame == 0 ? 1 : 0);
            }
            if (second == 4)
            {
                board.Save.HasAwayBaseline = true;
                Require(board.Save.TryRestoreLayout(rules), "감속 중 복원 거부");
                board = new Board(rules, 11, board.Save);
            }
            if (second >= 4)
            {
                int cell = ice.Cell + (second == 11 ? 4 : (second - 4) / 2);
                Board.Monster first = board.Monsters[0];
                Require(first.Cell == cell && first.Stun == 0 && first.Health == first.MaxHealth - 4 &&
                    field.Monsters[0].Cell == cell && field.Monsters[0].Health == battle.ScoutHealth - 4, $"얼음 {second}초 이동과 피해");
            }
        }
    }

    /// <summary>같은 초의 교차 연쇄와 이동 차례 전 처치가 남기는 연출 정보를 확인한다.</summary>
    private static void CheckLightningContacts(LobbyStageRules rules)
    {
        Board board = new Board(rules, 11, null);
        board.Save.Stage = 5;
        Place(board, 4, 5, "TrapLightning");
        Place(board, 4, 6, "TrapLightning");
        Until(board, 4);
        Require(board.TrapHits.Count == 4, "두 발판의 교차 번개");
        Board.Monster[] struck = board.TrapHits.Select(hit => hit.Target).Distinct().ToArray();
        Require(struck.Length == 2, "교차 번개의 두 대상");
        foreach (Board.Monster target in struck)
        {
            Require(board.TrapHits.Count(hit => hit.Target == target && hit.Order == 0 && hit.Damage == 14) == 1 &&
                board.TrapHits.Count(hit => hit.Target == target && hit.Order == 1 && hit.Damage == 14) == 1 &&
                target.Health == target.HealthBeforeHit - 28, "같은 적의 첫 타격과 후속 번개 피해 분리");
        }
        board.Tick();
        Require(board.TrapHits.Count == 0, "다음 초로 넘어간 연쇄 기록");

        board = new Board(rules, 11, null);
        Place(board, 4, 5, "Trap");
        Place(board, 5, 5, "TrapLightning");
        Until(board, 7);
        Require(board.TrapHits.Count == 2 && board.TrapHits[1].Target.Health <= 0 &&
            board.TrapHits[1].Target.PreviousCell == board.TrapHits[1].Cell, "이동 전 연쇄 처치된 적의 출발 칸");
    }

    /// <summary><paramref name="rules"/>의 유령 제외, 연쇄 거리와 <paramref name="battle"/>의 동시 진입 순서·범위를 확인한다.</summary>
    private static void CheckGroups(LobbyStageRules rules, BattleDefenseRules battle)
    {
        CheckLightningContacts(rules);
        foreach (bool lightning in new[] { true, false })
        {
            Board board = new Board(rules, 11, null);
            LobbyCard trap = Place(board, 10, 5, lightning ? "TrapLightning" : "TrapMud");
            BattleDefenseSnapshot snapshot = board.CaptureDefense();
            Until(board, 9);
            Board.Monster[] enemies = board.Monsters.Where(enemy => !enemy.Ghost).ToArray();
            Board.Monster ghost = board.Monsters.Single(enemy => enemy.Ghost);
            ghost.Cell = trap.Cell + 1;
            enemies[1].Cell = trap.Cell + (lightning ? 2 : 1);
            enemies[2].Cell = trap.Cell + (lightning ? 4 : 2);
            ulong gold = board.Gold;
            board.Tick();
            Require(ghost.Cell == trap.Cell + 2 && ghost.Stun == 0, "유령을 속성 대상에 포함");
            if (lightning)
            {
                Require(board.Gold == gold + 3 * rules.KillGold && board.Defeated.Count == 3 && enemies.All(enemy => enemy.Health <= 0) &&
                    board.TrapHits.Count == 3, "이전 대상 기준 두 칸씩 번개 연쇄 처치");
                for (int order = 0; order < enemies.Length; order++)
                {
                    Require(board.TrapHits[order] == (TrapEffect.Lightning, trap.Cell, order, enemies[order], enemies[order].Cell, enemies[order].HealthBeforeHit),
                        "번개 연출의 발동 칸, 표적 순서와 피격 위치");
                }
            }
            else
            {
                Require(enemies[0].Stun == 1 && enemies[1].Cell == trap.Cell + 1 && enemies[1].Health == enemies[1].MaxHealth - 6 &&
                    enemies[2].Cell == trap.Cell + 3 && enemies[2].Health == enemies[2].MaxHealth, "진흙 인접 범위와 이동 정지");
            }
            BattleSummonField field = new BattleSummonField(snapshot, battle);
            System.Collections.Generic.Queue<(int Cell, BattleSummonField.CombatHit Hit, bool Extra)> hits = field.TrackHits();
            Advance(field, 4, 9 * battle.ScoutStepFrames);
            int damage = lightning ? 14 : 6;
            Require(hits.Count(entry => entry.Cell == trap.Cell && entry.Extra) == (lightning ? 2 : 3), "추가 피격 연출 대상 수");
            for (int index = 0; index < 4; index++)
            {
                int expected = battle.ScoutHealth - (lightning && index == 3 ? 0 : damage);
                int cell = trap.Cell - (!lightning && index > 0 ? 1 : 0);
                Require(field.Monsters[index].Health == expected && field.Monsters[index].Cell == cell, $"동시 진입 {index}번째 정찰병");
            }
            field = new BattleSummonField(snapshot, new BattleDefenseRules(battle.ScoutStepFrames, damage,
                battle.ScoutAttack, battle.GhostAttack, battle.GhostSeconds, battle.RangedDamagePercent, battle.CardPivot, battle.Penalty));
            Advance(field, 4, 9 * battle.ScoutStepFrames);
            Require(lightning ? field.Monsters.Single().Cell == trap.Cell && field.Monsters[0].Id == 4 :
                field.Result.Defeated == 4, "연속 처치 후 이동 순서");
        }
    }
}
