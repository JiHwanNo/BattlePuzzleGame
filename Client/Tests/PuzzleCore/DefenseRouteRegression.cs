using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Puzzle.Core;
using Board = LobbyDefenseBoard;

/// <summary>실제 카드와 스테이지로 만든 길을 로비 적과 배틀 정찰병이 따라가는지 검증한다.</summary>
internal static partial class DefenseRouteRegression
{
    private const string Wall = "Prefab/LobbyRoster/ArmadilloAmber";
    private const string Rabbit = "Rabbit";
    private const string Trap = "Trap";

    /// <summary>공격하지 않는 방벽으로 이동을 먼저 검사한 뒤 사수와 트랩의 효과를 비교한다.</summary>
    internal static void Run()
    {
        string dir = AppContext.BaseDirectory;
        string error;
        if ((!LobbyUnit.IsLoaded && !LobbyUnit.TryInitialize(File.ReadAllText(Path.Combine(dir, "LobbyUnitCatalog.xml")), out error)) ||
            !LobbyStageRules.TryParse(File.ReadAllText(Path.Combine(dir, "LobbyStageRules.xml")), out LobbyStageRules rules, out error) ||
            !BattleScoreRules.TryParse(File.ReadAllText(Path.Combine(dir, "BattleScoreRules.xml")), out BattleScoreRules battle, out error))
        {
            throw new InvalidOperationException(error);
        }
        CheckZones(rules, battle.Defense);
        CheckRepeatOverrides(rules, XElement.Load(Path.Combine(dir, "LobbyStageRules.xml")));
        CheckPirates(rules, XElement.Load(Path.Combine(dir, "LobbyStageRules.xml")));
        CheckCustomZones(dir, battle.Defense);
        CheckPaths(rules, battle.Defense);
        CheckDetour(rules);
        CheckBlockade(rules);
        CheckIsolatedEnemy(rules);
        CheckPenalty(rules, battle.Defense);
        CheckBattleBlockade(rules, battle.Defense);
        CheckCardPivot(rules, battle.Defense);
        CheckCombatEdges(rules, battle.Defense);
        CheckPivotData(rules, XDocument.Load(Path.Combine(dir, "BattleScoreRules.xml")));
        CheckBattleBreakthrough(rules, battle.Defense);
        CheckBattleGhosts(rules, battle.Defense);
        CheckBurnAfterDestruction(rules, battle.Defense);
        CheckTrap(rules, 0);
        CheckTrap(rules, 10);
        CheckBattleTrap(rules, battle.Defense);
        CheckElements(rules, battle.Defense);
        CheckTactics(rules);
        CheckTrapSupport(rules);
        CheckStarterTraps(rules);
        Console.WriteLine("로비와 배틀의 우회·봉쇄 해제·트랩 통과·재충전·사수 배치 효과 검증 통과");
    }

    /// <summary><paramref name="ok"/>가 거짓이면 실패한 <paramref name="scenario"/>를 알린다.</summary>
    private static void Require(bool ok, string scenario)
    {
        if (!ok)
        {
            throw new InvalidOperationException(scenario);
        }
    }

    /// <summary><paramref name="board"/>에 뽑기 편차가 없는 <paramref name="key"/>를 한 장 지급하고
    /// 1부터 세는 <paramref name="x"/>열 <paramref name="y"/>행에 놓는다. <paramref name="health"/>는 체력 보너스다.</summary>
    private static LobbyCard Place(Board board, int x, int y, string key, int health = 0)
    {
        LobbyCard card = new LobbyCard { UnitKey = key, Health = health };
        card.Recover();
        board.Save.Cards.Add(card);
        int cell = (y - 1) * board.Width + x - 1;
        int preview = board.PreviewCard(cell, card, out _);
        Require(board.PlaceCard(cell, card) && board.RouteLength == preview, $"배치와 미리보기 불일치 {key} ({x}, {y})");
        return card;
    }

    /// <summary><paramref name="board"/>의 <paramref name="x"/>열에서 <paramref name="gap"/>행만 비우고
    /// <paramref name="shooter"/>행에만 사수를 넣는다. 0이면 해당 행이 없다.</summary>
    private static void Barrier(Board board, int x, int gap, int shooter = 0)
    {
        for (int row = 1; row <= board.Height; row++)
        {
            if (row != gap)
            {
                Place(board, x, row, row == shooter ? Rabbit : Wall);
            }
        }
    }

    /// <summary><paramref name="root"/>에서 보정만 제거한 규칙과 <paramref name="rules"/>를 대조해 같은 편성의 다른 회차가 유지되는지 검사한다.</summary>
    private static void CheckRepeatOverrides(LobbyStageRules rules, XElement root)
    {
        XElement stages = root.Element("Stages");
        Dictionary<int, XElement> expected = stages.Elements("RepeatOverride").ToDictionary(row => (int)row.Attribute("stage"));
        Dictionary<string, int> healthByKind = root.Element("Enemies").Elements("Enemy")
            .ToDictionary(enemy => (string)enemy.Attribute("kind"), enemy => (int)enemy.Attribute("health"));
        stages.Elements("RepeatOverride").Remove();
        Require(LobbyStageRules.TryParse(root.ToString(), out LobbyStageRules original, out string error), error);
        for (int stage = 1; stage <= 100; stage++)
        {
            bool adjusted = expected.TryGetValue(stage, out XElement target);
            int seconds = adjusted ? (int)target.Attribute("timeLimit") : original.GetTimeLimit(stage);
            Require(rules.GetTimeLimit(stage) == seconds, $"{stage}단계 제한 시간 오류");
            Require(rules.GetEnemyCount(stage) == original.GetEnemyCount(stage) &&
                rules.GetStage(stage).FirstClearGold == original.GetStage(stage).FirstClearGold, $"{stage}단계 편성 또는 보상 변경");
            foreach (Board.EnemyKind kind in Enum.GetValues(typeof(Board.EnemyKind)))
            {
                int health = original.GetHealth(kind, stage);
                if (adjusted)
                {
                    long basic = healthByKind[kind.ToString()];
                    long grown = basic * (100L + (stage - 1) * rules.HealthPercentPerStage) / 100;
                    health = (int)Math.Clamp(grown * (int)target.Attribute("healthPercent") / 100, 1, int.MaxValue / 2);
                }
                Require(rules.GetHealth(kind, stage) == health, $"{stage}단계 {kind} 체력 보정 오류");
            }
        }
        XElement row = new XElement("RepeatOverride", new XAttribute("stage", original.StageCount + 1),
            new XAttribute("timeLimit", 300), new XAttribute("healthPercent", 100));
        stages.Add(row);
        Require(LobbyStageRules.TryParse(root.ToString(), out _, out error), error);
        stages.Add(new XElement(row));
        Require(!LobbyStageRules.TryParse(root.ToString(), out _, out _), "반복 단계 중복 허용");
        row.Remove();
        foreach ((string key, int value) in new[] { ("stage", original.StageCount), ("timeLimit", 0), ("healthPercent", 0) })
        {
            XElement invalid = new XElement(root);
            invalid.Element("Stages").Element("RepeatOverride").SetAttributeValue(key, value);
            Require(!LobbyStageRules.TryParse(invalid.ToString(), out _, out _), $"잘못된 반복 보정 {key} 허용");
        }
    }

