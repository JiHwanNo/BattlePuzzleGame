using System;
using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>경기 정지 중 메뉴와 게임 설명, 스킨 선택, 나가기 확인 사이의 이동을 관리한다.</summary>
internal sealed class PopupPause : MonoBehaviour
{
    private enum Audience
    {
        All,
        Battle,
        Defense,
        Stage
    }

    /// <summary>한 페이지의 노출 조건과 조작 예시, 요약 및 상세 번역 키를 묶는다.</summary>
    [Serializable]
    private struct Topic
    {
        public Audience Audience;
        public PuzzleType Mode;
        public GameObject Illustration;
        public string TitleKey;
        public string BodyKey;
        public string DetailKey;
    }

    /// <summary>같은 원화를 쓰는 예시 블록을 묶어 보드에서 준비한 스프라이트를 공유한다.</summary>
    [Serializable]
    private struct Blocks
    {
        public string Address;
        public Image[] Cells;
    }

    [SerializeField] private RectTransform _trigger;
    [SerializeField] private Image _triggerImage;
    [SerializeField] private GameObject _overlay;
    [SerializeField] private RectTransform _panel;
    [SerializeField] private GameObject _menu;
    [SerializeField] private GameObject _guide;
    [SerializeField] private GameObject _stylePanel;
    [SerializeField] private PuzzleSkinPicker _picker;
    [SerializeField] private TMP_Text _styleLabel;
    [SerializeField] private TMP_Text _styleBack;
    [SerializeField] private GameObject _confirm;
    [SerializeField] private TMP_Text _title;
    [SerializeField] private TMP_Text _leave;
    [SerializeField] private TMP_Text _resume;
    [SerializeField] private TMP_Text _question;
    [SerializeField] private TMP_Text _warning;
    [SerializeField] private TMP_Text _cancel;
    [SerializeField] private TMP_Text _accept;
    [SerializeField] private GameObject _details;
    [SerializeField] private TMP_Text _back;
    [SerializeField] private TMP_Text _detailTitle;
    [SerializeField] private TMP_Text _detailBody;
    [SerializeField] private TMP_Text _pageNumber;
    [SerializeField] private TMP_Text _penaltyExample;
    [SerializeField] private LocalizedCaption[] _captions;
    [SerializeField] private ScrollRect _scroll;
    [SerializeField] private TMP_Text _heading;
    [SerializeField] private TMP_Text _body;
    [SerializeField] private Blocks[] _blocks;
    [SerializeField, Min(0f)] private float _bottomPadding;
    [SerializeField] private Topic[] _topics;

    private readonly List<Topic> _pages = new List<Topic>();
    private int _pageIndex;
    private int _penalty;
    private Func<bool> _tryPause;
    private Action _resumePlay;
    private Func<bool> _refreshSkins;
    private Action _leaveGame;
    private UILayout.Viewport _layout;
    private float _panelFit = 1f;
    private bool _triggerOnRight;
    private int _resumeFrame = -1;
    private bool _leavePending;
    private string _leaveWarning;
    internal bool IsOpen => _overlay.activeSelf;
    internal bool BlocksInput => IsOpen || _resumeFrame == Time.frameCount;
    /// <summary>배틀에서 안전 영역 왼쪽부터 일시정지 버튼의 오른쪽 끝까지의 캔버스 거리다.</summary>
    internal float TriggerRightEdge => Mathf.Abs(_trigger.anchoredPosition.x) + _trigger.rect.xMax;

    /// <summary>씬 생성 시 정지 요청 <paramref name="tryPause"/>, 재개 <paramref name="resumePlay"/>,
    /// 스킨 반영 <paramref name="refreshSkins"/>과 나가기 <paramref name="leaveGame"/>를 한 번 연결한다.</summary>
    internal void Initialize(Func<bool> tryPause, Action resumePlay, Func<bool> refreshSkins, Action leaveGame)
    {
        _tryPause = tryPause;
        _resumePlay = resumePlay;
        _refreshSkins = refreshSkins;
        _leaveGame = leaveGame;
    }

