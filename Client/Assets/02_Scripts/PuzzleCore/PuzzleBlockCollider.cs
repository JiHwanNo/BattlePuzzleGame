using UnityEngine;

/// <summary>입력 판정에 사용되는 블럭 뷰와 충돌 영역을 연결한다.</summary>
public class PuzzleBlockCollider : MonoBehaviour
{
    /// <summary> 이 콜라이더가 속한 블럭 뷰 </summary>
    [SerializeField]
    private PuzzleBlockView _block;

    /// <summary>입력 판정에 사용할 프리팹의 블럭 참조다.</summary>
    internal PuzzleBlockView BlockView => _block;

    /// <summary> 충돌체 컴포넌트 </summary>
    [SerializeField]
    private BoxCollider2D _boxCollider2D;

    /// <summary>
    /// 연결된 뷰의 스프라이트 크기에 맞춰 BoxCollider2D의 크기를 자동으로 조절합니다.
    /// </summary>
    public void AdjustColliderSize()
    {
        if (_block != null && _block.SpriteRenderer != null && _block.SpriteRenderer.sprite != null)
        {
            if (_boxCollider2D != null)
            {
                _boxCollider2D.size = _block.SpriteRenderer.sprite.bounds.size;
            }
        }
    }
}