    /// <summary><paramref name="dir"/>의 XML을 메모리에서 바꿔 비대칭 구역의 배치 수, 보유 한도와 <paramref name="battle"/>의 경로를 확인한다.</summary>
    private static void CheckCustomZones(string dir, BattleDefenseRules battle)
    {
        XElement root = XElement.Load(Path.Combine(dir, "LobbyStageRules.xml"));
        XElement layout = root.Element("DefenseBoard");
        layout.SetAttributeValue("spawnColumns", 2);
        layout.SetAttributeValue("exitColumns", 5);
        layout.SetAttributeValue("inventoryPercent", 125);
        Require(LobbyStageRules.TryParse(root.ToString(), out LobbyStageRules rules, out string error), error);
        Board board = new Board(rules, 1, null);
        int available = Enumerable.Range(0, board.Width * board.Height)
            .Count(cell => board.Preview(cell, Board.Piece.Trap) != Board.InvalidPlacement);
        Require(available == 130 && available == rules.MaxPlacedCards && board.CardInventoryLimit == 162 &&
            board.SpawnCellCount == 20, "XML의 배치 칸과 보유 한도 불일치");
        BattleDefenseSnapshot snapshot = board.CaptureDefense();
        Require(snapshot.IsValid() && snapshot.SpawnColumns == 2 && snapshot.ExitColumns == 5, "전용 구역 기록 누락");
        snapshot.SpawnZoneColumns++;
        Require(!BattleDefenseSnapshot.HasSameContent(snapshot, board.CaptureDefense()), "다른 출현 구역을 같은 기록으로 판정");
        snapshot.SpawnZoneColumns = 15;
        Require(!snapshot.IsValid(), "배치 구역이 없는 기록 허용");
        snapshot.Version = 6;
        snapshot.RouteLength = 17;
        Require(snapshot.IsValid() && snapshot.SpawnColumns == 3 && snapshot.ExitColumns == 3, "버전 6 구역 복원 실패");
        Place(board, 3, 1, Wall);
        Walk(board, battle, 15);
        foreach ((string key, int value) in new[] { ("spawnColumns", 0), ("exitColumns", 18), ("inventoryPercent", 99), ("inventoryPercent", 8000) })
        {
            XElement invalid = new XElement(root);
            invalid.Element("DefenseBoard").SetAttributeValue(key, value);
            Require(!LobbyStageRules.TryParse(invalid.ToString(), out _, out _), $"잘못된 {key} 허용");
        }
    }

    /// <summary><paramref name="rules"/>의 양쪽 세 열과 이전 배치 복구, <paramref name="battle"/>의 구버전 단일 출구를 확인한다.</summary>
    private static void CheckZones(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Require(rules.MaxPlacedCards == 140 && board.SpawnCellCount == 30, "전용 구역을 제외한 배치 수");
        for (int row = 0; row < board.Height; row++)
        {
            int first = row * board.Width;
            for (int column = 0; column < board.Width; column++)
            {
                int cell = first + column;
                bool reserved = column < 3 || column >= 17;
                Require(board.IsSpawnCell(cell) == (column < 3) && board.IsExitCell(cell) == (column >= 17), "전용 구역 경계");
                Require((board.Preview(cell, Board.Piece.Trap) == Board.InvalidPlacement) == reserved, "트랩 배치 경계");
                Require((board.Preview(cell, Board.Piece.Wall) == Board.InvalidPlacement) == reserved, "방벽 배치 경계");
            }
            Require(board.Next(first + 16, false) == first + 17 && board.Next(first + 17, false) == -1, "행별 도착 판정");
        }
        LobbyCard old = Place(board, 17, 2, Wall, 4);
        old.Cell++;
        old.RemainingHealth = 1;
        board.Monsters[0].Cell = board.Width - 1;
        Require(board.Save.TryRestoreLayout(rules) && old.Cell == -1 && old.Health == 4 && old.RemainingHealth == 1 &&
            board.Monsters[0].Cell == board.Width - 4, "기존 도착 구역의 카드 회수와 적 위치 복원");
        BattleDefenseSnapshot legacy = board.CaptureDefense();
        legacy.Version = 5;
        legacy.RouteLength = 19;
        BattleSummonField field = new BattleSummonField(legacy, battle);
        field.Advance(0, 1);
        for (int step = 1; step <= 19; step++)
        {
            for (int tick = 0; tick < battle.ScoutStepFrames; tick++)
            {
                field.Advance(field.CurrentFrame + 1, 0);
            }
            Require(field.Monsters[0].Cell == legacy.Entrance + step % 19, "구버전 정찰병의 단일 출구 순환");
        }
    }

