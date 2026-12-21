using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>옵션과 일시정지에서 공통으로 쓰는 두 스킨 선택 줄과 조합 미리보기다.</summary>
internal sealed class PuzzleSkinPicker : MonoBehaviour
{
    [SerializeField] private PuzzleSkins _skins;
    [SerializeField] private TMP_Text _blockTitle;
    [SerializeField] private TMP_Text _tileTitle;
    [SerializeField] private TMP_Text _blockName;
    [SerializeField] private TMP_Text _tileName;
    [SerializeField] private Image[] _blocks;
    [SerializeField] private Image[] _tiles;
    [SerializeField] private Image[] _buttons;
    [SerializeField] private Image _surface;
    internal Material BlockMaterial => _skins.Selected(true).Finish;
    private bool _prepared;
    private string _tileAddress = "squareCell";

    /// <summary>현재 경기의 <paramref name="hex"/>에 따라 예시 타일도 같은 모양을 쓴다.</summary>
    internal void SetShape(bool hex) => _tileAddress = hex ? "hexagonCell" : "squareCell";

    /// <summary>아이콘과 바탕을 처음에만 준비하고 화면을 열 때 저장된 값을 읽는다.</summary>
    private void OnEnable()
    {
        if (!_prepared)
        {
            _prepared = true;
            LagoonUI.Surface(_surface, _surface.color);
            foreach (Image image in _buttons)
            {
                LagoonUI.Surface(image, image.color);
            }
            for (int i = 0; i < _blocks.Length; i++)
            {
                LoadExample(_tiles[i], _tileAddress);
                LoadExample(_blocks[i], "Block_100-" + (i + 1));
            }
        }
        _blockTitle.text = LocalizationManager.Text("skin.block");
        _tileTitle.text = LocalizationManager.Text("skin.board");
        Refresh(true, 0);
        Refresh(false, 0);
    }

    /// <summary>대상 <paramref name="image"/>가 남아 있을 때만 <paramref name="address"/>의 원화를 표시한다.</summary>
    private static void LoadExample(Image image, string address)
    {
        image.enabled = false;
        AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<Sprite>
        {
            address = address,
            successCallback = Apply
        });

        /// <summary>미리보기의 <paramref name="sprite"/>를 설정한다.</summary>
        void Apply(Sprite sprite)
        {
            if (image != null && sprite != null)
            {
                image.sprite = sprite;
                image.enabled = true;
            }
        }
    }

    /// <summary>버튼의 <paramref name="choice"/>에 해당하는 한 줄만 변경한다.</summary>
    [Preserve]
    public void CycleSkin(string choice)
    {
        switch (choice)
        {
            case "block-": Refresh(true, -1); break;
            case "block+": Refresh(true, 1); break;
            case "tile-": Refresh(false, -1); break;
            case "tile+": Refresh(false, 1); break;
        }
    }

    /// <summary><paramref name="block"/> 종류의 선택을 <paramref name="step"/>만큼 이동하고 원화에 적용한다.</summary>
    private void Refresh(bool block, int step)
    {
        PuzzleSkins.Style style = _skins.Select(block, step);
        TMP_Text label = block ? _blockName : _tileName;
        label.text = LocalizationManager.Text(style.Key);
        foreach (Image image in block ? _blocks : _tiles)
        {
            image.material = style.Finish;
        }
    }
}
