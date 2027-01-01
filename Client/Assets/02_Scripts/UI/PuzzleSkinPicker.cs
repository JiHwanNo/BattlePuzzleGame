using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>일시정지에서 보유한 스킨만 골라 현재 대전에 적용하는 조합 미리보기다.</summary>
internal sealed class PuzzleSkinPicker : MonoBehaviour
{
    [SerializeField] private PuzzleSkins _skins;
    [SerializeField] private TMP_Text _blockTitle;
    [SerializeField] private TMP_Text _tileTitle;
    [SerializeField] private LocalizedCaption[] _arrows;
    [SerializeField] private TMP_Text _blockName;
    [SerializeField] private TMP_Text _tileName;
    [SerializeField] private Image[] _blocks;
    [SerializeField] private Image[] _tiles;
    [SerializeField] private Image[] _buttons;
    [SerializeField] private Image _surface;
    internal Material BlockMaterial => _skins.Selected(true).Finish;
    private bool _prepared;
    private bool[] _loading;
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
            _loading = new bool[_blocks.Length + 1];
        }
        // 타일은 한 번만 읽어 공유하고, 실패한 요청은 다시 열었을 때만 재시도한다.
        if (_tiles[0].sprite == null && !_loading[_blocks.Length])
        {
            LoadExample(_blocks.Length, _tileAddress);
        }
        for (int i = 0; i < _blocks.Length; i++)
        {
            if (_blocks[i].sprite == null && !_loading[i])
            {
                LoadExample(i, "Block_100-" + (i + 1));
            }
        }
        foreach (LocalizedCaption caption in _arrows)
        {
            caption.Label.text = LocalizationManager.Text(caption.Key);
        }
        _blockTitle.text = LocalizationManager.Text("skin.block");
        _tileTitle.text = LocalizationManager.Text("skin.board");
        Refresh(true, 0);
        Refresh(false, 0);
    }

    /// <summary><paramref name="index"/>의 블록 또는 마지막 슬롯의 공통 타일에 <paramref name="address"/> 원화를 요청한다.</summary>
    private void LoadExample(int index, string address)
    {
        bool tile = index == _blocks.Length;
        _loading[index] = true;
        if (tile)
        {
            foreach (Image image in _tiles)
            {
                image.enabled = false;
            }
        }
        else
        {
            _blocks[index].enabled = false;
        }
        AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<Sprite>
        {
            address = address,
            successCallback = Apply,
            failedCallback = () => Apply(null)
        });

        /// <summary>미리보기의 <paramref name="sprite"/>를 설정한다.</summary>
        void Apply(Sprite sprite)
        {
            _loading[index] = false;
            if (this == null || sprite == null)
            {
                return;
            }
            if (tile)
            {
                foreach (Image image in _tiles)
                {
                    image.sprite = sprite;
                    image.enabled = true;
                }
            }
            else
            {
                _blocks[index].sprite = sprite;
                _blocks[index].enabled = true;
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
