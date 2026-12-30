using System;
using System.Linq;
using System.Text.Json;
using System.Xml.Linq;
using Board = LobbyDefenseBoard;
using Kind = LobbyDefenseBoard.EnemyKind;

/// <summary>부대 교대와 보스의 소환·재접속 규칙을 검사한다.</summary>
internal static partial class DefenseRouteRegression
{
    /// <summary><paramref name="rules"/>의 첫 두 순환과 잘못 편성된 <paramref name="root"/>를 검증한다.</summary>
    private static void CheckPirates(LobbyStageRules rules, XElement root)
    {
        Kind[] first = { Kind.Bomber, Kind.Hook, Kind.Diver, Kind.Potion, Kind.Coin };
        Kind[] second = { Kind.Barrel, Kind.Drummer, Kind.Coral, Kind.Banner, Kind.Chest };
        Kind[] boss = { Kind.Gunner, Kind.Anchor, Kind.Claw, Kind.Moon, Kind.King };
        for (int stage = 1; stage <= 60; stage++)
        {
            int count = rules.GetEnemyCount(stage);
            Kind[] wave = Enumerable.Range(0, count).Select(index => rules.GetEnemyKind(stage, index)).ToArray();
            if (stage <= 10)
            {
                Require(wave.SequenceEqual(rules.GetStage(stage).Enemies), $"초반 편성 변경 {stage}");
                continue;
            }
            int crew = (stage - 11) / 5 % 5;
            Require(wave[0] == first[crew] && wave.Contains(second[crew]) == ((stage - 11) % 5 >= 2),
                $"일반 해적 합류 시점 {stage}");
            bool finale = stage % 5 == 0;
            Require(wave.Count(Board.IsBoss) == (finale ? 1 : 0) && (!finale || wave.Last() == boss[crew]),
                $"보스 소환 시점 {stage}");
            Board board = new Board(rules, 9, null);
            board.Save.Stage = stage;
            Place(board, 16, 1, Wall);
            Require(board.Monsters[0].Kind == first[crew], $"첫 해적 실소환 {stage}");
            if (finale)
            {
                board.Save.Spawned = count - 1;
                board.Save.StageTime = rules.GetStage(stage).Interval - 1;
                // 보스가 단독 웨이브이면 직전 웨이브가 비어 있어야 다음 소환이 열린다.
                if (board.SpawnsFinished)
                {
                    board.Save.Monsters.Clear();
                    board = new Board(rules, 9, board.Save);
                }
                board.Tick();
                Require(board.Monsters.Any(enemy => enemy.Kind == boss[crew] && enemy.Health ==
                    rules.GetHealth(boss[crew], stage)), $"마지막 소환의 보스와 체력 {stage}");
            }
        }
        XElement invalid = new XElement(root);
        invalid.Element("Stages").Element("Stage").SetAttributeValue("enemies", "King Scout Scout Scout Scout");
        Require(!LobbyStageRules.TryParse(invalid.ToString(), out _, out _), "기본 편성의 보스 우회 등록");
        Board saved = new Board(rules, 7, null);
        Place(saved, 16, 1, Wall);
        Board.Monster ghost = new Board.Monster { Ghost = true, Cell = saved.Monsters[0].Cell };
        saved.Save.Monsters.Add(ghost);
        Require(saved.Save.TryRestoreLayout(rules), "정상 유령 복원");
        ghost.Kind = Kind.King;
        Require(!saved.Save.TryRestoreLayout(rules), "해적왕 기술을 가진 유령 복원");
        ghost.Kind = Kind.Scout;
        ghost.Ghost = false;
        ghost.Health = ghost.MaxHealth = 1;
        ghost.Reinforcement = true;
        Require(!saved.Save.TryRestoreLayout(rules), "초반 스테이지에서 불법 증원 복원");
        XElement crewRow = root.Element("Pirates").Element("Crew");
        crewRow.SetAttributeValue("boss", "Bomber");
        Require(!LobbyStageRules.TryParse(root.ToString(), out _, out _), "일반 적을 보스로 중복 등록");
        CheckPirateSkill(rules, 26, Kind.Potion);
        CheckPirateSkill(rules, 30, Kind.Moon);
        CheckPirateSkill(rules, 35, Kind.King);
        CheckReinforcementTarget(rules);
        Console.WriteLine("해적단 60단계 편성·보스 등장·회복·보호막·증원과 저장 복원 검증 통과");
    }

