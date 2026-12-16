using DG.Tweening;
using UnityEngine;
using UnityEngine.UI;

namespace Battle.Pivot
{
    /// <summary>보드 위의 별 장식과 막대 색, 길이로 피벗 충전과 활성 상태를 표시한다.</summary>
    public sealed class PivotGaugeView
    {
        private readonly RectTransform _host;
        private readonly RectTransform _root;
        private readonly Sprite _slicedFrame;
        private readonly Image _fillImage;
        private readonly PivotMode _mode;
        private Tween _pulse;
        private bool _lastActive;

        /// <summary>보드 위 <paramref name="host"/>에 <paramref name="mode"/>의 상태를 나타낼 별 장식 게이지를 만든다.</summary>
        public PivotGaugeView(RectTransform host, PivotMode mode)
        {
            _mode = mode;
            _host = host;
            Image frame = CreateImage("PivotGauge", host, "PivotGaugeFrame");
            _root = frame.rectTransform;
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;

            // 원화의 별과 양 끝 곡선은 고정하고 시간·점수 사이에 맞춰 가운데만 늘린다.
            Sprite source = frame.sprite;
            Rect rect = source.rect;
            float density = rect.height / host.rect.height;
            Vector4 border = new Vector4(154f, 0f, 68f, 0f);
            _slicedFrame = Sprite.Create(source.texture, rect, new Vector2(0.5f, 0.5f),
                density, 0, SpriteMeshType.FullRect, border);
            frame.sprite = _slicedFrame;
            frame.type = Image.Type.Sliced;
            frame.pixelsPerUnitMultiplier = frame.canvas.referencePixelsPerUnit;

            // 별과 금색 테두리 사이의 짙은 홈 안쪽만 채운다.
            _fillImage = CreateImage("Fill", _root, "PivotGaugeFill");
            RectTransform fill = _fillImage.rectTransform;
            fill.anchorMin = new Vector2(0f, 0.22f);
            fill.anchorMax = new Vector2(1f, 0.79f);
            fill.offsetMin = new Vector2(95f / density, 0f);
            fill.offsetMax = new Vector2(-24f / density, 0f);
            _fillImage.type = Image.Type.Filled;
            _fillImage.fillMethod = Image.FillMethod.Horizontal;
            _fillImage.fillOrigin = (int)Image.OriginHorizontal.Left;
            Refresh(0f);
        }

        /// <summary><paramref name="parent"/> 아래 <paramref name="name"/> 이미지에 <paramref name="address"/> 원화를 연결한다.</summary>
        private static Image CreateImage(string name, RectTransform parent, string address)
        {
            GameObject child = new GameObject(name, typeof(RectTransform), typeof(Image));
            child.layer = parent.gameObject.layer;
            child.transform.SetParent(parent, false);
            Image image = child.GetComponent<Image>();
            image.sprite = AssetManager.Instance.LoadAsset<Sprite>(address);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>충전 중에는 민트색으로, 활성 중에는 보드의 <paramref name="pulse"/>에 맞춘 금색으로 잔량을 표시한다.</summary>
        public void Refresh(float pulse)
        {
            if (_root == null)
            {
                return;
            }
            bool visible = _mode.IsEnabled && !_mode.IsStopped;
            if (_root.gameObject.activeSelf != visible)
            {
                _root.gameObject.SetActive(visible);
            }
            if (!visible)
            {
                return;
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

        /// <summary>발동 연출을 중단하고 게이지를 제거한다.</summary>
        public void Dispose()
        {
            if (_pulse != null)
            {
                _pulse.Kill();
            }
            if (_root != null)
            {
                Object.Destroy(_root.gameObject);
            }
            Object.Destroy(_slicedFrame);
        }
    }
}
