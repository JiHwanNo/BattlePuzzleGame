using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Battle.Pivot;

namespace Puzzle.Core
{
    /// <summary>
    /// 리플레이 재생에 필요한 모든 데이터를 담는 직렬화 가능한 클래스입니다.
    /// 동일한 시드와 입력 시퀀스를 재현하면 결정론적으로 같은 게임 결과를 얻을 수 있습니다.
    /// </summary>
    [Serializable]
    public class ReplayData
    {
        /// <summary> 종료 규칙과 기록 길이를 포함하는 현재 저장 형식입니다. </summary>
        public const int CurrentFormatVersion = 1;
        /// <summary> 유저 조작 성공만 콤보로 세는 현재 판정 버전입니다. </summary>
        public const int CurrentComboRuleVersion = 1;
        /// <summary>카운트다운 전에 빈칸을 채우고 초기 자동 연쇄의 득점과 피벗 충전을 제외하는 버전이다.</summary>
        public const int CurrentNumericRuleVersion = 3;
        /// <summary> 수치 계산 버전입니다. 필드가 없는 기존 기록의 0은 이전 실수 계산을 복원합니다. </summary>
        public int numericRuleVersion;
        /// <summary>막힌 링크 경로를 복구하는 규칙으로 기록했는지 표시합니다.</summary>
        public bool restoresBlockedLinks;
        /// <summary> 콤보 판정 버전입니다. 없는 기존 기록의 0은 자동 연쇄 포함 규칙을 사용합니다. </summary>
        public int comboRuleVersion;
        /// <summary> 없으면 이전 형식으로 읽으며 대전 상대로 사용하지 않습니다. </summary>
        public int formatVersion;
        /// <summary> 기록 당시의 종료 규칙입니다. </summary>
        public GameMode mode;
        /// <summary> 기록 당시의 제한 시간(초)입니다. </summary>
        public float timeLimit;
        /// <summary> 실행을 완료한 총 논리 틱 수입니다. 첫 입력 프레임은 0입니다. </summary>
        public ulong frameCount;
        /// <summary> 기록 종료 시점의 점수입니다. 재생 결과 검증에 사용합니다. </summary>
        public int finalScore;
        /// <summary>저장 당시 퍼즐 규칙의 내용 식별값이다. 구형 기록에는 없다.</summary>
        public string ruleFingerprint;
        public BattleDefenseSnapshot playerDefense;
        public BattleDefenseSnapshot opponentDefense;
        /// <summary>양쪽 전장에 적용한 정찰병의 한 칸 이동 틱 수다. 방어 규칙 버전의 값과 같아야 하며 구형 기록은 0이다.</summary>
        public int ScoutStepFrames;
        /// <summary>양쪽 전장에 적용한 새 정찰병의 체력이다. 방어 규칙 버전의 값과 같아야 하며 구형 기록은 0이다.</summary>
        public int ScoutHealth;
        /// <summary>방어 판정 3부터 저장하는 봉쇄 공격력, 유령 합류 주기와 원거리 피해율이다.</summary>
        public int ScoutAttack;
        public int GhostAttack;
        public int GhostSeconds;
        public int RangedDamagePercent;
        /// <summary>방어 판정 4부터 양쪽 전장에 적용한 역할별 피벗 효과와 백분율이다.</summary>
        public CardPivotRules CardPivot;
        /// <summary>방어 판정 5부터 저장하는 봉쇄 추가 피해의 주기와 상한이다.</summary>
        public BlockadePenalty Penalty;
        /// <summary>기록을 구분하는 식별값이다. 저장할 때 한 번 발급하며 구형 기록에는 없다.</summary>
        public string recordId;
        /// <summary>소환·이동·사격 판정에 적용한 방어 규칙 버전이다. 결과를 남기지 않던 구형 기록은 0이다.</summary>
        public int defenseRuleVersion;
        /// <summary>대전한 상대 기록의 식별값이다. 상대가 없거나 상대 기록이 구형이면 비어 있다.</summary>
        public string opponentRecordId;
        /// <summary>대전한 상대 기록의 <see cref="ComputeInputHash"/> 값이다. 첫 기록 도전은 비어 있다.</summary>
        public string opponentInputHash;
        /// <summary>양쪽 방어선으로 전투를 진행해 아래 두 결과를 기록했는지 나타낸다.</summary>
        public bool hasDefenseResult;
        /// <summary>내 방어선에 상대의 정찰병이 들어온 전투의 종료 결과다.</summary>
        public BattleDefenseResult playerFieldResult;
        /// <summary>상대 방어선에 내 정찰병이 들어간 전투의 종료 결과다.</summary>
        public BattleDefenseResult opponentFieldResult;
        /// <summary>상대가 보낸 정찰병 소환과 내 피벗 전환 기록입니다. 방어 리플레이는 내 방어선과 이 기록만으로 재생합니다.</summary>
        public BattleSummonTimeline playerFieldSummons;
        /// <summary>내가 보낸 정찰병 소환과 상대 피벗 전환 기록입니다. 서버는 퍼즐 재생에서 다시 센 값과 대조합니다.</summary>
        public BattleSummonTimeline opponentFieldSummons;

