using Puzzle.Core;
using UnityEngine;
using DG.Tweening;

/// <summary>
/// 개별 퍼즐 블럭의 시각적 표현과 애니메이션을 담당하는 클래스입니다.
/// </summary>
public class PuzzleBlockView : MonoBehaviour    
{
    /// <summary> 블럭 이미지를 렌더링할 컴포넌트 </summary>
    [SerializeField]
    private SpriteRenderer _spriteRenderer;

    /// <summary> 블럭의 물리적 충돌 및 입력을 담당하는 컴포넌트 </summary>
    [SerializeField]
    private PuzzleBlockCollider _boxCollider;

    /// <summary> 외부(Collider 등)에서 스프라이트 정보를 얻기 위한 프로퍼티 </summary>
    public SpriteRenderer SpriteRenderer => _spriteRenderer;

    /// <summary> 이 뷰와 연결된 블럭 모델 데이터 </summary>
    private Block _blockData;
    private BlockState? _displayedState;
    private GridPos _destination;
    private TweenCallback _groupCompleted;
    private TweenCallback _movementCompleted;
    private TweenCallback _destroyCompleted;

    /// <summary> 이 블럭이 위치한 보드상의 그리드 좌표 </summary>
    private GridPos _gridPos;

    /// <summary> 현재 그리드 좌표를 반환하는 프로퍼티 (Controller 등에서 활용) </summary>
    public GridPos GridPos => _gridPos;

    /// <summary> 이 블럭을 관리하는 보드 뷰 참조 </summary>
    private PuzzleBoardView _boardView;

    /// <summary> 입력 소유권을 확인하기 위한 소속 보드입니다. </summary>
    public PuzzleBoardView BoardView => _boardView;

    /// <summary> 풀 반환과 새 요청마다 증가하여 이전 스프라이트 콜백을 무효화합니다. </summary>
    private ulong _visualRequestVersion;

    /// <summary> 풀 반환 또는 비활성화 시 대기 중인 이미지 요청을 무효화합니다. </summary>
    private void OnDisable()
    {
        _visualRequestVersion++;
        if (_blockData != null)
        {
            _blockData.StateChanged -= _markChanged;
        }
    }

    private System.Action _markChanged;

    /// <summary>일시적으로 숨겼던 블럭도 최신 상태를 한 번 반영한다.</summary>
    private void OnEnable()
    {
        if (_blockData != null && _boardView != null)
        {
            _blockData.StateChanged += _markChanged;
            UpdateStateVisual();
        }
    }

    /// <summary>판정 도중에는 표시를 바꾸지 않고 소속 보드에 갱신을 예약한다.</summary>
    private void MarkChanged()
    {
        _boardView.MarkStateChanged(this);
    }

    /// <summary>
    /// 블럭 뷰를 특정 모델 데이터 및 좌표로 초기화합니다.
    /// </summary>
    /// <param name="blockData">연결할 블럭 모델 객체</param>
    /// <param name="pos">배치될 그리드 좌표</param>
    /// <param name="boardView">관리 중인 보드 뷰 객체</param>
    public void Initialize(Block blockData, GridPos pos, PuzzleBoardView boardView)
    {
        _markChanged ??= MarkChanged;
        if (_blockData != null)
        {
            _blockData.StateChanged -= _markChanged;
        }
        _blockData = blockData;
        if (_blockData != null && isActiveAndEnabled)
        {
            _blockData.StateChanged += _markChanged;
        }
        _displayedState = null;
        _gridPos = pos;
        _boardView = boardView;

        // 생성되거나 풀에서 재사용될 때 이전의 애니메이션 상태(예: Scale 0)를 리셋
        transform.DOKill();
        _groupCompleted = null;
        if (_movementCompleted == null)
        {
            _movementCompleted = OnMovementCompleted;
            _destroyCompleted = OnDestroyCompleted;
        }
        transform.localScale = Vector3.one;

        UpdateVisual();
        UpdateStateVisual();
    }

    /// <summary>이동한 블록의 새 좌표 <paramref name="pos"/>와 선택·매칭 색을 반영한다.</summary>
    internal void CompleteMovement(GridPos pos)
    {
        _gridPos = pos;
        UpdateStateVisual();
    }

    /// <summary>
    /// 모델 데이터의 상태에 맞춰 블럭의 스프라이트나 색상 등을 업데이트합니다.
    /// </summary>
    public void UpdateVisual()
    {
        ulong requestVersion = ++_visualRequestVersion;
        if (_blockData == null)
        {
            return;
        }

        if (_spriteRenderer != null)
        {
            // 새 이미지가 도착하기 전에는 이전 블럭 이미지를 노출하지 않습니다.
            _spriteRenderer.sharedMaterial = _boardView.BlockFinish;
            _spriteRenderer.sprite = null;
            string blockId = _blockData.GetBlockId();
            string address = $"Block_{blockId}";

            // 풀 재사용 시 레이어가 리셋될 수 있으므로 명시적으로 설정
            _spriteRenderer.sortingLayerName = "Ingame";
            _spriteRenderer.sortingOrder = 10;
            _spriteRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;

            /// <summary> 현재 요청의 스프라이트를 적용하고 충돌체 크기를 갱신합니다. </summary>
            /// <param name="sprite">로드한 블럭 스프라이트</param>
            void OnSpriteLoaded(Sprite sprite)
            {
                // 비동기 로드 도중 블럭이 파괴되었을 수 있으므로 null 체크 필수
                if (this == null || _spriteRenderer == null || requestVersion != _visualRequestVersion)
                {
                    return;
                }

                _spriteRenderer.sprite = sprite;

                if (_boxCollider != null)
                {
                    _boxCollider.AdjustColliderSize();
                }
            }

            /// <summary> 현재 스프라이트 요청의 실패를 기록합니다. </summary>
            void OnSpriteLoadFailed()
            {
                if (this == null || requestVersion != _visualRequestVersion)
                {
                    return;
                }
                Debug.LogWarning($"[PuzzleBlockView] 스프라이트 로드 실패! 주소: {address}");
            }

            AssetManager.AssetArguments<Sprite> args = new AssetManager.AssetArguments<Sprite>
            {
                address = address,
                successCallback = OnSpriteLoaded,
                failedCallback = OnSpriteLoadFailed
            };

            AssetManager.Instance.LoadAssetAsync(args);
        }
    }