    /// <summary>첫 입력 직전에 <paramref name="spec"/>과 육각형 여부 <paramref name="hex"/>로 안내를 준비한다.
    /// 방어선 감점 <paramref name="penalty"/>와 라이프 사용 여부 <paramref name="paid"/>를 반영한다.</summary>
    internal void Bind(GameSpec spec, bool hex, int? penalty, bool paid)
    {
        foreach (LocalizedCaption caption in _captions)
        {
            caption.Label.text = LocalizationManager.Text(caption.Key);
        }
        _title.text = LocalizationManager.Text("pause.title");
        _styleLabel.text = LocalizationManager.Text("skin.title");
        _styleBack.text = LocalizationManager.Text("pause.back");
        _picker.SetShape(hex);
        _leave.text = _accept.text = LocalizationManager.Text("pause.leave");
        _resume.text = LocalizationManager.Text("pause.resume");
        _question.text = LocalizationManager.Text("pause.question");
        _leaveWarning = LocalizationManager.Text(paid ? "pause.paid" : "pause.warning");
        _warning.text = _leaveWarning;
        _cancel.text = LocalizationManager.Text("common.cancel");
        _back.text = LocalizationManager.Text("pause.back");
        _triggerOnRight = spec.mode == GameMode.Stage;
        // 개별 스테이지의 왼쪽 위에는 목표 배지가 있다.
        float inset = Mathf.Abs(_trigger.anchoredPosition.x);
        _trigger.anchoredPosition = new Vector2(_triggerOnRight ? -inset : inset, _trigger.anchoredPosition.y);
        BindExamples();
        BindTopics(spec, penalty);
        _trigger.gameObject.SetActive(true);
        RefreshLayout();
    }

    /// <summary>모든 예시에 보드의 블록을 연결한다. <paramref name="materialOnly"/>이면 원화를 다시 읽지 않는다.</summary>
    private void BindExamples(bool materialOnly = false)
    {
        Material material = _picker.BlockMaterial;
        foreach (Blocks group in _blocks)
        {
            Sprite sprite = materialOnly ? null : AssetManager.Instance.LoadAsset<Sprite>(group.Address);
            foreach (Image cell in group.Cells)
            {
                cell.material = material;
                if (!materialOnly)
                {
                    cell.sprite = sprite;
                    cell.enabled = sprite != null;
                }
            }
        }
    }

    /// <summary><paramref name="spec"/>의 조작법을 맨 앞에 두고 <paramref name="penalty"/>가 적용되는 판에만 방어선 설명을 넣는다.</summary>
    private void BindTopics(GameSpec spec, int? penalty)
    {
        _pages.Clear();
        _penalty = penalty.GetValueOrDefault();
        _penaltyExample.text = (-2L * _penalty).ToString();
        foreach (Topic topic in _topics)
        {
            topic.Illustration.SetActive(false);
            bool visible = topic.Audience switch
            {
                Audience.Battle => spec.mode == GameMode.Battle,
                Audience.Defense => penalty.HasValue,
                Audience.Stage => spec.mode == GameMode.Stage,
                _ => true
            };
            if (!visible)
            {
                continue;
            }
            if (topic.Mode != PuzzleType.None && topic.Mode == spec.rule.puzzleType)
            {
                _pages.Insert(0, topic);
            }
            else
            {
                _pages.Add(topic);
            }
        }
        _pageIndex = 0;
    }