        /// <summary> 기록 당시 피벗 규칙입니다. 없는 기존 기록은 기본 설정으로 표시합니다. </summary>
        public PivotSettings pivotSettings;

        /// <summary> 지원하는 60초 또는 90초 규칙으로 완료한 대전 기록인지 검사합니다. </summary>
        /// <returns>지원하는 제한 시간까지 완주한 기록이면 true</returns>
        public bool IsCompleteBattleRecord()
        {
            if (formatVersion != CurrentFormatVersion || mode != GameMode.Battle ||
                comboRuleVersion < 0 || comboRuleVersion > CurrentComboRuleVersion ||
                numericRuleVersion < 0 || numericRuleVersion > CurrentNumericRuleVersion ||
                randomVersion < 0 || randomVersion > PuzzleRandom.CurrentVersion ||
                (timeLimit != 60f && timeLimit != GameSpec.BattleDurationSeconds) ||
                frameCount != (ulong)(timeLimit * GameSpec.LogicFramesPerSecond) ||
                finalScore < 0 || ScoutStepFrames < 0 || ScoutHealth < 0 || inputs == null || inputEnds == null ||
                string.IsNullOrEmpty(ruleAddress) || string.IsNullOrEmpty(stageAddress))
            {
                return false;
            }
            if (pivotSettings != null && !pivotSettings.IsValid())
            {
                return false;
            }
            for (int i = 0; i < inputs.Count; i++)
            {
                if (inputs[i].frame >= frameCount || (i > 0 && inputs[i].frame < inputs[i - 1].frame))
                {
                    return false;
                }
            }
            for (int i = 0; i < inputEnds.Count; i++)
            {
                if (inputEnds[i].frame >= frameCount || (i > 0 && inputEnds[i].frame < inputEnds[i - 1].frame))
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary><paramref name="currentSettings"/>와 기록의 대전 규칙을 대조하고, <paramref name="isLink"/>이면 링크 복구 규칙도 검사합니다.</summary>
        public bool HasCompatibleBattleRules(PivotSettings currentSettings, bool isLink = false) =>
            HasCompatibleBattleRules(currentSettings, isLink ? PuzzleType.Link : RecordedPuzzleType);

        /// <summary><paramref name="puzzleType"/>에서 기록 당시 득점 규칙이 같고 피벗 설정이 <paramref name="currentSettings"/>와 일치하는지 확인한다.</summary>
        internal bool HasCompatibleBattleRules(PivotSettings currentSettings, PuzzleType puzzleType)
        {
            // 초기 자동 득점은 3매치에만 있었다. 링크는 버전 2, 탭은 버전 1부터 마지막 틱까지 득점한다.
            bool sameScoring = numericRuleVersion == CurrentNumericRuleVersion ||
                (puzzleType == PuzzleType.Link && numericRuleVersion == 2) ||
                (puzzleType == PuzzleType.TapMatch && numericRuleVersion >= 1);
            if ((puzzleType == PuzzleType.Link && !restoresBlockedLinks) || !IsCompleteBattleRecord() || timeLimit != GameSpec.BattleDurationSeconds ||
                comboRuleVersion != CurrentComboRuleVersion || !sameScoring || currentSettings == null || !currentSettings.IsValid())
            {
                return false;
            }
            return currentSettings.HasSameRules(pivotSettings);
        }

        /// <summary>재생 결과를 결정하는 시드·입력·규칙·방어선만 정해진 순서로 이어 SHA-256으로 식별한다.
        /// 기록 시각, 식별값, 상대 정보와 전투 결과는 제외하므로 같은 플레이는 언제나 같은 값이다.</summary>
        public string ComputeInputHash()
        {
            StringBuilder text = new StringBuilder(1024);
            CanonicalText.Append(text, formatVersion);
            CanonicalText.Append(text, numericRuleVersion);
            CanonicalText.Append(text, comboRuleVersion);
            CanonicalText.Append(text, restoresBlockedLinks ? 1 : 0);
            CanonicalText.Append(text, (int)mode);
            CanonicalText.Append(text, frameCount);
            CanonicalText.Append(text, finalScore);
            CanonicalText.Append(text, (int)RecordedPuzzleType);
            CanonicalText.Append(text, ruleFingerprint);
            CanonicalText.Append(text, ruleAddress);
            CanonicalText.Append(text, stageAddress);
            CanonicalText.Append(text, stageJson);
            CanonicalText.Append(text, randomSeed);
            CanonicalText.Append(text, randomVersion);
            AppendInputs(text);
            AppendPivot(text);
            BattleDefenseSnapshot.AppendCanonical(text, playerDefense);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] digest = sha.ComputeHash(Encoding.UTF8.GetBytes(text.ToString()));
                StringBuilder hex = new StringBuilder(digest.Length * 2);
                foreach (byte value in digest)
                {
                    hex.Append(value.ToString("x2", CultureInfo.InvariantCulture));
                }
                return hex.ToString();
            }
        }

