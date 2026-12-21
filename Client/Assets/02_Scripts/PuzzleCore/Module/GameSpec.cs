using System;
using System.Collections.Generic;
using Battle.Pivot;

namespace Puzzle.Core
{
    /// <summary>
    /// 게임 전체의 사양과 데이터를 관리하는 클래스입니다.
    /// 스테이지 정보, 게임 규칙, 사용 가능한 블록 목록을 포함합니다.
    /// </summary>
    [Serializable]
    public class GameSpec
    {
        /// <summary> 초당 논리 틱 수입니다. Unity의 고정 간격은 0.02초로 설정합니다. </summary>
        public const int LogicFramesPerSecond = 50;
        /// <summary> 대전 한 판의 공통 제한 시간입니다. </summary>
        public const int BattleDurationSeconds = 90;
        /// <summary> 대전 한 판의 총 논리 틱 수입니다. </summary>
        public const int BattleFrameCount = LogicFramesPerSecond * BattleDurationSeconds;
        /// <summary>배틀 정찰병의 초기 기본 체력이며 구형 기록 복원에도 사용한다.</summary>
        public const int DefaultScoutHealth = 12;
        /// <summary> 게임 종료 규칙입니다. 기존 데이터의 기본값은 스테이지입니다. </summary>
        public GameMode mode;
        /// <summary> 이전 기록 재생에서만 자동 연쇄를 콤보에 포함하는 규칙을 복원합니다. </summary>
        [NonSerialized]
        public bool UseLegacyAutomaticCombos;
        /// <summary> 리플레이에서 기록 당시 대전 제한 시간을 사용할지 여부입니다. </summary>
        [NonSerialized]
        public bool UseRecordedBattleDuration;
        /// <summary> 이전 수치 규칙 리플레이에서만 실수 기반 계산을 복원합니다. </summary>
        [NonSerialized]
        public bool UseLegacyNumericRules;
        /// <summary>수치 규칙 0·1의 대전 기록에서는 마지막 틱의 3매치·링크 득점을 생략한다.</summary>
        [NonSerialized]
        public bool UseLegacyFinalTickScoring;
        /// <summary>수치 규칙 0~2의 기록에서는 첫 틱의 빈칸 보충과 초기 연쇄 보상을 복원한다.</summary>
        [NonSerialized]
        public bool UseLegacyOpening;
        /// <summary>난수열 버전이 없는 기록에서만 당시의 System.Random 난수열을 복원한다.</summary>
        [NonSerialized]
        public bool UseLegacyRandom;
        /// <summary>이전 링크 기록의 막힌 배치를 그대로 재생합니다.</summary>
        [NonSerialized]
        public bool UseLegacyLinkLayout;
        /// <summary> Rule JSON에서 주입한 피벗 규칙입니다. 대전 진입 시 검증합니다. </summary>
        public PivotSettings pivotSettings;
        /// <summary> 현재 스테이지의 세부 구성 데이터 </summary>
        public StageData stageData;
        
        /// <summary> 게임 진행에 적용되는 규칙 데이터 </summary>
        public RuleData rule;
        
        /// <summary> 게임 내에서 사용 가능한 모든 블록의 정의 목록 </summary>
        public List<BlockData> blocks;

        /// <summary> 결정론적 리플레이를 위한 난수 시드 </summary>
        public int randomSeed;

        /// <summary>대전 시작 시 적용한 규칙 내용의 식별값이다.</summary>
        public string RuleFingerprint;
        /// <summary>이번 경기 시작 시 고정한 내 방어선이다.</summary>
        public BattleDefenseSnapshot PlayerDefense;
        /// <summary>상대 기록에서 복원한 방어선이다.</summary>
        public BattleDefenseSnapshot OpponentDefense;

        /// <summary>현재 대전 규칙에서 마지막 틱에 확정된 매칭을 종료 전에 처리하는지 나타낸다.</summary>
        internal bool ScoresFinalBattleTick => mode == GameMode.Battle && !UseLegacyFinalTickScoring;

