using System;

namespace Battle.Pivot
{
    /// <summary> 퍼즐 보드와 Unity에 의존하지 않는 피벗 충전 및 유지 상태 머신입니다. </summary>
    public sealed class PivotMode
    {
        /// <summary> 실행 시작 시 고정한 설정입니다. </summary>
        private readonly PivotSettings _settings;
        /// <summary> 직전 유저 매칭 성공 이후 흐른 틱 수이며 콤보 판정 범위까지만 증가합니다. </summary>
        private long _ticksSincePlayerMatch;
        /// <summary> 소비량 계산에서 정수 단위 미만으로 남은 분자입니다. </summary>
        private long _drainRemainder;
        /// <summary>직전 유저 매칭 또는 발동부터 실제로 소비한 양이다.</summary>
        private long _spentSinceMatch;
        /// <summary> 초당 논리 틱 수입니다. 호출자는 동일한 주기로 진행해야 합니다. </summary>
        public const int TicksPerSecond = 50;
        /// <summary> 게이지 1점을 표현하는 내부 정수 단위 수입니다. </summary>
        public const int UnitsPerPoint = 100;
        /// <summary> 이번 실행에서 피벗 기능이 허용되는지 여부입니다. </summary>
        public bool IsEnabled { get; }
        /// <summary> 게이지를 소비하며 피벗 모드가 유지 중인지 여부입니다. </summary>
        public bool IsActive { get; private set; }
        /// <summary> 현재 충전량 또는 잔여 게이지이며 1단위는 0.01점입니다. </summary>
        public int GaugeUnits { get; private set; }
        /// <summary> 표시용 게이지 점수입니다. 판정에는 정수 단위를 사용합니다. </summary>
        public float GaugePoints => (float)GaugeUnits / UnitsPerPoint;
        /// <summary> 현재 단계의 최대치에 대한 정수 백분율입니다. 만충일 때만 100%를 표시합니다. </summary>
        public int GaugePercent => (int)((long)GaugeUnits * 100 / ((long)Capacity * UnitsPerPoint));
        /// <summary> 만충 전 반올림으로 1이 되지 않게 보정한 표시용 게이지 비율입니다. </summary>
        public float GaugeRatio
        {
            get
            {
                long capacityUnits = (long)Capacity * UnitsPerPoint;
                float ratio = (float)((double)GaugeUnits / capacityUnits);
                if (GaugeUnits < capacityUnits && ratio >= 1f)
                {
                    // 1보다 작은 가장 큰 float 값으로 미충전 상태를 유지합니다.
                    return 0.99999994f;
                }
                return ratio;
            }
        }
        /// <summary> 충전 중에는 발동 기준, 활성 중에는 소모 게이지의 최대 점수입니다. </summary>
        public int Capacity => IsActive ? _settings.ActiveCapacity : _settings.Capacity;
        /// <summary> 현재 적용되는 기본 소비 속도의 백분율입니다. </summary>
        public int CurrentDrainPercent { get; private set; }
        /// <summary> 피버와 독립적으로 세는 빠른 연속 유저 매칭 콤보입니다. </summary>
        public int ComboCount { get; private set; }
        /// <summary> 종료되어 추가 입력과 틱을 받지 않는지 여부입니다. </summary>
        public bool IsStopped { get; private set; }

        /// <summary> 독립 피벗 상태를 생성합니다. </summary>
        /// <param name="isEnabled">현재 게임에서 피벗을 허용할지 여부</param>
        /// <param name="settings">활성 기능에 적용할 설정이며 비활성 기능에서는 검증하지 않음</param>
        public PivotMode(bool isEnabled, PivotSettings settings)
        {
            if (isEnabled)
            {
                if (settings == null)
                {
                    throw new ArgumentNullException(nameof(settings));
                }
                _settings = settings.CopyValidated();
            }
            else
            {
                // 스테이지에서는 대전 설정 오류가 본게임 실행을 막지 않도록 무시합니다.
                _settings = new PivotSettings();
            }
            IsEnabled = isEnabled;
            ResetCombo();
        }

        /// <summary> 한 틱의 파괴 결과를 반영하고 활성 게이지를 소비합니다. </summary>
        /// <param name="destroyedBlocks">이번 틱에 실제로 파괴된 블럭 수</param>
        /// <param name="successfulPlayerMatches">이번 틱에 유저 조작으로 매칭을 성공한 횟수</param>
        public void AdvanceTick(int destroyedBlocks, int successfulPlayerMatches = 0)
        {
            if (destroyedBlocks < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(destroyedBlocks));
            }
            if (successfulPlayerMatches < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(successfulPlayerMatches));
            }
            if (!IsEnabled || IsStopped)
            {
                return;
            }