        /// <summary>좌표 입력과 입력 종료를 기록 순서대로 <paramref name="text"/>에 잇는다. 없는 목록은 빈 목록과 같게 다룬다.</summary>
        private void AppendInputs(StringBuilder text)
        {
            int inputCount = inputs == null ? 0 : inputs.Count;
            CanonicalText.Append(text, inputCount);
            for (int i = 0; i < inputCount; i++)
            {
                InputRecord input = inputs[i];
                CanonicalText.Append(text, input.frame);
                CanonicalText.Append(text, input.sequence);
                CanonicalText.Append(text, input.position.X);
                CanonicalText.Append(text, input.position.Y);
            }
            int endCount = inputEnds == null ? 0 : inputEnds.Count;
            CanonicalText.Append(text, endCount);
            for (int i = 0; i < endCount; i++)
            {
                CanonicalText.Append(text, inputEnds[i].frame);
                CanonicalText.Append(text, inputEnds[i].sequence);
            }
        }

        /// <summary>피벗 규칙을 <paramref name="text"/>에 잇는다. 설정이 없는 구형 기록은 재생과 같이 기본 설정으로 다룬다.</summary>
        private void AppendPivot(StringBuilder text)
        {
            PivotSettings pivot = pivotSettings;
            if (pivot == null)
            {
                pivot = new PivotSettings();
            }
            CanonicalText.Append(text, pivot.Capacity);
            CanonicalText.Append(text, pivot.DrainCapacity);
            CanonicalText.Append(text, pivot.ChargePerBlockUnits);
            CanonicalText.Append(text, pivot.ChargeComboStep);
            CanonicalText.Append(text, pivot.ChargeBonusPerStepUnits);
            CanonicalText.Append(text, pivot.DrainPerSecond);
            CanonicalText.Append(text, pivot.DrainReductionPercentPerCombo);
            CanonicalText.Append(text, pivot.MinimumDrainPercent);
            CanonicalText.Append(text, pivot.RefillPercentPerRapidCombo);
            // 과거 기록은 기존 식별자를 유지한다.
            if (pivot.RefillLimitPercentOfDrain != 0)
            {
                CanonicalText.Append(text, pivot.RefillLimitPercentOfDrain);
            }
            CanonicalText.Append(text, pivot.ComboWindowTicks);
            CanonicalText.Append(text, pivot.LinkNeighborClear ? 1 : 0);
            CanonicalText.Append(text, pivot.SquareNeighborClear ? 1 : 0);
        }

        /// <summary>최신 완주 기록을 보관할 퍼즐 종류다. 이전 기록은 규칙 주소로 복원한다.</summary>
        public PuzzleType puzzleType;
        /// <summary>기록의 퍼즐 종류를 반환하고, 필드가 없는 구형 기록은 당시 규칙 주소로 구분한다.</summary>
        internal PuzzleType RecordedPuzzleType
        {
            get
            {
                if (puzzleType == PuzzleType.None)
                {
                    return ruleAddress switch
                    {
                        "ThreeMatchRule" => PuzzleType.ThreeMatch,
                        "LinkMatchRule" => PuzzleType.Link,
                        "TapMatchRule" => PuzzleType.TapMatch,
                        _ => PuzzleType.None
                    };
                }
                return puzzleType == PuzzleType.ThreeMatch || puzzleType == PuzzleType.Link || puzzleType == PuzzleType.TapMatch
                    ? puzzleType : PuzzleType.None;
            }
        }
        /// <summary> 규칙 JSON의 Addressable 에셋 주소 </summary>
        public string ruleAddress;