    /// <summary>양 끝에서 순환하도록 <paramref name="index"/>를 보정하고 그림과 요약을 함께 바꾼다.</summary>
    private void ShowPage(int index)
    {
        if (!IsOpen || !_guide.activeSelf)
        {
            return;
        }
        _pages[_pageIndex].Illustration.SetActive(false);
        _pageIndex = (index + _pages.Count) % _pages.Count;
        Topic topic = _pages[_pageIndex];
        topic.Illustration.SetActive(true);
        _heading.text = LocalizationManager.Text(topic.TitleKey);
        _body.text = LocalizationManager.Text(topic.BodyKey, _penalty);
        _pageNumber.text = LocalizationManager.Text("common.progress", _pageIndex + 1, _pages.Count);
    }

    /// <summary>앞 설명으로 이동한다.</summary>
    [Preserve]
    public void PreviousPage() => ShowPage(_pageIndex - 1);

    /// <summary>다음 설명으로 이동한다.</summary>
    [Preserve]
    public void NextPage() => ShowPage(_pageIndex + 1);

    /// <summary>화면 배치를 갱신하고 서버 응답 때문에 보류한 나가기를 한 번만 처리한다.</summary>
    private void Update()
    {
        RefreshLayout();
        if (_leavePending && !Main.Instance.IsAppInactive)
        {
            _leavePending = false;
            _warning.text = _leaveWarning;
            if (!Main.Instance.IsMovingScene)
            {
                _leaveGame();
            }
        }
    }

    /// <summary>화면 크기와 안전 여백이 달라진 경우에만 위치와 배율을 반영한다.</summary>
    private void RefreshLayout()
    {
        if ((!_trigger.gameObject.activeSelf && !IsOpen) || !UILayout.TryUpdate(ref _layout, ((RectTransform)transform).rect.size))
        {
            return;
        }
        Rect safe = _layout.SafeArea;
        float x = _triggerOnRight ? _layout.Anchors.xMax : _layout.Anchors.xMin;
        _trigger.SetAnchors(x, _layout.Anchors.yMax, x, _layout.Anchors.yMax);
        _panel.anchoredPosition = safe.center - _layout.CanvasSize * 0.5f;
        Vector2 fit = safe.size / _panel.sizeDelta;
        _panelFit = Mathf.Min(1f, Mathf.Min(fit.x, fit.y));
        PopupMotion.Fit(_panel, _panelFit);
    }

    /// <summary>일시정지 버튼에서 시작한 드래그가 퍼즐까지 이어지지 않게 <paramref name="point"/>를 판별한다.</summary>
    internal bool ContainsTrigger(Vector2 point) =>
        _trigger.gameObject.activeInHierarchy &&
        RectTransformUtility.RectangleContainsScreenPoint(_trigger, point, null, _triggerImage.raycastPadding);

    /// <summary>경기 종료와 함께 진입 버튼을 숨긴다.</summary>
    internal void HideTrigger() => _trigger.gameObject.SetActive(false);

    /// <summary>경기가 정지되면 메뉴부터 보여 준다.</summary>
    [Preserve]
    public void OpenPause()
    {
        if (!_trigger.gameObject.activeInHierarchy || IsOpen || !_tryPause())
        {
            return;
        }
        HideTrigger();
        PopupMotion.Open(_overlay, _panel, _panelFit);
    }

    /// <summary>메뉴에서만 하위 화면 <paramref name="page"/>으로 이동한다.</summary>
    private bool OpenFromMenu(GameObject page)
    {
        if (!IsOpen || !_menu.activeSelf)
        {
            return false;
        }
        _menu.SetActive(false);
        page.SetActive(true);
        PopupMotion.Play(page.transform);
        return true;
    }

    /// <summary>정지 상태를 유지하고 하위 화면 <paramref name="page"/>을 닫는다.</summary>
    private void ReturnToMenu(GameObject page)
    {
        page.SetActive(false);
        _menu.SetActive(true);
    }

    /// <summary>게임 설명은 항상 현재 퍼즐의 조작법부터 시작한다.</summary>
    [Preserve]
    public void OpenGuide()
    {
        if (OpenFromMenu(_guide))
        {
            ShowPage(0);
        }
    }