    /// <summary><paramref name="rules"/>에서 해적왕의 증원이 같은 웨이브의 연속 공격을 끊지 않는지 확인한다.</summary>
    private static void CheckReinforcementTarget(LobbyStageRules rules)
    {
        Board board = new Board(rules, 7, null);
        board.Save.Stage = 35;
        LobbyCard rabbit = Place(board, 4, 5, Rabbit);
        Board.Monster king = board.Monsters[0];
        king.Kind = Kind.King;
        king.MaxHealth = rules.GetHealth(Kind.King, 35);
        king.Health = king.MaxHealth / 2;
        board.Save.Spawned = rules.GetEnemyCount(35);
        board.Tick();
        board.Tick();
        Require(board.Monsters.Count == 3 && rabbit.Skill.LastTarget == king.TargetId, "증원 소환이 해적왕 표적을 초기화함");
    }

    /// <summary><paramref name="rules"/>의 <paramref name="stage"/>단계에서 <paramref name="kind"/>의 일회성 기술을 확인한다.</summary>
    private static void CheckPirateSkill(LobbyStageRules rules, int stage, Kind kind)
    {
        Board board = new Board(rules, 7, null);
        board.Save.Stage = stage;
        Place(board, 16, 1, Wall);
        Board.Monster pirate = board.Monsters[0];
        pirate.Kind = kind;
        pirate.MaxHealth = rules.GetHealth(kind, stage);
        pirate.Health = pirate.MaxHealth / 2;
        board.Save.Spawned = rules.GetEnemyCount(stage);
        board.Tick();
        board.Tick();
        Require(pirate.UsedSkill, $"{kind} 기술 미발동");
        Require(kind != Kind.Potion || pirate.Health > pirate.MaxHealth / 2, "물약 회복");
        Require(kind != Kind.Moon || pirate.Shielded, "혼자 남은 초승달 선장 보호막");
        int summoned = kind == Kind.King ? 2 : 0;
        Require(board.Monsters.Count(enemy => enemy.Reinforcement) == summoned, "해적왕 증원 수");
        JsonSerializerOptions json = new JsonSerializerOptions { IncludeFields = true };
        Board.Progress state = JsonSerializer.Deserialize<Board.Progress>(JsonSerializer.Serialize(board.Save, json), json);
        Require(state.TryRestoreLayout(rules), $"{kind} 진행 복원");
        if (kind == Kind.King)
        {
            Require(state.Monsters.Where(enemy => enemy.Reinforcement).Select(enemy => enemy.TargetId).Distinct().Count() == 2,
                "같은 초에 소환한 두 증원의 표적 번호가 같음");
            Board.Progress invalid = JsonSerializer.Deserialize<Board.Progress>(JsonSerializer.Serialize(state, json), json);
            invalid.Spawned--;
            Require(!invalid.TryRestoreLayout(rules), "해적왕 소환 전의 증원 복원");
            invalid.Spawned++;
            invalid.Monsters.Add(invalid.Monsters.Last());
            Require(!invalid.TryRestoreLayout(rules), "해적왕 증원 상한 초과");
        }
        Board restored = new Board(rules, 7, state);
        restored.Tick();
        Require(restored.Monsters[0].UsedSkill && restored.Monsters[0].Health == pirate.Health &&
            restored.Monsters[0].Shielded == pirate.Shielded &&
            restored.Monsters.Count(enemy => enemy.Reinforcement) == summoned, $"{kind} 재접속 후 중복 발동");
    }
}