        /// <summary> 스테이지 JSON의 Addressable 에셋 주소 </summary>
        public string stageAddress;

        /// <summary> 리플레이 기록 시점의 스테이지 JSON 스냅샷 </summary>
        public string stageJson;

        /// <summary> 게임에 사용된 난수 시드 </summary>
        public int randomSeed;

        /// <summary>시드에서 난수열을 만드는 방식의 버전이다. 필드가 없는 구형 기록의 0은 System.Random 난수열로 재생한다.</summary>
        public int randomVersion;

        /// <summary> 유저의 입력(클릭/터치) 기록 리스트 </summary>
        public List<InputRecord> inputs;

        /// <summary> 유저의 입력 종료(포인터 릴리즈) 기록 리스트 </summary>
        public List<InputEndRecord> inputEnds;

        /// <summary> 리플레이가 기록된 일시 (ISO 8601 형식) </summary>
        public string recordedAt;
    }

    /// <summary>대전 시작 시 로비에서 복사한 방어선의 지형과 배치 카드를 보관한다.</summary>
    [Serializable]
    public sealed class BattleDefenseSnapshot
    {
        /// <summary>버전 8부터 봉쇄 피해율을 적용할 원거리 유닛을 구분한다.</summary>
        public const int CurrentVersion = 8;
        private const int Version6ZoneColumns = 3;
        public int SpawnZoneColumns;
        public int ExitZoneColumns;
        /// <summary>버전 6은 양쪽 세 열, 그 이전 기록은 단일 출구 판정을 유지한다.</summary>
        public int SpawnColumns => Version >= 7 ? SpawnZoneColumns : Version == 6 ? Version6ZoneColumns : 0;
        public int ExitColumns => Version >= 7 ? ExitZoneColumns : Version == 6 ? Version6ZoneColumns : 0;
        public int Version;
        public int Width;
        public int Height;
        public int Entrance;
        public int Exit;
        public int RouteLength;
        public List<PlacedCard> Cards;

        /// <summary>한 셀의 캐릭터와 시작 시점 능력치, 트랩의 발동·재충전 상태를 기록한다.</summary>
        [Serializable]
        public sealed class PlacedCard
        {
            public string UnitKey;
            public int Cell;
            public int Attack;
            public int Defense;
            public bool IsRanged;
            public int MaxHealth;
            public int RemainingHealth;
            public int Range;
            /// <summary>기본 공격 주기다. 공격하지 않는 카드는 0이다.</summary>
            public int AttackIntervalFrames;
            /// <summary>버전 3부터 기록하는 기본 공격 셀 모양(<see cref="Puzzle.Core.AttackShape"/> 값)이다.</summary>
            public int AttackShape;
            /// <summary>버전 3부터 기록하는 왼쪽·오른쪽·위·아래 도달 칸 수다.</summary>
            public int ReachLeft;
            public int ReachRight;
            public int ReachUp;
            public int ReachDown;
            public UnitTrait Trait;
            public TrapEffect Effect;
            public int EffectValue;
            public int StunSeconds;
            public int RechargeSeconds;
            public int RemainingRechargeSeconds;
        }

        /// <summary><paramref name="card"/>의 사격 주기를 읽고 버전 1에만 당시 원거리 카드의 1초 주기를 복원한다.</summary>
        internal int GetAttackIntervalFrames(PlacedCard card)
        {
            if (Version == 1)
            {
                // 버전 1의 사수는 사거리 2~3칸, 길막 유닛은 1칸, 트랩은 0칸으로 저장했다.
                bool ranged = card.Range >= 2 && card.RechargeSeconds == 0;
                return ranged ? GameSpec.LogicFramesPerSecond : 0;
            }
            return card.AttackIntervalFrames;
        }

        /// <summary><paramref name="card"/>의 기본 공격 범위를 읽고, 셀 모양을 기록하지 않던 버전 2 이하는 사거리 반경의 마름모로 복원한다.</summary>
        internal AttackArea GetAttackArea(PlacedCard card)
        {
            if (Version < 3)
            {
                return AttackArea.Diamond(card.Range);
            }
            return new AttackArea((AttackShape)card.AttackShape, card.ReachLeft, card.ReachRight, card.ReachUp, card.ReachDown);
        }

