using System;

namespace Puzzle.Core
{
    /// <summary>
    /// 게임 내에서 공유되는 결정론적 난수 생성 클래스입니다.
    /// 현재 난수열은 정수 연산만으로 정의해 기기, 런타임, 서버 언어와 무관하게 같은 값을 냅니다.
    /// 난수열 버전이 없는 구형 기록만 당시의 System.Random 난수열로 재생합니다.
    /// </summary>
    public class PuzzleRandom
    {
        /// <summary>현재 난수열의 버전이다. 기록에 저장하며 0은 System.Random을 쓰던 구형 기록이다.</summary>
        public const int CurrentVersion = 1;
        private const ulong Increment = 0x9E3779B97F4A7C15UL;

        /// <summary> 구형 기록 재생에만 쓰는 런타임 난수 객체 </summary>
        private Random _legacy;

        /// <summary> 현재 난수열의 내부 상태 </summary>
        private ulong _state;

        /// <summary> 설정된 시드값 </summary>
        private int _seed;

        /// <summary>현재 난수열을 재현할 때 사용할 시드다.</summary>
        public int Seed => _seed;

        /// <summary><paramref name="seed"/>로 난수열을 시작한다. <paramref name="useLegacySequence"/>이면 구형 기록의 System.Random 난수열을 복원한다.</summary>
        public PuzzleRandom(int seed, bool useLegacySequence = false)
        {
            _seed = seed;
            if (useLegacySequence)
            {
                _legacy = new Random(seed);
            }
            else
            {
                _state = unchecked((ulong)seed);
            }
        }

        /// <summary><paramref name="minValue"/> 이상 <paramref name="maxValue"/> 미만의 정수 난수를 반환한다. 두 값이 같으면 그 값을 반환한다.</summary>
        public int Next(int minValue, int maxValue)
        {
            if (_legacy != null)
            {
                return _legacy.Next(minValue, maxValue);
            }
            if (minValue > maxValue)
            {
                throw new ArgumentOutOfRangeException(nameof(minValue), "최솟값은 최댓값보다 클 수 없습니다.");
            }
            // 상위 32비트에 범위를 곱해 위쪽 절반을 취한다. 실수 연산 없이 0 이상 범위 미만의 값이 나온다.
            ulong range = (ulong)((long)maxValue - minValue);
            ulong high = NextBits() >> 32;
            return (int)(minValue + (long)((high * range) >> 32));
        }

        /// <summary>
        /// 0.0 이상 1.0 미만의 부동 소수점 난수를 반환합니다.
        /// </summary>
        /// <returns>랜덤 소수</returns>
        public double NextDouble()
        {
            if (_legacy != null)
            {
                return _legacy.NextDouble();
            }
            // 상위 53비트는 double이 정확히 표현하므로 어느 기기에서도 같은 값이다.
            return (NextBits() >> 11) * (1.0 / 9007199254740992.0);
        }

        /// <summary><paramref name="seed"/>로 같은 종류의 난수열을 처음부터 다시 시작한다.</summary>
        public void SetSeed(int seed)
        {
            _seed = seed;
            if (_legacy != null)
            {
                _legacy = new Random(seed);
            }
            else
            {
                _state = unchecked((ulong)seed);
            }
        }

        /// <summary>SplitMix64로 상태를 한 걸음 전진시키고 64비트 값을 만든다. 모든 연산은 넘침을 버리는 부호 없는 정수 연산이다.</summary>
        private ulong NextBits()
        {
            unchecked
            {
                _state += Increment;
                ulong mixed = _state;
                mixed = (mixed ^ (mixed >> 30)) * 0xBF58476D1CE4E5B9UL;
                mixed = (mixed ^ (mixed >> 27)) * 0x94D049BB133111EBUL;
                return mixed ^ (mixed >> 31);
            }
        }
    }
}