        /// <summary>대전 규칙과 초기 배치, 생성기가 기믹 없는 기본 블럭만 사용하는지 검사한다.</summary>
        /// <returns>정의와 맵의 모든 블럭 참조가 대전용 기본 블럭이면 참이다.</returns>
        public bool HasOnlyBasicBattleBlocks()
        {
            if (blocks == null || blocks.Count == 0 || stageData == null || stageData.cells == null)
            {
                return false;
            }

            DestroyType expected = rule.puzzleType == PuzzleType.TapMatch ? DestroyType.Splash : DestroyType.Three_Match;
            HashSet<string> ids = new HashSet<string>();
            foreach (BlockData block in blocks)
            {
                if (block == null || block.blockId is not ("100-1" or "100-2" or "100-3" or "100-4" or "100-5") ||
                    !ids.Add(block.blockId) || block.life != 1 || block.destroyType != expected ||
                    (block.gimmickIds != null && block.gimmickIds.Count > 0))
                {
                    return false;
                }
            }

            foreach (CellData cell in stageData.cells)
            {
                if (cell == null || (!string.IsNullOrEmpty(cell.block_id) && !ids.Contains(cell.block_id)))
                {
                    return false;
                }
                if (cell.generator_block_ids != null)
                {
                    foreach (string id in cell.generator_block_ids)
                    {
                        if (!ids.Contains(id))
                        {
                            return false;
                        }
                    }
                }
            }
            return true;
        }

        /// <summary> blockId → BlockData 빠른 조회용 캐시 (최초 GetBlock 호출 시 구축) </summary>
        [NonSerialized]
        private Dictionary<string, BlockData> _blockCache;

        /// <summary>
        /// 현재 설정된 게임 규칙 데이터를 반환합니다.
        /// </summary>
        /// <returns>적용 중인 RuleData 객체</returns>
        public RuleData GetRule() => rule;

        /// <summary>
        /// 특정 블록 ID에 해당하는 블록 정보를 검색하여 반환합니다.
        /// </summary>
        /// <param name="blockId">검색할 블록의 고유 식별자</param>
        /// <returns>블록 데이터 (없을 경우 null)</returns>
        public BlockData GetBlock(string blockId)
        {
            if (blocks == null)
            {
                return null;
            }

            if (_blockCache == null)
            {
                _blockCache = new Dictionary<string, BlockData>(blocks.Count);
                for (int i = 0; i < blocks.Count; i++)
                {
                    if (blocks[i] != null && !_blockCache.ContainsKey(blocks[i].blockId))
                    {
                        _blockCache.Add(blocks[i].blockId, blocks[i]);
                    }
                }
            }

            return _blockCache.TryGetValue(blockId, out BlockData data) ? data : null;
        }
    }

    /// <summary>
    /// 스테이지의 전체적인 구조와 크기를 정의하는 데이터 클래스입니다.
    /// </summary>
    [Serializable]
    public class StageData
    {
        /// <summary> 스테이지의 고유 식별 번호 </summary>
        public int stage_id;
        
        /// <summary> 스테이지 보드의 가로 너비 (칸 수) </summary>
        public int stage_width;
        
        /// <summary> 스테이지 보드의 세로 높이 (칸 수) </summary>
        public int stage_height;
        
        /// <summary> 스테이지를 구성하는 개별 셀(Cell)들의 상세 데이터 목록 </summary>
        public List<CellData> cells;

        /// <summary> 맵 크기와 모든 셀 좌표가 유효한 범위에 있는지 검사합니다. </summary>
        /// <returns>양수 크기와 범위 안의 셀 목록이면 true</returns>
        public bool HasValidCoordinates()
        {
            if (stage_width <= 0 || stage_height <= 0 || cells == null)
            {
                return false;
            }
            for (int i = 0; i < cells.Count; i++)
            {
                CellData cell = cells[i];
                if (cell == null || cell.x < 0 || cell.x >= stage_width || cell.y < 0 || cell.y >= stage_height)
                {
                    return false;
                }
            }
            return true;
        }
    }

    /// <summary>
    /// 스테이지 보드 상의 특정 칸(Cell)에 대한 정보를 담는 클래스입니다.
    /// </summary>
    [Serializable]
    public class CellData
    {
        /// <summary> 셀의 X 좌표 (열 위치) </summary>
        public int x;
        
        /// <summary> 셀의 Y 좌표 (행 위치) </summary>
        public int y;
        
        /// <summary> 해당 셀에 배치될 기본 블록의 ID </summary>
        public string block_id;
        
        /// <summary> 셀에 깔린 패널(바닥)의 유형 ID </summary>
        public int panel_id;
        
        /// <summary> 셀 자체의 특성이나 속성 (예: 빈 칸, 장애물 칸 등) </summary>
        public int cell_type;

        /// <summary> 생성기(Generator)일 경우 생성될 블럭들의 아이디 목록 </summary>
        public List<string> generator_block_ids;
    }
}