        /// <summary>전투에 쓸 수 있는 <paramref name="snapshot"/>인지 확인한다. JSON이 빈 객체로 복원한 버전 0은 배치 없음으로 본다.</summary>
        internal static bool IsPresent(BattleDefenseSnapshot snapshot) => snapshot != null && snapshot.Version != 0;

        /// <summary><paramref name="left"/>와 <paramref name="right"/>의 지형과 카드 능력치가 나열 순서와 관계없이 같은지 확인한다.</summary>
        internal static bool HasSameContent(BattleDefenseSnapshot left, BattleDefenseSnapshot right)
        {
            StringBuilder leftText = new StringBuilder();
            StringBuilder rightText = new StringBuilder();
            AppendCanonical(leftText, left);
            AppendCanonical(rightText, right);
            return leftText.ToString() == rightText.ToString();
        }

        /// <summary><paramref name="snapshot"/>의 지형과 카드를 셀 번호 순으로 <paramref name="text"/>에 잇는다. 배치가 없으면 0만 남긴다.</summary>
        internal static void AppendCanonical(StringBuilder text, BattleDefenseSnapshot snapshot)
        {
            if (!IsPresent(snapshot))
            {
                CanonicalText.Append(text, 0);
                return;
            }
            CanonicalText.Append(text, snapshot.Version);
            CanonicalText.Append(text, snapshot.Width);
            CanonicalText.Append(text, snapshot.Height);
            if (snapshot.Version >= 7)
            {
                CanonicalText.Append(text, snapshot.SpawnZoneColumns);
                CanonicalText.Append(text, snapshot.ExitZoneColumns);
            }
            CanonicalText.Append(text, snapshot.Entrance);
            CanonicalText.Append(text, snapshot.Exit);
            CanonicalText.Append(text, snapshot.RouteLength);
            List<PlacedCard> cards = new List<PlacedCard>();
            if (snapshot.Cards != null)
            {
                foreach (PlacedCard card in snapshot.Cards)
                {
                    if (card != null)
                    {
                        cards.Add(card);
                    }
                }
            }
            // 유효한 배치는 셀이 겹치지 않으므로 셀 번호만으로 순서가 하나로 정해진다.
            cards.Sort((a, b) => a.Cell.CompareTo(b.Cell));
            CanonicalText.Append(text, cards.Count);
            foreach (PlacedCard card in cards)
            {
                CanonicalText.Append(text, card.UnitKey);
                CanonicalText.Append(text, card.Cell);
                CanonicalText.Append(text, card.Attack);
                CanonicalText.Append(text, card.Defense);
                CanonicalText.Append(text, card.MaxHealth);
                CanonicalText.Append(text, card.RemainingHealth);
                CanonicalText.Append(text, card.Range);
                CanonicalText.Append(text, card.AttackIntervalFrames);
                CanonicalText.Append(text, card.StunSeconds);
                CanonicalText.Append(text, card.RechargeSeconds);
                CanonicalText.Append(text, card.RemainingRechargeSeconds);
                // 지난 버전의 내용 해시는 그대로 두고 버전 3의 공격 범위만 뒤에 잇는다.
                if (snapshot.Version >= 3)
                {
                    CanonicalText.Append(text, card.AttackShape);
                    CanonicalText.Append(text, card.ReachLeft);
                    CanonicalText.Append(text, card.ReachRight);
                    CanonicalText.Append(text, card.ReachUp);
                    CanonicalText.Append(text, card.ReachDown);
                }
                if (snapshot.Version >= 4)
                {
                    CanonicalText.Append(text, (int)card.Effect);
                    CanonicalText.Append(text, card.EffectValue);
                }
                if (snapshot.Version >= 5)
                {
                    CanonicalText.Append(text, (int)card.Trait);
                }
                if (snapshot.Version >= 8)
                {
                    CanonicalText.Append(text, card.IsRanged ? 1 : 0);
                }
            }
        }

        /// <summary>로비와 기록 복원에 허용하는 열·행 수다. 격자와 경로 두 개를 그릴 때도 단일 UI 메시 한도 안에 둔다.</summary>
        public const int MinWidth = 20;
        public const int MaxWidth = 60;
        public const int MinHeight = 10;
        public const int MaxHeight = 30;

        /// <summary>저장된 <paramref name="width"/>열과 <paramref name="height"/>행을 메모리 할당 전에 검사한다.</summary>
        public static bool SupportsSize(int width, int height) =>
            width >= MinWidth && width <= MaxWidth && height >= MinHeight && height <= MaxHeight;

