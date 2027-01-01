using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>실제 퍼즐과 입력을 공유하지 않고 HUD 예시 블록 위에 손과 이동 경로를 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class TutorialDemoView : MaskableGraphic
{
    [SerializeField] private RectTransform _root;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _progress;
    [SerializeField] private TMP_Text _instruction;
    [SerializeField] private Image[] _blocks;

    private const float CycleSeconds = 3f;
    private const float Step = 100f;
    private static readonly Color32 Highlight = new Color32(255, 235, 143, 255);
    private static readonly Color32 Ink = new Color32(9, 56, 66, 255);
    private static readonly Color32 Glove = new Color32(255, 254, 239, 255);
    private static readonly string[] Addresses = { "Block_100-1", "Block_100-2", "Block_100-3", "Block_100-4", "Block_100-5" };

    // 위쪽 줄부터 왼쪽 순서다. 링크의 아래쪽 세 칸은 반 칸씩 오른쪽으로 옮긴다.
    private static readonly int[] Tap = { 2, 4, 3, 2, 5, 1, 1, 4 };
    private static readonly int[] Swap = { 1, 2, 1, 4, 5, 1, 4, 3 };
    private static readonly int[] Link = { 4, 2, 2, 1, 3, 2, 5 };
    private PuzzleType _mode;
    private float _seconds;
    private float _phase;
    private float _pop;

    /// <summary>보드가 시작되기 전에 예시 원화를 <paramref name="art"/>에 등록한다.</summary>
    internal static void Preload(AssetManager.PreloadBatch art)
    {
        art.Add<Sprite>(Addresses);
    }

    /// <summary>이번 <paramref name="mode"/>의 예시와 손동작을 준비하고 배경에 맞는 <paramref name="accent"/>로 핵심 문구를 강조한다.</summary>
    internal void Show(PuzzleType mode, string accent = "#FFDB70")
    {
        _mode = mode;
        int[] example;
        int step;
        switch (mode)
        {
            case PuzzleType.TapMatch:
                example = Tap;
                step = 1;
                _title.text = LocalizationManager.Text("mode.tap_match");
                _instruction.text = LocalizationManager.Text("tutorial.demo_tap", accent);
                break;
            case PuzzleType.ThreeMatch:
                example = Swap;
                step = 2;
                _title.text = LocalizationManager.Text("mode.three_match");
                _instruction.text = LocalizationManager.Text("tutorial.demo_swap", accent);
                break;
            case PuzzleType.Link:
                example = Link;
                step = 3;
                _title.text = LocalizationManager.Text("mode.link");
                _instruction.text = LocalizationManager.Text("tutorial.demo_link", accent);
                break;
            default:
                return;
        }
        _progress.text = LocalizationManager.Text("league.tutorial", step);
        // 모션을 꺼도 모드가 바뀌면 손과 강조 테두리를 첫 프레임부터 다시 그린다.
        _seconds = 0f;
        _phase = -1f;
        for (int i = 0; i < _blocks.Length; i++)
        {
            Image block = _blocks[i];
            block.enabled = i < example.Length;
            if (block.enabled)
            {
                block.sprite = AssetManager.Instance.LoadAsset<Sprite>(Addresses[example[i] - 1]);
                block.color = IsTarget(i) ? Color.white : new Color(1f, 1f, 1f, .54f);
                block.rectTransform.localScale = Vector3.one;
                block.rectTransform.anchoredPosition = Position(i);
            }
        }
        _root.gameObject.SetActive(true);
        Tick(0f);
    }

    /// <summary>기록 측정이 끝나면 결과창 뒤에 시범이 남지 않도록 숨긴다.</summary>
    internal void Hide()
    {
        _root.gameObject.SetActive(false);
    }

    /// <summary>정보 줄의 왼쪽 아래를 기준으로 캔버스의 <paramref name="area"/>에 맞추고 부모의 <paramref name="rowScale"/>을 보정한다.</summary>
    internal void Fit(Rect area, float rowScale)
    {
        Vector2 size = _root.sizeDelta;
        float fit = Mathf.Min(1f, Mathf.Min(area.width / size.x, area.height / size.y));
        _root.localScale = Vector3.one * (fit / rowScale);
        _root.anchoredPosition = area.center / rowScale;
    }

    /// <summary>예시의 <paramref name="index"/>가 이번 조작으로 사라지는 블록인지 확인한다.</summary>
    private bool IsTarget(int index)
    {
        return _mode switch
        {
            PuzzleType.TapMatch => index == 5 || index == 6,
            PuzzleType.ThreeMatch => index == 0 || index == 5 || index == 2,
            _ => index == 1 || index == 5 || index == 2
        };
    }

    /// <summary>시작 배치의 <paramref name="index"/>를 그림 중심 기준의 좌표로 바꾼다.</summary>
    private Vector2 Position(int index)
    {
        float x = (index % 4 - 1.5f) * Step;
        if (_mode == PuzzleType.Link)
        {
            return index < 4 ? new Vector2(x, 43f) : new Vector2(x + Step * .5f, -43f);
        }
        return new Vector2(x, index < 4 ? 50f : -50f);
    }

    /// <summary>플레이가 진행된 <paramref name="delta"/>초만큼만 시범을 반복한다. 효과를 끄면 조작 직전 그림을 유지한다.</summary>
    internal void Tick(float delta)
    {
        _seconds = (_seconds + delta) % CycleSeconds;
        float phase = ServerProgress.Motion ? _seconds / CycleSeconds : .24f;
        if (phase == _phase && _pop > 0f)
        {
            return;
        }
        _phase = phase;
        float swap = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.23f, .48f, phase));
        float reset = Mathf.InverseLerp(.86f, .96f, phase);
        if (_mode == PuzzleType.ThreeMatch)
        {
            Vector2 offset = Vector2.up * (Step * swap * (1f - reset));
            _blocks[5].rectTransform.anchoredPosition = Position(5) + offset;
            _blocks[1].rectTransform.anchoredPosition = Position(1) - offset;
        }
        _pop = 1f + .1f * Mathf.InverseLerp(.53f, .59f, phase);
        _pop *= 1f - Mathf.InverseLerp(.59f, .7f, phase);
        _pop += reset;
        for (int i = 0; i < _blocks.Length; i++)
        {
            if (IsTarget(i))
            {
                _blocks[i].rectTransform.localScale = Vector3.one * _pop;
            }
        }
        SetVerticesDirty();
    }

    /// <summary>예시 위에 선택 테두리와 해당 모드의 조작 방향을 <paramref name="mesh"/>로 표시한다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_mode == PuzzleType.None)
        {
            return;
        }
        for (int i = 0; i < _blocks.Length; i++)
        {
            if (IsTarget(i) && _pop > 0f)
            {
                Ring(mesh, _blocks[i].rectTransform.anchoredPosition, _pop);
            }
        }
        if (_phase > .58f)
        {
            return;
        }
        Vector2 tip = Position(6);
        if (_mode == PuzzleType.ThreeMatch)
        {
            if (_phase < .32f)
            {
                Vector2 end = Position(1);
                Stroke(mesh, Position(5), end, 8f, Glove);
                Stroke(mesh, end, end + new Vector2(-19f, -21f), 8f, Glove);
                Stroke(mesh, end, end + new Vector2(19f, -21f), 8f, Glove);
            }
            tip = _blocks[5].rectTransform.anchoredPosition;
        }
        else if (_mode == PuzzleType.Link)
        {
            float path = ServerProgress.Motion ? Mathf.InverseLerp(.14f, .5f, _phase) * 2f : 2f;
            Vector2 start = Position(1);
            Vector2 middle = Position(5);
            tip = Vector2.Lerp(start, middle, path);
            Stroke(mesh, start, tip, 11f, Glove);
            if (path > 1f)
            {
                tip = Vector2.Lerp(middle, Position(2), path - 1f);
                Stroke(mesh, middle, tip, 11f, Glove);
            }
        }
        float press = _mode == PuzzleType.TapMatch ? Mathf.Clamp01(1f - Mathf.Abs(_phase - .39f) * 9f) : 0f;
        tip += new Vector2(5f, -4f);
        float size = .95f - press * .2f;
        Hand(mesh, tip, size, 8f, Ink);
        Hand(mesh, tip, size, 0f, Glove);
    }

    /// <summary>예시 블록의 <paramref name="center"/>에 <paramref name="scale"/>에 맞춘 둥근 테두리를 <paramref name="mesh"/>에 그린다.</summary>
    private static void Ring(VertexHelper mesh, Vector2 center, float scale)
    {
        Vector2 previous = center + Vector2.right * (46f * scale);
        for (int i = 1; i <= 32; i++)
        {
            float angle = i * (Mathf.PI / 16f);
            Vector2 next = center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (46f * scale);
            Stroke(mesh, previous, next, 6f * scale, Highlight);
            previous = next;
        }
    }

    /// <summary>손가락 끝 <paramref name="tip"/>을 기준으로 <paramref name="size"/> 비율의 손을 <paramref name="mesh"/>에 그린다.
    /// 바깥쪽은 <paramref name="border"/>만큼 두껍게 칠하고 안쪽에 <paramref name="tint"/>를 덧씌운다.</summary>
    private static void Hand(VertexHelper mesh, Vector2 tip, float size, float border, Color32 tint)
    {
        Vector2 right = new Vector2(.9f, .44f) * size;
        Vector2 down = new Vector2(.44f, -.9f) * size;
        Vector2 palm = tip + right * 19f + down * 53f;
        Stroke(mesh, palm, palm + down * 13f, (54f + border) * size, tint, true);
        Stroke(mesh, tip + down * 54f, tip + down * 8f, (16f + border) * size, tint, true);
        Stroke(mesh, palm - right * 16f, palm - right * 38f - down * 19f, (16f + border) * size, tint, true);
        for (int i = 1; i <= 3; i++)
        {
            Vector2 finger = tip + right * (14f * i);
            Stroke(mesh, finger + down * 54f, finger + down * (20f + 5f * i), (15f + border) * size, tint, true);
        }
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="a"/>부터 <paramref name="b"/>까지 <paramref name="width"/> 두께의
    /// <paramref name="tint"/> 선을 넣고 <paramref name="round"/>일 때 양 끝을 둥글게 만든다.</summary>
    private static void Stroke(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 tint, bool round = false)
    {
        Vector2 axis = (b - a).normalized * (width * .5f);
        Vector2 normal = new Vector2(-axis.y, axis.x);
        int first = mesh.currentVertCount;
        mesh.AddVert(a - normal, tint, Vector2.zero);
        mesh.AddVert(a + normal, tint, Vector2.zero);
        mesh.AddVert(b + normal, tint, Vector2.zero);
        mesh.AddVert(b - normal, tint, Vector2.zero);
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first, first + 2, first + 3);
        if (!round)
        {
            return;
        }
        for (int i = 0; i < 2; i++)
        {
            Vector2 point = i == 0 ? a : b;
            int center = mesh.currentVertCount;
            mesh.AddVert(point, tint, Vector2.zero);
            for (int j = 0; j <= 12; j++)
            {
                float angle = j * (Mathf.PI / 6f);
                mesh.AddVert(point + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * (width * .5f), tint, Vector2.zero);
                if (j > 0)
                {
                    mesh.AddTriangle(center, center + j + 1, center + j);
                }
            }
        }
    }
}
