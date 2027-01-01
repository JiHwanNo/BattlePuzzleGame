using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>실제 파괴 그룹과 경기 상태를 받아 젤리 팝의 물방울, 점수, 콤보와 모드 진입을 표시한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed partial class JellyPopView : MaskableGraphic
{
    [SerializeField] private TMP_Text _combo;
    [SerializeField] private TMP_Text _banner;
    [SerializeField] private TMP_Text[] _points;
    [SerializeField] private TMP_Text _seconds;
    [SerializeField] private AudioSource _speaker;
    [SerializeField] private Color[] _colors;
    private const float Life = .52f;

    /// <summary>매 프레임 현재 보드 좌표를 사용해 화면 크기 변경에도 같은 칸을 따라간다.</summary>
    private struct PopData
    {
        internal Vector2 Cell;
        internal Color Color;
        internal float Start;
    }

    private const int Capacity = 64;
    private readonly PopData[] _pops = new PopData[Capacity];
    private readonly AudioClip[] _tones = new AudioClip[8];
    private PopData[] _labels;
    private Vector2 _group;
    private int _count;
    private int _write;
    private int _slot;
    private int _gain;
    private ObjectiveManager.BlockScore _reward;
    private bool _expanded;
    private bool _wasBusy;
    private int _matches;
    private int _second = -1;
    private float _now;
    private float _comboAt = -2;
    private float _bannerAt = -2;
    private float _waveAt = -2;
    private float _feverLeft;
    private bool _pivot;
    private RectTransform _score;
    private Vector2 _target;
    private bool _drawn;
    private Vector2 _wave;
    private Vector2 _origin;
    private Vector2 _size;
    private float _cell;
    private Rect _bounds;
    private PuzzleBoardView _view;
    private Camera _camera;

    /// <summary>연출을 <paramref name="view"/>와 <paramref name="camera"/>에 연결하고 <paramref name="board"/>의 실제 크기를 쓴다.
    /// 대결 점수판 <paramref name="score"/>가 있을 때만 마지막 5초 신호를 표시한다.</summary>
    internal void Bind(PuzzleBoardView view, Camera camera, IPuzzleBoard board, RectTransform score)
    {
        _view = view;
        _camera = camera;
        _score = score;
        bool hex = view.Shape == BoardShape.Hexagon;
        _hexOutline = hex ? new HexOutline(view) : null;
        _size = new Vector2(board.Width + (hex ? 1f / 3f : 0f), board.Height + (hex ? .5f : 0f));
        _labels = new PopData[_points.Length];
        for (int i = 0; i < _labels.Length; i++)
        {
            _labels[i].Start = -1;
        }
        PrepareTones();
    }

    /// <summary>파괴 액션 <paramref name="action"/>의 득점과 좌표를 함께 받아 연쇄의 각 단계를 구분한다.</summary>
    internal void Pop(in BoardViewAction action)
    {
        _gain += action.score.Gain;
        _reward = action.score;
        _expanded |= action.expanded;
        int index = action.blockData.GetBlockId() switch
        {
            "100-1" => 0,
            "100-2" => 1,
            "100-3" => 2,
            "100-4" => 3,
            _ => 4
        };
        Vector2 cell = _view.GetLocalPos(action.position) / _view.cellSize;
        _pops[_write] = new PopData { Cell = cell, Color = _colors[index], Start = _now };
        _write = (_write + 1) % _pops.Length;
        _group += cell;
        _count++;
    }

    /// <summary>같은 틱과 순서에 묶인 파괴 점수만 합쳐 한 번 표시한다.</summary>
    internal void EndGroup()
    {
        if (_count == 0)
        {
            return;
        }
        Vector2 center = _group / _count;
        _count = 0;
        _group = Vector2.zero;
        int gain = _gain;
        _gain = 0;
        bool expanded = _expanded;
        _expanded = false;
        if (gain <= 0)
        {
            return;
        }
        _points[_slot].SetText(LocalizationManager.Text("common.gain"), gain);
        _points[_slot].color = _reward.Fever ? new Color32(255, 241, 99, 255) : Color.white;
        _labels[_slot].Start = _now;
        _labels[_slot].Cell = center;
        _labels[_slot].Color = _pops[(_write + _pops.Length - 1) % _pops.Length].Color;
        _slot = (_slot + 1) % _points.Length;
        if (_matches != _reward.PlayerMatches)
        {
            _matches = _reward.PlayerMatches;
            if (_reward.Combo >= 2)
            {
                _comboAt = _now;
                _combo.SetText(LocalizationManager.Text(_reward.Fever ? "battle.fever_multiplier" : "battle.combo"), _reward.Combo);
            }
        }
        if (expanded)
        {
            _wave = center;
            _waveAt = _now;
        }
        PlayTone(Mathf.Min((int)_reward.Combo, _tones.Length - 1));
    }

    /// <summary>음소거 상태에서는 재생 채널을 점유하지 않는다.</summary>
    private void PlayTone(int index)
    {
        float volume = SoundManager.Volume(1);
        if (volume > 0f)
        {
            _speaker.PlayOneShot(_tones[index], volume);
        }
    }

    /// <summary>상태는 <paramref name="objective"/>와 <paramref name="pivot"/>을 읽고 화면 시간만 <paramref name="delta"/>만큼 진행한다.</summary>
    internal void Tick(ObjectiveManager objective, bool pivot, float delta)
    {
        _now += delta;
        bool fever = objective.IsFeverTime;
        bool enterPivot = pivot && !_pivot;
        bool enterFever = fever && _feverLeft <= 0;
        if (enterPivot || enterFever)
        {
            _banner.text = LocalizationManager.Text(enterPivot ? "battle.pivot_banner" : "battle.fever_banner");
            if (pivot && fever && (enterPivot && enterFever || _now - _bannerAt < .9f))
            {
                _banner.text = LocalizationManager.Text("battle.pivot_fever_banner");
            }
            _bannerAt = _now;
            _banner.color = enterPivot ? Gold : Mint;
            PlayTone(7);
        }
        _pivot = pivot;
        _feverLeft = fever ? (float)objective.FeverTimerFrames / ObjectiveManager.FEVER_TIME_LIMIT : 0f;
        int seconds = objective.RemainingSeconds;
        bool ending = _score != null && seconds > 0 && seconds <= 5;
        float bannerAge = (_now - _bannerAt) / .9f;
        int recent = (_write + _pops.Length - 1) % _pops.Length;
        bool flying = _pops[recent].Color.a > 0 && _now - _pops[recent].Start < .68f;
        bool draw = pivot || fever || ending || bannerAge < 1f || flying;
        bool busy = draw || _now - _comboAt < .95f;
        // 마지막 한 프레임은 남은 메시와 문자를 지운다. 대기 중에는 좌표 변환도 필요 없다.
        if (!busy && !_wasBusy)
        {
            return;
        }
        _wasBusy = busy;
        Vector3 root = _view.transform.position;
        Vector2 screen = _camera.WorldToScreenPoint(root);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, screen, null, out _origin);
        _cell = _view.cellSize * _view.transform.lossyScale.x * _camera.pixelHeight /
            (2f * _camera.orthographicSize * canvas.rootCanvas.scaleFactor);
        Vector2 center = _origin;
        if (_view.Shape == BoardShape.Hexagon)
        {
            center.y -= _cell * .25f;
        }
        _bounds = new Rect(center - _size * (.5f * _cell), _size * _cell);
        if (flying && _score != null)
        {
            Vector2 target = RectTransformUtility.WorldToScreenPoint(null, _score.TransformPoint(_score.rect.center));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, target, null, out _target);
        }
        if (ending && _second != seconds)
        {
            _second = seconds;
            _seconds.SetText(LocalizationManager.Text("common.number"), seconds);
        }
        float pulse = seconds - objective.RemainingTime;
        float countdownX = bannerAge < 1f ? _bounds.xMin + _cell * .55f : center.x;
        Place(_seconds, new Vector2(countdownX, _bounds.yMax - .64f * _cell), ending ? pulse : 2f, .92f);
        Place(_banner, BannerPosition(), bannerAge, 1f);
        float comboY = Mathf.Min(rectTransform.rect.yMax - 38f, _bounds.yMax + 1.55f * _cell);
        Place(_combo, new Vector2(center.x, comboY), (_now - _comboAt) / .95f, .83f);
        for (int i = 0; i < _labels.Length; i++)
        {
            float age = (_now - _labels[i].Start) / .68f;
            Vector2 pos = _origin + _cell * _labels[i].Cell;
            pos.y += _cell * (.22f + Mathf.Clamp01(age) * .87f);
            pos.y = Mathf.Min(pos.y, _bounds.yMax - .3f * _cell);
            pos.x = Mathf.Clamp(pos.x, _bounds.xMin + _cell, _bounds.xMax - _cell);
            Place(_points[i], pos, age, .76f);
        }
        if (draw || _drawn)
        {
            SetVerticesDirty();
        }
        _drawn = draw;
        _ending = ending;
    }

    /// <summary>보드 상단에서 피버와 피벗이 시작되는 중심점이다.</summary>
    private Vector2 BannerPosition() => new Vector2(_bounds.center.x, _bounds.yMax - _cell * 1.28f);

    /// <summary>표시할 <paramref name="text"/>를 <paramref name="point"/>에 놓고 정규화한 <paramref name="age"/>와
    /// 기준 배율 <paramref name="scale"/>에 따라 반동과 사라짐을 적용한다.</summary>
    private void Place(TMP_Text text, Vector2 point, float age, float scale)
    {
        bool visible = age >= 0f && age < 1f;
        if (text.gameObject.activeSelf != visible)
        {
            text.gameObject.SetActive(visible);
        }
        if (!visible)
        {
            return;
        }
        float bump = Mathf.Sin(Mathf.Clamp01(age * 4f) * Mathf.PI);
        text.rectTransform.anchoredPosition = point;
        text.rectTransform.localScale = Vector3.one * (Mathf.Min(_cell / 85f, 1.3f) * scale * (1f + .2f * bump));
        text.canvasRenderer.SetAlpha(Mathf.Clamp01((1f - age) * 4f));
    }

    /// <summary>매칭할 때마다 높아지는 짧은 물방울 소리를 미리 만들어 파괴 그룹마다 재사용한다.</summary>
    private void PrepareTones()
    {
        const int rate = 22050;
        float[] samples = new float[rate / 5];
        for (int i = 0; i < _tones.Length; i++)
        {
            float frequency = 284f * Mathf.Pow(2f, i / 7f);
            for (int j = 0; j < samples.Length; j++)
            {
                float t = (float)j / rate;
                float phase = Mathf.PI * 2f * frequency * (t + 2f * t * t);
                samples[j] = Mathf.Sin(phase) * Mathf.Exp(-30f * t) * Mathf.Min(1f, 200f * t);
            }
            _tones[i] = AudioClip.Create("JellyPop", samples.Length, 1, rate, false);
            _tones[i].SetData(samples, 0);
        }
    }

    /// <summary>일시정지 상태 <paramref name="paused"/>를 효과음에도 반영한다.</summary>
    internal void PauseSound(bool paused)
    {
        if (paused)
        {
            _speaker.Pause();
        }
        else
        {
            _speaker.UnPause();
        }
    }

    /// <summary>씬에서 생성한 소리만 정리한다.</summary>
    protected override void OnDestroy()
    {
        foreach (AudioClip tone in _tones)
        {
            if (tone != null)
            {
                Destroy(tone);
            }
        }
        base.OnDestroy();
    }
}