    /// <summary>
    /// 블럭의 논리적 상태(State)에 따라 색상이나 크기 등 시각적 피드백을 업데이트합니다.
    /// </summary>
    public void UpdateStateVisual()
    {
        if (_blockData == null || _displayedState == _blockData.State || _spriteRenderer == null)
        {
            return;
        }

        _displayedState = _blockData.State;
        switch (_displayedState.Value)
        {
            case BlockState.Selected:
                // 선택 시 노란색 강조
                _spriteRenderer.color = Color.yellow;
                break;

            case BlockState.Matched:
                // 모델 판정이 스왑·낙하 연출보다 앞서도 3매치 블럭이 미리 흐려지지 않게 합니다.
                _spriteRenderer.color = _boardView != null && _boardView.KeepMatchedBlockColor
                    ? Color.white : new Color(1f, 1f, 1f, 0.5f);
                break;

            default:
                // 기본 상태
                _spriteRenderer.color = Color.white;
                break;
        }
    }

    /// <summary>선택한 블럭을 잠깐 확대한다.</summary>
    private void PlayClickAnimation()
    {
        transform.DOScale(1.1f, 0.038f).SetId(_boardView).SetLoops(2, LoopType.Yoyo);
    }

    /// <summary><paramref name="type"/>에 따라 <paramref name="targetLocalPos"/>까지 이동 또는 낙하하고
    /// <paramref name="destination"/>을 적용한 뒤 같은 그룹의 <paramref name="onComplete"/>를 호출한다.</summary>
    internal void PlayMovement(ViewType type, GridPos destination, Vector3 targetLocalPos, TweenCallback onComplete)
    {
        _destination = destination;
        _groupCompleted = onComplete;
        Ease ease = type == ViewType.Move ? Ease.OutBack : Ease.OutQuad;
        transform.DOLocalMove(targetLocalPos, 0.075f).SetId(_boardView).SetEase(ease).OnComplete(_movementCompleted);
    }

    /// <summary>도착한 블럭의 좌표를 갱신하고 이동 그룹에 완료를 알린다.</summary>
    private void OnMovementCompleted()
    {
        TweenCallback completed = _groupCompleted;
        _groupCompleted = null;
        CompleteMovement(_destination);
        completed.Invoke();
    }

    /// <summary>파괴 연출 후 풀에 반납하고 <paramref name="onComplete"/>로 완료를 알린다.</summary>
    internal void PlayDestroyAnimation(TweenCallback onComplete)
    {
        _groupCompleted = onComplete;
        transform.DOScale(0f, 0.075f).SetId(_boardView).SetEase(Ease.InBack, 2.8f).OnComplete(_destroyCompleted);
    }

    /// <summary>풀에 반환하기 전에 이번 그룹의 콜백을 분리한다.</summary>
    private void OnDestroyCompleted()
    {
        TweenCallback completed = _groupCompleted;
        _groupCompleted = null;
        PoolManager.Instance.Release(gameObject);
        completed.Invoke();
    }

    /// <summary>생성 연출이 끝나면 <paramref name="onComplete"/>로 완료를 알린다.</summary>
    internal void PlayCreateAnimation(TweenCallback onComplete)
    {
        transform.localScale = Vector3.zero;
        transform.DOScale(1.0f, 0.075f).SetId(_boardView).SetEase(Ease.OutBack).OnComplete(onComplete);
    }

    /// <summary>
    /// 이 뷰가 참조하고 있는 블럭 모델 데이터를 반환합니다.
    /// </summary>
    /// <returns>연결된 블럭 모델 데이터</returns>
    public Block GetBlockData() => _blockData;

    /// <summary>
    /// 보드 뷰(Raycast) 등에 의해 이 블럭이 클릭되었다고 판정되었을 때 호출됩니다.
    /// </summary>
    public void OnClicked()
    {
        // 연출 중이면 입력 무시
        if (_boardView == null || !_boardView.InputEnabled || _boardView.IsAnimating)
        {
            return;
        }

        // 로직 전달은 즉시 수행
        if (_boardView != null)
        {
            _boardView.OnBlockInput(_gridPos);
        }

        // 클릭 애니메이션 재생 (비동기)
        PlayClickAnimation();
    }
}
