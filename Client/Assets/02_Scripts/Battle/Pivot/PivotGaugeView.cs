using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Battle.Pivot
{
    /// <summary>보드 위의 별 장식과 막대 색, 길이로 피벗 충전과 활성 상태를 표시한다.</summary>
    public sealed class PivotGaugeView
    {
        private readonly RectTransform _host;
        private readonly Image _frame;
        private readonly Sprite _slicedFrame;
        private readonly Image _fillImage;
        private readonly PivotMode _mode;
        private Tween _pulse;
        private bool _lastActive;

        /// <summary>배틀 프리팹 <paramref name="view"/>의 게이지에 <paramref name="mode"/> 상태를 연결한다.</summary>
        internal PivotGaugeView(BattleHudView view, PivotMode mode)
        {
            _mode = mode;
            _host = view.Pivot;
            Image frame = view.PivotFrame;
            _frame = frame;

            // 원화의 별과 양 끝 곡선은 고정하고 시간·점수 사이에 맞춰 가운데만 늘린다.
            Sprite source = frame.sprite;
            Rect rect = source.rect;
            float density = rect.height / _host.rect.height;
            Vector4 border = new Vector4(154f, 0f, 68f, 0f);
            _slicedFrame = Sprite.Create(source.texture, rect, new Vector2(0.5f, 0.5f),
                density, 0, SpriteMeshType.FullRect, border);
            frame.sprite = _slicedFrame;
            frame.type = Image.Type.Sliced;

            // 별과 금색 테두리 사이의 짙은 홈 안쪽만 채운다.
            _fillImage = view.PivotFill;
            RectTransform fill = _fillImage.rectTransform;
            fill.offsetMin = new Vector2(95f / density, 0f);
            fill.offsetMax = new Vector2(-24f / density, 0f);
            Refresh(0f);
        }

        /// <summary>충전 중에는 민트색으로, 활성 중에는 보드의 <paramref name="pulse"/>에 맞춘 금색으로 잔량을 표시한다.</summary>
        public void Refresh(float pulse)
        {
            if (_frame == null)
            {
                return;
            }
            bool visible = _mode.IsEnabled && !_mode.IsStopped;
            if (_frame.gameObject.activeSelf != visible)
            {
                _frame.gameObject.SetActive(visible);
            }
            if (!visible)
            {
                _fillImage.fillAmount = 0f;
                _lastActive = false;
                return;
            }

            // 캔버스가 교체되거나 배율이 바뀌어도 별의 지름과 채움 시작점이 맞아야 한다.
            float reference = _frame.canvas.referencePixelsPerUnit;
            if (_frame.pixelsPerUnitMultiplier != reference)
            {
                _frame.pixelsPerUnitMultiplier = reference;
            }
            bool active = _mode.IsActive;
            _fillImage.fillAmount = _mode.GaugeRatio;
            _fillImage.color = active ? BattleHudLayout.PivotGold(pulse) : new Color32(81, 238, 220, 255);
            if (active && !_lastActive)
            {
                PlayActivationPulse();
            }
            _lastActive = active;
        }

        /// <summary>발동 시 별 장식과 금색 테두리가 같은 비율로 커졌다 돌아오도록 부모를 확대한다.</summary>
        private void PlayActivationPulse()
        {
            if (_pulse != null)
            {
                _pulse.Kill();
            }
            _host.localScale = Vector3.one;
            _pulse = _host.DOScale(1.08f, 0.16f).SetEase(Ease.OutQuad).SetLoops(2, LoopType.Yoyo);
        }

        /// <summary>발동 연출을 중단하고 런타임에 만든 스프라이트를 해제한다.</summary>
        public void Dispose()
        {
            if (_pulse != null)
            {
                _pulse.Kill();
            }
            if (_frame != null)
            {
                _frame.gameObject.SetActive(false);
            }
            Object.Destroy(_slicedFrame);
        }
    }
}
