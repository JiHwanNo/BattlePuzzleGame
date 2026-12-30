using Puzzle.Core;
using UnityEngine;

/// <summary>
/// 개별 퍼즐 셀(배경 타일)의 시각적 표현을 담당하는 클래스입니다.
/// </summary>
public class PuzzleCellView : MonoBehaviour
{
    /// <summary> 셀 이미지를 렌더링할 컴포넌트 </summary>
    [SerializeField]
    private SpriteRenderer _spriteRenderer;

    /// <summary>보드 스킨과 표시 준비 상태를 갱신할 셀 렌더러다.</summary>
    public SpriteRenderer SpriteRenderer => _spriteRenderer;

    /// <summary> 연결된 셀 모델 데이터 </summary>
    private PuzzleCell _cellData;

    /// <summary> 관리 중인 보드 뷰 참조 </summary>
    private PuzzleBoardView _boardView;

    /// <summary>
    /// 셀의 표시 데이터와 보드 모양을 연결한다.
    /// </summary>
    /// <param name="cellData">연결할 셀 모델 객체</param>
    /// <param name="boardView">보드 뷰 객체</param>
    public void Initialize(PuzzleCell cellData, PuzzleBoardView boardView)
    {
        _cellData = cellData;
        _boardView = boardView;

        UpdateVisual();
    }

    /// <summary>
    /// 셀의 상태에 따라 시각적 요소(Sprite 등)를 업데이트합니다.
    /// 육각형(Hexagon) 보드인 경우 육각형 전용 스프라이트를 로드합니다.
    /// </summary>
    public void UpdateVisual()
    {
        if (_cellData == null)
        {
            return;
        }

        if (_spriteRenderer != null)
        {
            switch (_cellData.CellType)
            {
                case CellType.Normal:
                case CellType.Generator:
                    _spriteRenderer.gameObject.SetActive(true);

                    // 리플레이도 자신의 격자에 맞는 타일을 사용합니다.
                    if (_boardView != null)
                    {
                        BoardShape requestedShape = _boardView.Shape;
                        string spriteAddress = requestedShape == BoardShape.Hexagon ? "hexagonCell" : "squareCell";
                        _spriteRenderer.sharedMaterial = _boardView.TileFinish;
                        _spriteRenderer.sprite = null;

                        /// <summary> 셀 스프라이트와 충돌체 크기를 갱신합니다. </summary>
                        /// <param name="sprite">로드한 셀 스프라이트</param>
                        void OnCellSpriteLoaded(Sprite sprite)
                        {
                            if (_spriteRenderer != null && sprite != null && _boardView != null && _boardView.Shape == requestedShape)
                            {
                                _spriteRenderer.sprite = sprite;
                            }
                        }

                        // Addressables 비동기 로드를 통해 스프라이트 교체
                        AssetManager.Instance.LoadAssetAsync<Sprite>(new AssetManager.AssetArguments<Sprite>()
                        {
                            address = spriteAddress,
                            successCallback = OnCellSpriteLoaded
                        });
                    }
                    break;

                case CellType.Close:
                    _spriteRenderer.gameObject.SetActive(false);
                    break;
            }
        }
    }
}