            _ticksSincePlayerMatch = Math.Min((long)_settings.ComboWindowTicks + 1, _ticksSincePlayerMatch + 1);
            if (_ticksSincePlayerMatch > _settings.ComboWindowTicks)
            {
                ComboCount = 0;
                CurrentDrainPercent = 100;
            }
            int rapidCombos = ComboCount > 0 ? successfulPlayerMatches : Math.Max(0, successfulPlayerMatches - 1);
            if (successfulPlayerMatches > 0)
            {
                // 자동 매칭과 폭탄·피벗 추가 파괴는 유저 매칭 성공 횟수를 늘리지 않습니다.
                ComboCount = (int)Math.Min(int.MaxValue, (long)ComboCount + successfulPlayerMatches);
                _ticksSincePlayerMatch = 0;
            }

            if (!IsActive)
            {
                // 설정된 콤보 단계마다 블럭당 정수 충전 보너스를 적용합니다.
                long chargePerBlock = _settings.ChargePerBlockUnits +
                    (long)(ComboCount / _settings.ChargeComboStep) * _settings.ChargeBonusPerStepUnits;
                long remaining = (long)_settings.Capacity * UnitsPerPoint - GaugeUnits;
                // 실제 부족량까지만 곱셈에 사용하여 큰 입력에서도 오버플로를 막습니다.
                long charge = Math.Min(remaining, Math.Min(remaining, chargePerBlock) * destroyedBlocks);
                GaugeUnits += (int)charge;
                if (GaugeUnits == _settings.Capacity * UnitsPerPoint)
                {
                    IsActive = true;
                    GaugeUnits = _settings.ActiveCapacity * UnitsPerPoint;
                    CurrentDrainPercent = 100;
                    _drainRemainder = 0;
                }
                // 발동한 틱에는 소비하지 않아 기본 유지 시간을 온전히 제공합니다.
                return;
            }

            if (rapidCombos > 0)
            {
                CurrentDrainPercent = (int)Math.Max(_settings.MinimumDrainPercent,
                    CurrentDrainPercent - (long)_settings.DrainReductionPercentPerCombo * rapidCombos);
            }

            // 초당 소비량과 감속 비율의 나머지를 이월해 작은 소비량도 누락하지 않습니다.
            long drainNumerator = (long)_settings.DrainPerSecond * UnitsPerPoint * CurrentDrainPercent + _drainRemainder;
            const int drainDenominator = TicksPerSecond * 100;
            long drain = drainNumerator / drainDenominator;
            _drainRemainder = drainNumerator % drainDenominator;
            // 같은 틱의 소비와 유저 연속 매칭 회복을 함께 반영한 뒤 소진을 판정합니다.
            long capacityUnits = (long)_settings.ActiveCapacity * UnitsPerPoint;
            _spentSinceMatch += drain;
            long refill = capacityUnits * _settings.RefillPercentPerRapidCombo / 100 * rapidCombos;
            if (_settings.RefillLimitPercentOfDrain > 0)
            {
                // 같은 틱에 여러 번 성공해도 직전 매칭 이후 소모량을 한 번만 나눠 회복한다.
                refill = Math.Min(refill, _spentSinceMatch * _settings.RefillLimitPercentOfDrain / 100);
            }
            if (successfulPlayerMatches > 0)
            {
                _spentSinceMatch = 0;
            }
            long remainingUnits = GaugeUnits - drain + refill;
            GaugeUnits = (int)Math.Max(0, Math.Min(capacityUnits, remainingUnits));
            if (GaugeUnits == 0)
            {
                IsActive = false;
                ResetCombo();
            }
        }

        /// <summary> 게임 종료 시 활성 상태와 게이지를 정리하고 더 이상 진행하지 않습니다. </summary>
        public void Stop()
        {
            IsStopped = true;
            IsActive = false;
            GaugeUnits = 0;
            ResetCombo();
        }

        /// <summary> 소비 속도와 빠른 콤보 판정 기준을 초기화합니다. </summary>
        private void ResetCombo()
        {
            CurrentDrainPercent = 100;
            ComboCount = 0;
            _drainRemainder = 0;
            _spentSinceMatch = 0;
            _ticksSincePlayerMatch = (long)_settings.ComboWindowTicks + 1;
        }
    }
}