    /// <summary><paramref name="rules"/>의 20×10 전장에서 직선, 한 칸 우회, 굽은 길과 지그재그를
    /// <paramref name="battle"/>의 배틀 정찰병과 로비 첫 적이 실제로 걷게 한다.</summary>
    private static void CheckPaths(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Require(board.RouteLength == 17, "빈 전장 길이");
        Place(board, 10, 1, Wall);
        Walk(board, battle, 17);
        board = new Board(rules, 11, null);
        Place(board, 10, 5, Wall);
        Walk(board, battle, 18);
        board = new Board(rules, 11, null);
        Barrier(board, 6, 1);
        Walk(board, battle, 21);
        board = new Board(rules, 11, null);
        Barrier(board, 6, 1);
        Barrier(board, 11, 10);
        Barrier(board, 16, 1);
        Walk(board, battle, 39);
    }

    /// <summary><paramref name="board"/>의 미리보기와 실제 이동을 <paramref name="length"/>걸음 대조하고
    /// <paramref name="battle"/>의 출구 순환과 로비 돌파를 구분한다.</summary>
    private static void Walk(Board board, BattleDefenseRules battle, int length)
    {
        Require(board.RouteLength == length, $"예상 길이 {length}, 실제 {board.RouteLength}");
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), battle);
        Board.Monster first = board.Monsters[0];
        board.Tick();
        field.Advance(0, 1);
        int cell = board.Entrance;
        HashSet<int> visited = new HashSet<int> { cell };
        for (int step = 1; step <= length; step++)
        {
            int next = board.Next(cell, true);
            int distance = Math.Abs(next % board.Width - cell % board.Width) + Math.Abs(next / board.Width - cell / board.Width);
            Require(next >= 0 && distance == 1 && visited.Add(next) && !board.HasUnit(next), $"잘못된 미리보기 {cell} → {next}");
            board.Tick();
            for (int tick = 0; tick < battle.ScoutStepFrames; tick++)
            {
                field.Advance(field.CurrentFrame + 1, 0);
            }
            Require(first.Cell == next && first.StrikeSecond < 0, $"로비 이동 불일치 {length}걸음 중 {step}");
            int expected = step == length ? board.Entrance : next;
            Require(field.Monsters[0].Cell == expected, $"배틀 이동 불일치 {length}걸음 중 {step}");
            cell = next;
        }
        Require(board.IsExitCell(cell) && board.Save.Result == Board.StageResult.Breached, "로비 출구 도착");
    }

    /// <summary><paramref name="rules"/>에서 적이 이동하는 도중 새 방벽을 만나면 우회로를 따르는지 검사한다.</summary>
    private static void CheckDetour(LobbyStageRules rules)
    {
        Board board = new Board(rules, 11, null);
        Place(board, 10, 1, Wall);
        Board.Monster first = board.Monsters[0];
        for (int second = 0; second < 5; second++)
        {
            board.Tick();
        }
        Place(board, 10, 5, Wall);
        Require(!board.PreviewCutsRoute && board.RouteLength == 18, "열린 우회로를 봉쇄로 판정");
        while (!board.Finished && board.Seconds < 19)
        {
            int next = board.Next(first.Cell, true);
            board.Tick();
            Require(first.Cell == next && !board.HasUnit(next) && first.StrikeSecond < 0, "전투 중 경로 갱신");
        }
        Require(board.IsExitCell(first.Cell) && board.Seconds == 19, "우회 후 도착 시각");
    }

    /// <summary><paramref name="rules"/>의 전투 도중 마지막 통로를 막고 방벽 파괴 뒤 이동을 재개하는지 확인한다.</summary>
    private static void CheckBlockade(LobbyStageRules rules)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 5);
        Board.Monster first = board.Monsters[0];
        for (int second = 0; second < 5; second++)
        {
            board.Tick();
        }
        Require(board.Preview(first.Cell) == Board.InvalidPlacement && board.Preview(first.Cell + 1) == Board.InvalidPlacement, "적과 다음 칸 예약");
        int gap = board.Entrance + 9;
        Require(board.Preview(gap, Board.Piece.Trap) == 17 && !board.PreviewCutsRoute, "트랩의 잘못된 봉쇄 경고");
        Require(board.Preview(gap, Board.Piece.Wall) == -1 && board.PreviewCutsRoute, "봉쇄 경고 누락");
        LobbyCard blocker = Place(board, 10, 5, Wall);
        while (board.Seconds < 90 && blocker.Cell >= 0)
        {
            board.Tick();
        }
        Require(first.StrikeSecond > 0 && blocker.Cell < 0 && board.RouteLength == 17 && board.Save.BlockadeStartSecond == 0,
            "봉쇄 공격과 경로 복구 후 피해 가중 해제");
        board.Tick();
        Require(first.Cell == gap, "파괴된 방벽 칸으로 이동 재개");
    }

    /// <summary><paramref name="rules"/>에서 입구의 우회로를 남겨 두고 한 기만 가두면 경고는 뜨고 기본 피해만 적용된다.</summary>
    private static void CheckIsolatedEnemy(LobbyStageRules rules)
    {
        Board board = new Board(rules, 11, null);
        Place(board, 7, 5, Wall);
        LobbyCard target = Place(board, 11, 5, Wall);
        Place(board, 8, 4, Wall);
        Place(board, 10, 4, Wall);
        for (int x = 8; x <= 10; x++)
        {
            Place(board, x, 6, Wall);
        }
        Board.Monster enemy = board.Monsters[0];
        enemy.Cell = board.Entrance + 7;
        int gap = board.Entrance + 8 - board.Width;
        Require(board.Preview(gap, Board.Piece.Wall) >= 0 && board.PreviewCutsRoute, "부분 봉쇄 경고 누락");
        Place(board, 9, 4, Wall);
        int initial = target.RemainingHealth;
        int hits = 0;
        for (int second = 0; second < 15; second++)
        {
            board.Tick();
            if (enemy.StrikeSecond == board.Seconds)
            {
                hits++;
            }
        }
        Require(hits > rules.Penalty.BonusSeconds && board.Save.BlockadeStartSecond == 0 &&
            target.RemainingHealth == initial - hits, "우회로가 있는 전장에 봉쇄 추가 피해 적용");
    }

    /// <summary><paramref name="rules"/>의 첫 피격·상한·재접속과 <paramref name="battle"/>의 이전 판정 재생을 검사한다.</summary>
    private static void CheckPenalty(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 0);
        int wall = board.Entrance + 9;
        BattleDefenseSnapshot start = board.CaptureDefense();
        while (board.Save.BlockadeStartSecond == 0 && board.Seconds < 20)
        {
            board.Tick();
        }
        int first = board.Save.BlockadeStartSecond;
        Require(first > 0 && first == board.Seconds && board.CardAt(wall).RemainingHealth == 59, "첫 타격까지 가중 유예");
        JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        Board.Progress copy = JsonSerializer.Deserialize<Board.Progress>(JsonSerializer.Serialize(board.Save, options), options);
        Require(copy.TryRestoreLayout(rules), "봉쇄 저장본 복원");
        Board restored = new Board(rules, 11, copy);
        for (int elapsed = 1; elapsed <= 11; elapsed++)
        {
            int before = board.CardAt(wall).RemainingHealth;
            board.Tick();
            restored.Tick();
            int hits = board.Monsters.Count(enemy => enemy.StrikeSecond == board.Seconds && enemy.FacingCell == wall);
            int damage = 1 + Math.Min(2, elapsed / 5);
            Require(hits > 0 && before - board.CardAt(wall).RemainingHealth == hits * damage, $"로비 가중 피해 {elapsed}초");
            Require(restored.Save.BlockadeStartSecond == first && restored.CardAt(wall).RemainingHealth == board.CardAt(wall).RemainingHealth,
                "재접속으로 봉쇄 가중 피해가 바뀜");
        }
        Require(board.TrySalvage(board.CardAt(wall), true) && board.Save.BlockadeStartSecond == 0, "분해로 길을 열어도 봉쇄 가중 유지");
        ReplayData record = new ReplayData();
        battle.WriteTo(record);
        Require(record.defenseRuleVersion == 6 && battle.Matches(record), "봉쇄 규칙 저장");
        record.defenseRuleVersion = 5;
        Require(!battle.Matches(record) && BattleDefenseRules.ForReplay(record).Penalty.IsValid, "버전 5는 기존 전장 재생만 허용");
        record.defenseRuleVersion = 6;
        record.Penalty.MaxBonusDamage++;
        Require(!battle.Matches(record), "봉쇄 상한 변경 허용");
        record.Penalty.BonusSeconds++;
        record.Penalty.MaxBonusDamage--;
        Require(!battle.Matches(record), "봉쇄 주기 변경 허용");
        record.defenseRuleVersion = 4;
        BattleDefenseRules old = BattleDefenseRules.ForReplay(record);
        Require(!old.Penalty.IsValid && old.CardPivot.IsValid, "이전 카드 피벗 규칙 복원");
        BattleSummonField legacy = new BattleSummonField(start, old);
        Advance(legacy, 1, 14 * GameSpec.LogicFramesPerSecond);
        Require(legacy.UnitHealth[wall] == 53, "버전 4의 첫 6회 타격과 유령 합류 피해");
        while (legacy.DestroyedUnits == 0 && legacy.CurrentFrame + 1 < GameSpec.BattleFrameCount)
        {
            legacy.Advance(legacy.CurrentFrame + 1, 0);
        }
        Require(legacy.DestroyedUnits == 1, "기존 봉쇄 전장 파괴 실패");
        Console.WriteLine($"방어 판정 4 기준 10열 방벽 파괴 {legacy.CurrentFrame}틱");
    }

    /// <summary><paramref name="rules"/>의 카드로 <paramref name="xml"/>의 유형·수치 교체, 기록 복원과 잘못된 설정 거부를 검증한다.</summary>
    private static void CheckPivotData(LobbyStageRules rules, XDocument xml)
    {
        XElement pivot = xml.Root.Element("CardPivot");
        XElement archer = pivot.Element("Archer");
        XElement wall = pivot.Element("Wall");
        XElement trap = pivot.Element("Trap");
        archer.SetAttributeValue("effect", "AttackPower");
        archer.SetAttributeValue("percent", 50);
        wall.SetAttributeValue("effect", "AttackSpeed");
        wall.SetAttributeValue("percent", 25);
        trap.SetAttributeValue("percent", 0);
        Require(BattleScoreRules.TryParse(xml.ToString(), out BattleScoreRules data, out string error), error);
        ReplayData record = new ReplayData();
        data.Defense.WriteTo(record);
        BattleDefenseRules custom = BattleDefenseRules.ForReplay(record);
        Require(custom.Matches(record), "역할별 유형·수치 복원");

        Board board = new Board(rules, 11, null);
        int rabbit = Place(board, 4, 5, Rabbit).Cell;
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), custom);
        for (ulong tick = 0; tick < 60; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, true);
        }
        Require(field.LastHits[rabbit].Frame == 59 && field.Monsters[0].Health == custom.ScoutHealth - 9,
            "공격력 50%만 적용한 토끼 사수의 첫 사격");

        board = new Board(rules, 11, null);
        int floor = Place(board, 4, 5, Trap).Cell;
        field = new BattleSummonField(board.CaptureDefense(), custom);
        for (ulong tick = 0; tick <= 450; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, true);
            if (tick >= 150)
            {
                Require(field.LastHits[floor].Frame == 150 && field.IsTrapReady(floor) == (tick == 450),
                    "트랩 0%에서 기본 재충전 시간 유지");
            }
        }

        // 피벗 도중 새로 밟은 트랩에 발동 전 가속의 소수부가 더해지면 한 틱 일찍 충전된다.
        trap.SetAttributeValue("percent", 33);
        Require(BattleScoreRules.TryParse(xml.ToString(), out BattleScoreRules fractional, out error), error);
        int otherFloor = Place(board, 7, 3, Trap).Cell;
        BattleDefenseSnapshot charging = board.CaptureDefense();
        charging.Cards.Single(card => card.Cell == otherFloor).RemainingRechargeSeconds = 5;
        field = new BattleSummonField(charging, fractional.Defense);
        ulong nextUpdate = 0;
        int version = field.TrapVersion;
        int firstTimer = 0;
        int secondTimer = 0;
        int updates = 0;
        for (ulong tick = 0; tick <= 376; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, tick >= 148);
            if (version != field.TrapVersion || field.TrapClock >= nextUpdate)
            {
                version = field.TrapVersion;
                firstTimer = field.RechargeSecondsLeft(floor, out ulong firstChange);
                secondTimer = field.RechargeSecondsLeft(otherFloor, out ulong secondChange);
                nextUpdate = Math.Min(firstChange, secondChange);
                updates++;
            }
            Require(firstTimer == field.RechargeSecondsLeft(floor) && secondTimer == field.RechargeSecondsLeft(otherFloor),
                "피벗 가속 중 두 트랩의 표시 갱신 시각");
            if (tick >= 375)
            {
                Require(field.LastHits[floor].Frame == 150 && field.IsTrapReady(floor) == (tick == 376) &&
                    field.RechargeSecondsLeft(floor) == (tick == 375 ? 1 : 0), "트랩 가속 33%의 소수 틱 경계");
            }
        }
        Require(updates == 13 && nextUpdate == ulong.MaxValue, "두 트랩의 최초 표시 및 충전 중 갱신 합계 13회, 종료 후 검사 중지");

        board = new Board(rules, 11, null);
        int turtle = Place(board, 4, 5, "Prefab/LobbyTurtle").Cell;
        field = new BattleSummonField(board.CaptureDefense(), custom);
        for (ulong tick = 0; tick < 64; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, true);
        }
        Require(field.LastHits[turtle].Frame == 63, "근접 카드 공격 속도 25% 적용");

        trap.SetAttributeValue("percent", 101);
        Require(!BattleScoreRules.TryParse(xml.ToString(), out _, out _), "피벗 효과율 상한 검증");
        trap.SetAttributeValue("percent", 20);
        trap.SetAttributeValue("effect", "AttackSpeed");
        Require(!BattleScoreRules.TryParse(xml.ToString(), out _, out _), "트랩에 사격 가속을 적용할 수 없음");
        trap.SetAttributeValue("effect", "RechargeSpeed");
        archer.SetAttributeValue("effect", "Unknown");
        Require(!BattleScoreRules.TryParse(xml.ToString(), out _, out _), "알 수 없는 피벗 유형 거부");
        archer.SetAttributeValue("effect", "AttackPower");
        wall.Remove();
        Require(!BattleScoreRules.TryParse(xml.ToString(), out _, out _), "누락된 역할 거부");
        pivot.Add(new XElement(archer));
        Require(!BattleScoreRules.TryParse(xml.ToString(), out _, out _), "중복된 역할 거부");
    }

    /// <summary><paramref name="rules"/>의 실제 카드를 배치해 <paramref name="battle"/> 피벗 20%의 적용과 종료, 구형 판정을 확인한다.</summary>
    private static void CheckCardPivot(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        int rabbit = Place(board, 4, 5, Rabbit).Cell;
        BattleDefenseSnapshot start = board.CaptureDefense();
        BattleSummonField field = new BattleSummonField(start, battle);
        ReplayData old = new ReplayData();
        battle.WriteTo(old);
        old.defenseRuleVersion = 3;
        old.CardPivot = default;
        BattleSummonField legacy = new BattleSummonField(start, BattleDefenseRules.ForReplay(old));
        for (ulong tick = 0; tick < 110; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, tick < 50);
            legacy.Advance(tick, tick == 0 ? 1 : 0, true);
            Require(field.LastHits[rabbit].HasHit == (tick >= 49) && legacy.LastHits[rabbit].HasHit == (tick >= 59),
                "사수의 60틱 주기와 피벗 50틱 주기");
        }
        Require(field.LastHits[rabbit].Frame == 109 && legacy.LastHits[rabbit].Frame == 59, "피벗 종료 후 기본 사격 주기 복구");

        board = new Board(rules, 11, null);
        int trap = Place(board, 4, 5, Trap).Cell;
        field = new BattleSummonField(board.CaptureDefense(), battle);
        for (ulong tick = 0; tick <= 400; tick++)
        {
            field.Advance(tick, tick == 0 ? 1 : 0, tick > 150);
            if (tick >= 150)
            {
                Require(field.IsTrapReady(trap) == (tick == 400), "피벗 중 이미 발동한 6초 트랩의 5초 재충전");
            }
        }

        board = new Board(rules, 11, null);
        Barrier(board, 10, 0);
        start = board.CaptureDefense();
        int wall = start.Entrance + 9;
        field = new BattleSummonField(start, battle);
        for (ulong tick = 0; tick <= 450; tick++)
        {
            field.Advance(tick, tick == 0 ? 5 : 0, tick == 450);
        }
        Require(field.UnitHealth[wall] == board.CardAt(wall).RemainingHealth - 4, "근접 유닛의 최소 피해 5회 중 1회 방어");
        Console.WriteLine("카드 피벗 20% 검증 통과 — 사격 60→50틱, 재충전 6→5초, 봉쇄 피해 5→4");
    }

    /// <summary>실제 <paramref name="rules"/>와 <paramref name="battle"/>에서 감속·동시 피격·마지막 사격을 확인한다.</summary>
    private static void CheckCombatEdges(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        int walrus = Place(board, 4, 5, "Prefab/LobbyRoster/WalrusIce").Cell;
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), battle);
        Advance(field, 2, 148);
        int version = field.CombatVersion;
        field.Advance(149, 0);
        Require(field.Monsters[0].SlowSteps == 2 && field.CombatVersion > version, "사격 없이 둔화한 적의 표시 갱신");
        board.Save.Monsters.Clear();
        Board.Monster diver = new Board.Monster { Kind = Board.EnemyKind.Diver, Cell = walrus + 1, Health = 50 };
        board.Save.Monsters.Add(new Board.Monster { Cell = walrus - 1, Health = 50 });
        board.Save.Monsters.Add(diver);
        board.Save.Monsters.Add(new Board.Monster { Cell = walrus + board.Width, Health = 50 });
        board.Chill(walrus);
        Require(diver.UsedSkill && diver.SlowSteps == 0, "세 적 중 두 번째 잠수병의 첫 감속 면역");
        board.Chill(walrus);
        Require(diver.SlowSteps == 2, "두 번째 냉기에는 면역이 없어야 함");

        board = new Board(rules, 11, null);
        Place(board, 4, 5, "Prefab/LobbyRoster/SnailBerry");
        field = new BattleSummonField(board.CaptureDefense(), battle);
        Queue<(int Cell, BattleSummonField.CombatHit Hit, bool Extra)> hits = field.TrackHits();
        Advance(field, 2, 200);
        Require(hits.Where(entry => entry.Hit.Frame == 150).Select(entry => entry.Hit.Target.Id).Distinct().Count() == 2,
            "같은 틱에 점액으로 맞은 두 적의 연출 보존");

        board = new Board(rules, 11, null);
        int fox = Place(board, 5, 5, "Prefab/LobbyRoster/FoxSpark").Cell;
        field = new BattleSummonField(board.CaptureDefense(), battle);
        // 마지막 4초의 피벗 가속 20%로 40틱을 더해 80틱 주기 사격을 마지막 틱에 맞춘다.
        const int pivotStart = GameSpec.BattleFrameCount - 4 * GameSpec.LogicFramesPerSecond;
        for (ulong frame = 0; frame < GameSpec.BattleFrameCount; frame++)
        {
            field.Advance(frame, frame == BattleSummonField.StopFrame - 1 ? 1 : 0, frame >= pivotStart);
        }
        Require(field.LastHits[fox].Frame == GameSpec.BattleFrameCount - 1 && field.Monsters.Count == 0, "마지막 피벗 가속으로 정찰병 처치");
    }

    /// <summary><paramref name="rules"/>의 10열을 막고 <paramref name="battle"/>에서 정찰병과 유령의 합류, 파괴와 재생을 검증한다.</summary>
    private static void CheckBattleBlockade(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 0);
        BattleDefenseSnapshot start = board.CaptureDefense();
        int wall = start.Entrance + 9;
        int initial = board.CardAt(wall).RemainingHealth;
        BattleSummonField field = new BattleSummonField(start, battle);
        int step = battle.ScoutStepFrames;
        int join = battle.GhostSeconds * GameSpec.LogicFramesPerSecond;
        Advance(field, 1, 9 * step - 1);
        Require(field.Monsters[0].Cell == wall - 1 && field.UnitHealth[wall] == initial, "도착 전에 봉쇄 유닛 타격");
        Advance(field, 1, 9 * step);
        Require(field.UnitHealth[wall] == initial - 1 && field.Contacts[wall].From == wall - 1, "봉쇄 첫 타격과 최소 피해");
        Advance(field, 1, join + 9 * step - 1);
        int before = field.UnitHealth[wall];
        Advance(field, 1, join + 9 * step);
        Require(field.UnitHealth[wall] == before - 4, "첫 타격 5초 후 유령과 정찰병의 가중 피해 합산");
        while (field.DestroyedUnits == 0 && field.CurrentFrame + 1 < GameSpec.BattleFrameCount)
        {
            field.Advance(field.CurrentFrame + 1, 0);
        }
        Require(field.DestroyedUnits == 1 && field.UnitHealth[wall] == 0 && field.NextCells[wall - 1] == wall, "벽 파괴 직후 경로 갱신");
        ulong broken = field.CurrentFrame;
        field.Advance(broken + (ulong)step, 0);
        Require(field.Monsters[0].Cell == wall && field.CellCounts[wall] == 1 && field.CellCounts[wall - 1] == 0, "벽이 있던 칸으로 전진");
        Advance(field, 1, GameSpec.BattleFrameCount - 1);
        Require(field.TotalSpawned == 1 && field.SurvivorCount == 1 && field.DefeatedCount == 0, "등불유령이 생존 감점에 포함됨");
        Require(board.CardAt(wall).RemainingHealth == initial && BattleDefenseSnapshot.HasSameContent(start, board.CaptureDefense()),
            "배틀 피해가 시작 기록 또는 로비로 전파됨");
        BattleSummonTimeline timeline = new BattleSummonTimeline();
        timeline.Add(0, 1);
        Require(field.Result.Matches(BattleDefenseReplay.Run(start, timeline, battle)), "봉쇄 전장의 실시간·방어 재생 결과 불일치");
        ReplayData legacy = new ReplayData { defenseRuleVersion = 2, ScoutHealth = battle.ScoutHealth, ScoutStepFrames = step };
        BattleDefenseReplay replay = new BattleDefenseReplay(start, timeline, BattleDefenseRules.ForReplay(legacy));
        while (!replay.IsComplete)
        {
            replay.Advance();
        }
        Require(replay.Field.Monsters[0].Cell == wall - 1 && replay.Field.DestroyedUnits == 0 && replay.Field.Ghosts.Count == 0,
            "방어 규칙 2의 원래 정지 판정이 달라짐");
        Console.WriteLine($"배틀 봉쇄 해제 검증 통과: {broken}틱에 10열 파괴, 다음 걸음에 통과, {GameSpec.BattleDurationSeconds}초 생존 {field.SurvivorCount}마리");
    }

    /// <summary><paramref name="rules"/>의 손상된 사수를 <paramref name="battle"/>에서 파괴하고 같은 틱의 이동과 사격 순서를 확인한다.</summary>
    private static void CheckBattleBreakthrough(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 0, 5);
        BattleDefenseSnapshot start = board.CaptureDefense();
        int wall = start.Entrance + 9;
        BattleDefenseSnapshot.PlacedCard archer = start.Cards.Single(card => card.Cell == wall);
        Require(archer.IsRanged, "원거리 배치 기록 누락");
        int impact = 9 * battle.ScoutStepFrames;
        archer.AttackIntervalFrames = impact + 1;
        archer.RemainingHealth = battle.ScoutAttack * battle.RangedDamagePercent / 100 - archer.Defense;
        BattleSummonField field = new BattleSummonField(start, battle);
        Advance(field, 2, impact);
        Require(field.DestroyedUnits == 1 && !field.LastHits[wall].HasHit && field.Monsters[0].Cell == wall - 1 &&
            field.Monsters[1].Cell == wall && field.CellCounts[wall] == 1, "파괴된 사수의 타격 또는 후속 정찰병의 이동 오류");
        Require(((ITraitField)field).TraitAt(wall) == UnitTrait.None, "파괴된 카드 특성이 계속 적용됨");
        BattleDefenseSnapshot other = board.CaptureDefense();
        other.Cards.Single(card => card.Cell == wall).IsRanged = false;
        Require(!BattleDefenseSnapshot.HasSameContent(board.CaptureDefense(), other), "원거리 여부가 다른 방어선을 동일하게 판정");
        start.Version = 7;
        field = new BattleSummonField(start, battle);
        Advance(field, 1, impact);
        Require(field.UnitHealth[wall] == archer.RemainingHealth - Math.Max(1, battle.ScoutAttack - archer.Defense),
            "구형 배치에 저장되지 않은 원거리 배율 사용");
    }

    /// <summary><paramref name="rules"/>의 화염여우가 <paramref name="battle"/>에서 파괴돼도 화상 피해만 남고 발사 원점은 사라진다.</summary>
    private static void CheckBurnAfterDestruction(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 5);
        int fox = Place(board, 10, 5, "Prefab/LobbyRoster/FoxSpark").Cell;
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), battle);
        Advance(field, 2, 399);
        Require(field.HasHitSource(fox) && field.LastHits[fox].Frame == 399, "파괴 전 화염여우 사격 누락");
        Advance(field, 2, 450);
        Require(!field.HasHitSource(fox) && field.DestroyedUnits == 1, "파괴된 사수의 투사체 원점이 남음");
        Advance(field, 2, 499);
        BattleSummonField.CombatHit burn = field.LastHits[fox];
        Require(!field.HasHitSource(fox) && burn.Frame == 499 && burn.Target.Health - burn.HealthAfter == 2,
            "파괴 후 화상 피해 또는 투사체 처리 오류");
    }

    /// <summary><paramref name="rules"/>의 우회로와 트랩이 있는 전장에서 <paramref name="battle"/>의 유령만 끝까지 걷게 한다.</summary>
    private static void CheckBattleGhosts(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 4, 5);
        int trap = Place(board, 10, 4, Trap).Cell;
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), battle);
        int join = battle.GhostSeconds * GameSpec.LogicFramesPerSecond;
        Advance(field, 0, join - 1);
        Require(field.Ghosts.Count == 0, "첫 유령 조기 출현");
        Advance(field, 0, join);
        Require(field.Ghosts.Count == 1 && field.Ghosts[0].Cell == board.Entrance, "첫 유령 소환 시각 오류");
        Advance(field, 0, GameSpec.BattleFrameCount - 1);
        Require(field.Ghosts.Count > 0 && field.Ghosts.All(ghost => ghost.SpawnFrame > (ulong)join && ghost.SpawnFrame < BattleSummonField.StopFrame),
            "출구에서 유령이 순환하거나 55초 이후 신규 소환됨");
        Require(field.TotalSpawned == 0 && field.SurvivorCount == 0 && field.IsTrapReady(trap) && field.HasHitSource(trap) &&
            field.LastHits.All(hit => !hit.HasHit) && field.Contacts.All(hit => hit.Frame == 0), "유령의 트랩·표적·우회로 처리 오류");
    }

    /// <summary><paramref name="rules"/>의 첫 세 적이 10·12·14초에 통과할 때
    /// <paramref name="health"/> 보너스에 따라 6초 또는 4초 후 재발동하는지 검사한다.</summary>
    private static void CheckTrap(LobbyStageRules rules, int health)
    {
        Board board = new Board(rules, 11, null);
        Barrier(board, 10, 5);
        LobbyCard trap = Place(board, 10, 5, Trap, health);
        int cell = trap.Cell;
        int recharge = health == 0 ? 6 : 4;
        for (int second = 1; second <= 19; second++)
        {
            board.Tick();
            Require(board.RouteLength == 17 && board.CardAt(cell) == trap, "트랩이 통로를 차단하거나 사라짐");
            Board.Monster first = board.Monsters[0];
            if (second == 10)
            {
                Require(first.Cell == cell && first.Stun == 2 && trap.ReadyAt == second + recharge, "첫 적 마비");
                if (health == 10)
                {
                    // 재접속한 계정은 방치 보상 기록과 함께 마비·재충전 중인 전장을 복원한다.
                    board.Save.HasAwayBaseline = true;
                    board.Save.AccountedAwaySeconds = 61;
                    board.Save.IdleRemainder = 1;
                    Require(board.Save.TryRestoreLayout(rules), "트랩 위에 적이 있는 저장본 거부");
                    board = new Board(rules, 11, board.Save);
                    Require(!board.IsCharged(cell) && board.Monsters[0].Stun == 2, "복원 중 트랩 초기화");
                }
            }
            if (second == 12)
            {
                Board.Monster secondEnemy = board.Monsters[1];
                Require(first.Cell == cell && secondEnemy.Cell == cell && secondEnemy.Stun == 0, "재충전 중 두 번째 적 진입");
            }
            if (second == 13)
            {
                Require(first.Cell == cell + 1 && board.Monsters[1].Cell == cell + 1, "마비 해제와 두 번째 적 통과");
            }
            if (second == 14)
            {
                Board.Monster third = board.Monsters.Where(enemy => !enemy.Ghost).ElementAt(2);
                Require(third.Cell == cell && third.Stun == (recharge == 4 ? 2 : 0), "세 번째 적 재충전 경계");
                Require(board.Monsters.Any(enemy => enemy.Ghost && enemy.Cell == cell && enemy.Stun == 0), "유령 통과");
            }
        }
        Require(board.Monsters.Any(enemy => enemy.Ghost && enemy.Cell == cell && enemy.Stun == 0), "충전된 트랩의 유령 면역");
        Require(board.IsCharged(cell) && board.Monsters.All(enemy => enemy.Ghost || enemy.Cell > cell), "트랩 재사용 준비와 통과 완료");
    }

    /// <summary><paramref name="rules"/>의 트랩을 <paramref name="battle"/>로 넘겨 동시에 밟은 첫 적과 재충전 정각의 적만 멈추는지 확인한다.</summary>
    private static void CheckBattleTrap(LobbyStageRules rules, BattleDefenseRules battle)
    {
        Board board = new Board(rules, 11, null);
        LobbyCard trap = Place(board, 4, 5, Trap);
        trap.Attack = 3;
        BattleSummonField field = new BattleSummonField(board.CaptureDefense(), battle);
        int second = GameSpec.LogicFramesPerSecond;
        for (int tick = 0; tick <= 9 * second; tick++)
        {
            int count = tick == 0 ? 2 : 0;
            if (tick == 6 * second)
            {
                count = 1;
            }
            field.Advance((ulong)tick, count);
            if (tick == 4 * second)
            {
                Require(field.Monsters[0].Cell == trap.Cell && field.Monsters[0].Health == battle.ScoutHealth - 3, "배틀 선착순 마비와 피해");
                Require(field.Monsters[1].Cell == trap.Cell + 1 && field.Monsters[1].Health == battle.ScoutHealth, "배틀 동시 진입 통과");
            }
        }
        Require(field.Monsters[2].Health == battle.ScoutHealth - 3 && field.RechargeSecondsLeft(trap.Cell) == 6, "배틀 재충전 정각 발동");
    }

    /// <summary>같은 <paramref name="rules"/>와 사수 한 장, 방벽 여덟 장으로 길과 사수의 위치만 바꾼다.</summary>
    private static void CheckTactics(LobbyStageRules rules)
    {
        foreach ((int gap, int shooter, int kills) in new[] { (5, 2, 0), (1, 10, 0), (1, 2, 5) })
        {
            Board board = new Board(rules, 11, null);
            Barrier(board, 10, gap, shooter);
            int defeated = 0;
            while (!board.Finished && board.RemainingTime > 0)
            {
                board.Tick();
                defeated += board.Defeated.Count;
            }
            Board.StageResult expected = kills == 5 ? Board.StageResult.Cleared : Board.StageResult.Breached;
            Require(defeated == kills && board.Save.Result == expected, $"통로 {gap}행, 사수 {shooter}행에서 {defeated}마리 처치");
        }
    }

    /// <summary><paramref name="rules"/>의 2스테이지에서 트랩을 사거리 안으로 옮겨 첫 적에게 두 발 더 맞히는지 검증한다.</summary>
    private static void CheckTrapSupport(LobbyStageRules rules)
    {
        foreach ((int row, int hits) in new[] { (10, 6), (1, 8) })
        {
            Board board = new Board(rules, 11, null);
            board.Save.Stage = 2;
            Barrier(board, 10, 1, 2);
            Place(board, 9, row, Trap);
            Board.Monster first = board.Monsters[0];
            LobbyCard shooter = board.Cards.Single(card => card.Cell >= 0 && card.UnitKey == Rabbit);
            int shots = 0;
            while (!board.Finished && board.RemainingTime > 0)
            {
                board.Tick();
                Board.UnitContact contact = board.ContactAt(shooter.Cell);
                if (contact.Second == board.Seconds && contact.Target == first)
                {
                    shots++;
                }
            }
            Require(shots == hits && first.MaxHealth - first.Health == shots * shooter.TotalAttack, $"트랩 {row}행 첫 적 피격 {shots}회");
        }
    }

    /// <summary><paramref name="rules"/>에서 동일한 시작 카드 세 장으로 트랩만 옮겨 후속 출현 위치의 영향을 비교한다.</summary>
    private static int[] CheckStarterTraps(LobbyStageRules rules)
    {
        int[] wins = new int[3];
        for (int seed = 1; seed <= 200; seed++)
        {
            int index = 0;
            foreach ((int x, int y) in new[] { (9, 5), (9, 6), (10, 7) })
            {
                Board board = new Board(rules, seed, null);
                LobbyCard turtle = board.Cards.Single(card => card.UnitKey == "Prefab/LobbyTurtle");
                LobbyCard rabbit = board.Cards.Single(card => card.UnitKey == Rabbit);
                LobbyCard trap = board.Cards.Single(card => card.UnitKey == Trap);
                Require(board.PlaceCard(4 * board.Width + 9, turtle) && board.PlaceCard(3 * board.Width + 9, rabbit) &&
                    board.PlaceCard((y - 1) * board.Width + x - 1, trap) && board.RouteLength == 18, "시작 카드 배치");
                while (!board.Finished && board.RemainingTime > 0)
                {
                    board.Tick();
                }
                if (board.Cleared)
                {
                    wins[index]++;
                }
                index++;
            }
        }
        Console.WriteLine($"시작 카드 200세트의 1스테이지 클리어 수 (9,5) {wins[0]}회, (9,6) {wins[1]}회, (10,7) {wins[2]}회");
        Require(wins[2] > wins[0], "후속 적의 이동 칸으로 옮긴 트랩 효과 확인 필요");
        return wins;
    }
}