        /// <summary>기록 버전과 셀 범위, 카드 중복 및 능력치가 재생 가능한지 확인한다.</summary>
        public bool IsValid()
        {
            if (Version < 1 || Version > CurrentVersion || !SupportsSize(Width, Height) ||
                (Version < 3 && (Width != 20 || Height != 10)) || Entrance < 0 || Entrance >= Width * Height ||
                Exit < 0 || Exit >= Width * Height || Entrance == Exit || RouteLength < -1 ||
                RouteLength == 0 || RouteLength >= Width * Height || Cards == null || Cards.Count > Width * Height - 2)
            {
                return false;
            }
            if (Version >= 6 && (SpawnColumns < 1 || ExitColumns < 1 || SpawnColumns >= Width - ExitColumns ||
                Entrance % Width != 0 || Exit % Width != Width - 1))
            {
                return false;
            }
            HashSet<int> occupied = new HashSet<int>();
            foreach (PlacedCard card in Cards)
            {
                if (card == null || string.IsNullOrEmpty(card.UnitKey) || card.Cell < 0 || card.Cell >= Width * Height ||
                    card.Cell == Entrance || card.Cell == Exit || !occupied.Add(card.Cell) || card.RemainingHealth <= 0 ||
                    (card.Cell % Width < SpawnColumns || card.Cell % Width >= Width - ExitColumns) ||
                    card.RemainingHealth > card.MaxHealth || card.Attack < 0 || card.Defense < 0 || card.Range < 0 ||
                    card.StunSeconds < 0 || card.RechargeSeconds < 0 || card.RemainingRechargeSeconds < 0 ||
                    card.RemainingRechargeSeconds > card.RechargeSeconds)
                {
                    return false;
                }
                if ((Version >= 8 && card.IsRanged && card.RechargeSeconds > 0) ||
                    !TrapRules.ValidEffect(Version, card) ||
                    (card.Trait != UnitTrait.None && (Version < 5 || card.AttackIntervalFrames <= 0 ||
                        card.Trait < UnitTrait.Focus || card.Trait > UnitTrait.Push)))
                {
                    return false;
                }
                if (Version == 2 && (card.AttackIntervalFrames < 0 ||
                    (card.AttackIntervalFrames > 0 && (card.Range == 0 || card.RechargeSeconds > 0))))
                {
                    return false;
                }
                if (Version >= 3)
                {
                    AttackArea area = GetAttackArea(card);
                    // 공격하는 카드는 닿는 칸이 있어야 하고 트랩은 기본 공격을 하지 않는다.
                    if (!area.IsValid(Math.Max(Width, Height) - 1) || card.AttackIntervalFrames < 0 ||
                        (card.AttackIntervalFrames > 0 && (area.IsEmpty || card.RechargeSeconds > 0)))
                    {
                        return false;
                    }
                }
            }
            return true;
        }
    }

    /// <summary>한 전장의 종료 시점 소환·처치·생존 수와, 모든 소환·이동·피격을 순서대로 접은 검증값이다.</summary>
    [Serializable]
    public struct BattleDefenseResult
    {
        public int Spawned;
        public int Defeated;
        public int Survivors;
        public ulong Checksum;

        /// <summary><paramref name="other"/>와 마릿수 및 진행 검증값이 모두 같은지 확인한다.</summary>
        public bool Matches(BattleDefenseResult other) =>
            Spawned == other.Spawned && Defeated == other.Defeated && Survivors == other.Survivors && Checksum == other.Checksum;
    }

    /// <summary>기기와 언어 설정에 관계없이 같은 문자열이 나오도록 값을 길이나 구분자와 함께 잇는다.</summary>
    internal static class CanonicalText
    {
        /// <summary><paramref name="value"/>를 문화권과 무관한 10진수로 <paramref name="text"/>에 잇는다.</summary>
        internal static void Append(StringBuilder text, long value)
        {
            text.Append(value.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        /// <summary>부호 없는 <paramref name="value"/>를 문화권과 무관한 10진수로 <paramref name="text"/>에 잇는다.</summary>
        internal static void Append(StringBuilder text, ulong value)
        {
            text.Append(value.ToString(CultureInfo.InvariantCulture)).Append(';');
        }

        /// <summary><paramref name="value"/>를 길이와 함께 <paramref name="text"/>에 이어 구분자가 섞인 문자열도 구분한다. 없는 문자열은 빈 문자열로 본다.</summary>
        internal static void Append(StringBuilder text, string value)
        {
            if (value == null)
            {
                value = string.Empty;
            }
            text.Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append(';');
        }
    }

}