    /// <summary>설명 화면의 닫기와 돌아가기는 경기를 재개하지 않는다.</summary>
    [Preserve]
    public void CloseGuide()
    {
        if (_guide.activeSelf)
        {
            ReturnToMenu(_guide);
        }
    }

    /// <summary>선택한 설명 하나만 측정하여 상세 팝업의 맨 위부터 보여 준다.</summary>
    [Preserve]
    public void OpenDetails()
    {
        if (!IsOpen || !_guide.activeSelf)
        {
            return;
        }
        _guide.SetActive(false);
        _details.SetActive(true);
        PopupMotion.Play(_details.transform);
        _detailTitle.text = _heading.text;
        _detailBody.text = LocalizationManager.Text(_pages[_pageIndex].DetailKey, _penalty);
        RectTransform body = _detailBody.rectTransform;
        float height = Mathf.Ceil(_detailBody.GetPreferredValues(_detailBody.text, body.rect.width, Mathf.Infinity).y);
        body.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, height);
        float contentHeight = height - body.anchoredPosition.y + _bottomPadding;
        _scroll.content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, contentHeight);
        _scroll.StopMovement();
        _scroll.verticalNormalizedPosition = 1f;
    }

    /// <summary>경기를 재개하지 않고 읽던 요약 페이지로 돌아간다.</summary>
    [Preserve]
    public void CloseDetails()
    {
        if (!_details.activeSelf)
        {
            return;
        }
        _scroll.StopMovement();
        _details.SetActive(false);
        // 설명이 확대되는 중 상세를 열면 비활성화 시점의 배율에서 연출이 중단된다.
        PopupMotion.Fit(_guide.transform, 1f);
        _guide.SetActive(true);
    }

    /// <summary>정지 상태에서 현재 모드의 블록과 보드를 함께 비교한다.</summary>
    [Preserve]
    public void OpenSkins()
    {
        OpenFromMenu(_stylePanel);
    }

    /// <summary>선택한 재질을 내 보드와 조작 예시에 함께 적용하고 메뉴로 돌아간다.</summary>
    [Preserve]
    public void CloseSkins()
    {
        if (!_stylePanel.activeSelf)
        {
            return;
        }
        if (_refreshSkins())
        {
            BindExamples(true);
        }
        ReturnToMenu(_stylePanel);
    }

    /// <summary>닫기와 계속하기 모두 팝업을 닫고 다음 프레임의 새 입력부터 받는다.</summary>
    [Preserve]
    public void Resume()
    {
        if (!IsOpen || !_menu.activeSelf || Main.Instance.IsMovingScene)
        {
            return;
        }
        _resumeFrame = Time.frameCount;
        _scroll.StopMovement();
        _overlay.SetActive(false);
        _trigger.gameObject.SetActive(true);
        _resumePlay();
    }

    /// <summary>메뉴에서 나가기 확인으로 전환한다.</summary>
    [Preserve]
    public void AskLeave()
    {
        OpenFromMenu(_confirm);
    }

    /// <summary>정지 상태를 유지하고 메뉴로 돌아간다.</summary>
    [Preserve]
    public void CancelLeave()
    {
        if (!_confirm.activeSelf || Main.Instance.IsMovingScene)
        {
            return;
        }
        _leavePending = false;
        _warning.text = _leaveWarning;
        ReturnToMenu(_confirm);
    }

    /// <summary>완주 처리 없이 기존 로비 복귀 절차로 이동한다.</summary>
    [Preserve]
    public void Leave()
    {
        if (!IsOpen || !_confirm.activeSelf || _leavePending || Main.Instance.IsMovingScene)
        {
            return;
        }
        // 계정 확인 중에는 Main.MoveScene이 새 전환을 받지 않는다. 그동안은 취소할 수 있다.
        if (Main.Instance.IsAppInactive)
        {
            _leavePending = true;
            _warning.text = LocalizationManager.Text("game.checking_account");
            return;
        }
        _leaveGame();
    }
}
