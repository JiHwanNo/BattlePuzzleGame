using UnityEngine;
using UnityEngine.Rendering;
using System.Collections.Generic;

using Puzzle.Core;
using System.Collections;
using DG.Tweening;

/// <summary>
/// 퍼즐 보드의 데이터(Model)를 받아 화면에 시각적으로 렌더링하는 View 클래스입니다.
/// 보드의 크기에 맞춰 타일과 블럭들을 배치하고 관리합니다.
/// </summary>
public class PuzzleBoardView : MonoBehaviour
{
    /// <summary> 생성할 셀(배경 타일) 프리팹의 Resources 경로 </summary>
    private string cellAddress = "Prefab/Puzzle/CellPrefab";

    /// <summary> 생성할 블럭 프리팹의 Resources 경로 </summary>
    private string blockAddress = "Prefab/Puzzle/BlockPrefab";

    [Header("Hierarchy Roots")]
    /// <summary> 셀들이 생성될 부모 트랜스폼 </summary>
    public Transform cellRoot;

    /// <summary> 블럭들이 생성될 부모 트랜스폼 </summary>
    public Transform blockRoot;

    private Transform _visibleBlocks;
    private readonly Dictionary<int, Transform> _blockLayers = new Dictionary<int, Transform>();
    private readonly List<Sprite> _maskSprites = new List<Sprite>();

    [Header("Settings")]
    /// <summary> 타일 한 칸의 시각적 크기 </summary>
    public float cellSize = 1.0f;

    /// <summary> 보드 외곽의 여백 크기 </summary>
    public float padding = 1.0f;

    /// <summary> true이면 DrawBoard 시 카메라 orthographicSize 조정을 건너뜁니다. (리플레이 보드용) </summary>
    public bool skipCameraAlign = false;

    /// <summary> 
    /// 보드의 수직 위치 오프셋 (0: 중앙, 0.5: 상단 정렬, -0.5: 하단 정렬) 
    /// </summary>
    [Range(-0.5f, 0.5f)]
    public float offsetY = 0f;

    /// <summary> 씬 뷰에서 그리드 좌표와 블럭 정보를 표시할지 여부 </summary>
    public bool showDebugGrid = true;

    /// <summary> 현재 연결된 보드 모델 데이터 </summary>
    private IPuzzleBoard _board;

    /// <summary> 사용자 입력 전달 허용 여부입니다. 리플레이 보드는 비활성화합니다. </summary>
    public bool InputEnabled { get; set; } = true;

    /// <summary>초기 보드의 필수 원화나 프리팹을 준비하지 못한 이유다.</summary>
    internal string PreparationError { get; private set; }

    /// <summary> 캐싱된 보드 모양 (GetLocalPos 최적화용) </summary>
    private BoardShape _cachedBoardShape = BoardShape.None;

    /// <summary> 이 보드를 그릴 때 지정한 사각 또는 육각 격자 모양입니다. </summary>
    public BoardShape Shape => _cachedBoardShape;

    /// <summary>3매치는 스왑부터 파괴 연출까지 블럭 원색을 유지합니다.</summary>
    internal bool KeepMatchedBlockColor => _board is ThreeMatchPuzzleBoard;

    /// <summary> 로드된 셀 프리팹 캐시 </summary>
    private GameObject _cellPrefabObj;

    /// <summary> 로드된 블럭 프리팹 캐시 </summary>
    private GameObject _blockPrefabObj;
    
    /// <summary> 화면에 생성된 셀 뷰들을 좌표별로 관리하는 딕셔너리 </summary>
    private Dictionary<GridPos, PuzzleCellView> _cellViews = new Dictionary<GridPos, PuzzleCellView>();

    /// <summary> 화면에 생성된 블럭 뷰들을 좌표별로 관리하는 딕셔너리 </summary>
    private Dictionary<GridPos, PuzzleBlockView> _blockViews = new Dictionary<GridPos, PuzzleBlockView>();

    /// <summary> 보드 연출 액션 그룹 대기열 (프레임 단위로 그룹화됨) </summary>
    private List<BoardViewAction> _frameActions = new List<BoardViewAction>();
    private Queue<List<BoardViewAction>> _actionQueue = new Queue<List<BoardViewAction>>();

    /// <summary> 액션 그룹 리스트 재사용 풀 </summary>
    private readonly Stack<List<BoardViewAction>> _actionGroupPool = new Stack<List<BoardViewAction>>();

    /// <summary> 액션 그룹 사이 대기 시간 캐시 </summary>
    private static readonly WaitForSeconds _actionGroupDelay = new WaitForSeconds(0.019f);

    /// <summary> 현재 연출이 진행 중인지 여부 </summary>
    private bool _isAnimating = false;

    /// <summary> 드래그 연결 궤적을 표시하는 라인 렌더러 </summary>
    private LineRenderer _lineRenderer;

    /// <summary> LineRenderer에 사용되는 머티리얼 (해제 시 파괴 필요) </summary>
    private Material _lineMaterial;

    /// <summary> 링크 경로 위 연결 지점 표시용 포인트 오브젝트 풀 </summary>
    private List<GameObject> _linkPointMarkers = new List<GameObject>();

    /// <summary> 포인트 마커용 프로시저럴 원형 텍스처 </summary>
    private Texture2D _circleTexture;

    /// <summary> 포인트 마커용 스프라이트 </summary>
    private Sprite _circleSprite;

    /// <summary> 마지막으로 화면에 반영한 링크 경로의 좌표 복사본입니다. </summary>
    private readonly List<GridPos> _previousLinkPath = new List<GridPos>();

    [SerializeField] private PuzzleSkins _skins;
    internal JellyPopView Jelly { get; set; }
    internal Material BlockFinish { get; private set; }
    internal Material TileFinish { get; private set; }
    private Material _originalBlock;
    private Material _originalTile;

    /// <summary>선택이 바뀐 종류만 갱신하고 도움말의 블록 그림도 바꿔야 하는지 반환한다.</summary>
    internal bool RefreshSkins()
    {
        Material block = _skins != null ? _skins.Selected(true).Finish : null;
        Material tile = _skins != null ? _skins.Selected(false).Finish : null;
        block = block != null ? block : _originalBlock;
        tile = tile != null ? tile : _originalTile;
        bool blockChanged = BlockFinish != block;
        if (blockChanged)
        {
            BlockFinish = block;
            foreach (PuzzleBlockView current in _blockViews.Values)
            {
                current.SpriteRenderer.sharedMaterial = block;
            }
        }
        if (TileFinish != tile)
        {
            TileFinish = tile;
            foreach (PuzzleCellView cell in _cellViews.Values)
            {
                cell.SpriteRenderer.sharedMaterial = tile;
            }
        }
        return blockChanged;
    }

    private const int MaxMatchFragments = 24;
    private readonly List<SpriteRenderer> _matchFragments = new List<SpriteRenderer>(MaxMatchFragments);
    private LineRenderer _linkRing;
    private LineRenderer _pivotBorder;
    private LineRenderer _pivotGlow;
    /// <summary>보드 테두리와 경기 정보 줄이 공유하는 현재 프레임의 금빛 강도다.</summary>
    internal float PivotPulse { get; private set; }
    private readonly List<Vector3> _pivotOutlinePoints = new List<Vector3>();
    private Tween _linkTipTravel;
    private Tween _linkTipPulse;
    private static readonly Color _linkTrailColor = new Color(0.22f, 0.86f, 0.85f);
    private static readonly Color _readyTrailColor = new Color(1f, 0.76f, 0.31f);
    private readonly List<LineRenderer> _bombWaves = new List<LineRenderer>();

    /// <summary> 현재 보드가 애니메이션 연출 중인지 여부를 반환합니다. </summary>
    public bool IsAnimating => _isAnimating;

    private bool _presentationPaused;
    private readonly HashSet<PuzzleBlockView> _changedBlocks = new HashSet<PuzzleBlockView>();

    /// <summary>여러 틱에 걸쳐 바뀐 <paramref name="view"/>도 화면 프레임마다 한 번만 처리한다.</summary>
    internal void MarkStateChanged(PuzzleBlockView view) => _changedBlocks.Add(view);

    /// <summary>경기 결과를 표시한 뒤 마지막 화면을 유지하고 액션 완료를 기다리는 작업을 끝낸다.</summary>
    internal void FreezePresentation()
    {
        SetPresentationPaused(true);
        StopAllCoroutines();
        DOTween.Kill(this);
        _isAnimating = false;
    }

    /// <summary><paramref name="paused"/>에 따라 이 보드의 액션 처리와 트윈만 정지하거나 재개한다.</summary>
    internal void SetPresentationPaused(bool paused)
    {
        if (_presentationPaused == paused)
        {
            return;
        }
        _presentationPaused = paused;
        if (paused)
        {
            DOTween.Pause(this);
        }
        else
        {
            DOTween.Play(this);
        }
    }

#if UNITY_EDITOR
    /// <summary> 디버그 기즈모용 캐싱된 GUIStyle (매 프레임 할당 방지) </summary>
    private static GUIStyle _debugStyle;

    /// <summary>
    /// 유니티 에디터의 씬 뷰에서 그리드 좌표와 블럭 정보를 텍스트로 표시합니다.
    /// </summary>
    private void OnDrawGizmos()
    {
        if (!showDebugGrid || _board == null || _board.Cells == null)
        {
            return;
        }

        if (_debugStyle == null)
        {
            _debugStyle = new GUIStyle();
            _debugStyle.normal.textColor = Color.yellow;
            _debugStyle.fontSize = 12;
            _debugStyle.alignment = TextAnchor.MiddleCenter;
        }
        GUIStyle style = _debugStyle;

        foreach (KeyValuePair<GridPos, PuzzleCell> kvp in _board.Cells)
        {
            GridPos pos = kvp.Key;
            PuzzleCell cell = kvp.Value;
            
            Transform root = cellRoot != null ? cellRoot : transform;
            Vector3 worldPos = root.TransformPoint(GetLocalPos(pos));
            
            string info = $"({pos.X},{pos.Y})";

            if (_blockViews.TryGetValue(pos, out PuzzleBlockView blockView))
            {
                Block blockData = blockView.GetBlockData();
                string blockId = null;
                if (blockData != null)
                {
                    blockId = blockData.GetBlockId();
                }
                if (blockId == null)
                {
                    blockId = "NullData";
                }
                info += $"\nID: {blockId}";
            }
            else if (cell.Block != null)
            {
                if (_board.State == BoardState.Waiting)
                {
                    info += $"\nID: {cell.Block.GetBlockId()}\n[MISSING VIEW]";
                }
                else
                {
                    info += $"\nID: {cell.Block.GetBlockId()}\n[PROCESSING]";
                }
            }
            else if (cell.CellType == CellType.Generator)
            {
                info += "\n[GEN]";
            }
            else
            {
                info += "\n[EMPTY]";
            }

            UnityEditor.Handles.Label(worldPos, info, style);
            Gizmos.color = new Color(1, 1, 1, 0.2f);
            Gizmos.DrawWireCube(worldPos, new Vector3(cellSize * 0.9f, cellSize * 0.9f, 0.1f));
        }
    }
#endif

    /// <summary> 보드가 화면에서 사라지면 진행 중인 일회성 효과를 정리합니다.</summary>
    private void OnDisable()
    {
        ClearFeedback();
        HideAllLinkPointMarkers();
        _previousLinkPath.Clear();
        if (_lineRenderer != null)
        {
            _lineRenderer.positionCount = 0;
        }
    }

    /// <summary> 코루틴을 중단하고 애니메이션 상태와 링크 표시 리소스를 정리합니다. </summary>
    private void OnDestroy()
    {
        StopAllCoroutines();
        DOTween.Kill(this);
        _isAnimating = false;

        ClearBlockMasks();
        if (_lineMaterial != null)
        {
            Destroy(_lineMaterial);
            _lineMaterial = null;
        }
        if (_circleTexture != null)
        {
            Destroy(_circleTexture);
            _circleTexture = null;
        }
        if (_circleSprite != null)
        {
            Destroy(_circleSprite);
            _circleSprite = null;
        }
    }

    /// <summary>
    /// 보드 데이터를 바탕으로 셀과 블럭을 화면에 그립니다.
    /// </summary>
    /// <param name="boardData">그릴 보드 모델</param>
    /// <param name="boardShape">보드 모양 (null이면 StageInjection에서 조회)</param>
    public void DrawBoard(IPuzzleBoard boardData, BoardShape? boardShape = null)
    {
        _board = boardData;
        PreparationError = null;

        // 보드 모양 캐싱 (GetLocalPos에서 매번 StageInjection 조회 방지)
        if (boardShape.HasValue)
        {
            _cachedBoardShape = boardShape.Value;
        }
        else
        {
            GameSpec spec = StageInjection.Instance.GetGameSpec();
            _cachedBoardShape = BoardShape.None;
            if (spec != null)
            {
                _cachedBoardShape = spec.rule.boardShape;
            }
        }

        if (_board.Cells == null)
        {
            PreparationError = LocalizationManager.Text("board_view.cells_failed");
            return;
        }

        _cellPrefabObj = AssetManager.Instance.LoadResource<GameObject>(cellAddress);
        _blockPrefabObj = AssetManager.Instance.LoadResource<GameObject>(blockAddress);

        if (_cellPrefabObj == null || _blockPrefabObj == null)
        {
            PreparationError = LocalizationManager.Text("board_view.prefab_failed");
            Debug.LogError($"[PuzzleBoardView] {PreparationError}");
            return;
        }
        if (!_cellPrefabObj.TryGetComponent(out PuzzleCellView cellPrefab) || cellPrefab.SpriteRenderer == null)
        {
            PreparationError = LocalizationManager.Text("board_view.cell_view");
            Debug.LogError($"[PuzzleBoardView] {PreparationError}");
            return;
        }
        PuzzleBlockView blockPrefab = _blockPrefabObj.GetComponent<PuzzleBlockView>();
        if (blockPrefab == null || blockPrefab.SpriteRenderer == null ||
            _blockPrefabObj.GetComponentInChildren<PuzzleBlockCollider>(true) == null ||
            _blockPrefabObj.GetComponentInChildren<BoxCollider2D>(true) == null)
        {
            PreparationError = LocalizationManager.Text("board_view.block_view");
            Debug.LogError($"[PuzzleBoardView] {PreparationError}");
            return;
        }

        ClearBoard();
        _originalBlock = blockPrefab.SpriteRenderer.sharedMaterial;
        _originalTile = cellPrefab.SpriteRenderer.sharedMaterial;
        RefreshSkins();
        SetupLineRenderer();

        if (cellRoot == null)
        {
            cellRoot = this.transform;
        }
        if (blockRoot == null)
        {
            blockRoot = this.transform;
        }
        _visibleBlocks = GetBlockLayer(_board.Height - 1);

        foreach (KeyValuePair<GridPos, PuzzleCell> kvp in _board.Cells)
        {
            GridPos gridPos = kvp.Key;
            PuzzleCell cell = kvp.Value;

            CreateCellView(gridPos, cell);

            if (cell.Block != null)
            {
                CreateBlockView(gridPos, cell.Block);
            }
        }

        if (!skipCameraAlign)
        {
            AlignBoardToCenter();
        }
    }

    /// <summary>셀·초기 블록·생성기에서 쓸 원화를 기다리고 생성된 뷰에 실제 스프라이트가 적용되었는지 확인한다.</summary>
    internal IEnumerator WaitForBoardArt()
    {
        if (PreparationError != null)
        {
            yield break;
        }
        if (_board == null || _board.Cells.Count == 0 || _cellViews.Count != _board.Cells.Count)
        {
            PreparationError = LocalizationManager.Text("board_view.setup_failed");
            yield break;
        }
        HashSet<string> blockIds = new HashSet<string>();
        foreach (PuzzleCell cell in _board.Cells.Values)
        {
            if (cell.Block != null)
            {
                blockIds.Add(cell.Block.GetBlockId());
            }
            foreach (string id in cell.generatorBlockIds)
            {
                blockIds.Add(id);
            }
        }
        int pending = blockIds.Count + 1;
        QueueSprite(Shape == BoardShape.Hexagon ? "hexagonCell" : "squareCell");
        foreach (string id in blockIds)
        {
            QueueSprite("Block_" + id);
        }

        /// <summary><paramref name="address"/> 원화의 성공 또는 실패 콜백을 등록한다.</summary>
        void QueueSprite(string address)
        {
            /// <summary><paramref name="sprite"/>의 준비 결과를 받아 남은 요청 수를 줄인다.</summary>
            void OnReady(Sprite sprite)
            {
                if (sprite == null)
                {
                    OnFailed();
                    return;
                }
                pending--;
            }
            /// <summary>로드하지 못한 원화 주소를 남긴다.</summary>
            void OnFailed()
            {
                Debug.LogError($"[PuzzleBoardView] 원화 로드 실패 {address}");
                PreparationError = LocalizationManager.Text("board_view.art_failed");
                pending--;
            }
            AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<Sprite>
            {
                address = address,
                successCallback = OnReady,
                failedCallback = OnFailed
            });
        }
        while (pending > 0 && PreparationError == null)
        {
            yield return null;
        }
        if (PreparationError != null)
        {
            yield break;
        }
        foreach (PuzzleCell cell in _board.Cells.Values)
        {
            PuzzleCellView tile = _cellViews[cell.Position];
            if ((cell.CellType == CellType.Normal || cell.CellType == CellType.Generator) &&
                (tile.SpriteRenderer == null || tile.SpriteRenderer.sprite == null))
            {
                PreparationError = LocalizationManager.Text("board_view.cell_art");
                yield break;
            }
            if (cell.Block != null && (!_blockViews.TryGetValue(cell.Position, out PuzzleBlockView block) ||
                block.SpriteRenderer == null || block.SpriteRenderer.sprite == null))
            {
                PreparationError = LocalizationManager.Text("board_view.block_art");
                yield break;
            }
        }
    }

    /// <summary> 링크 경로를 표시할 선과 마커 리소스를 준비합니다. </summary>
    private void SetupLineRenderer()
    {
        if (_lineRenderer == null)
        {
            GameObject lineObj = new GameObject("LinkLine");
            lineObj.transform.SetParent(this.transform);
            _lineRenderer = lineObj.AddComponent<LineRenderer>();
            _lineRenderer.startWidth = 25f;
            _lineRenderer.endWidth = 25f;
            _lineRenderer.positionCount = 0;
            _lineRenderer.useWorldSpace = true;
            _lineRenderer.sortingLayerName = "Ingame";
            _lineRenderer.sortingOrder = 100;

            if (_lineMaterial != null)
            {
                Destroy(_lineMaterial);
            }

            Shader shader = Shader.Find("Sprites/Default");

            if (shader != null)
            {
                _lineMaterial = new Material(shader);
                _lineRenderer.material = _lineMaterial;
            }
            else
            {
                Debug.LogError("[PuzzleBoardView] LineRenderer용 셰이더를 찾을 수 없습니다.");
            }

            _lineRenderer.numCornerVertices = 4;
            _lineRenderer.numCapVertices = 4;
            _lineRenderer.startColor = _linkTrailColor;
            _lineRenderer.endColor = Color.white;
        }
        _lineRenderer.positionCount = 0;

        // 포인트 마커용 원형 스프라이트 생성
        if (_circleSprite == null)
        {
            _circleTexture = CreateCircleTexture(64, Color.white);
            _circleSprite = Sprite.Create(
                _circleTexture,
                new Rect(0, 0, 64, 64),
                new Vector2(0.5f, 0.5f),
                1f
            );
        }
    }

    /// <summary>
    /// 프로시저럴 방식으로 원형 텍스처를 생성합니다.
    /// </summary>
    /// <param name="size">텍스처의 가로/세로 크기 (픽셀)</param>
    /// <param name="color">원의 색상</param>
    /// <returns>생성된 원형 텍스처</returns>
    private Texture2D CreateCircleTexture(int size, Color color)
    {
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        float center = size * 0.5f;
        float radius = center - 1f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), new Vector2(center, center));
                if (dist <= radius)
                {
                    tex.SetPixel(x, y, color);
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }

        tex.Apply();
        return tex;
    }

    /// <summary> 격자 좌표를 보드 형태에 맞는 로컬 위치로 변환합니다. </summary>
    /// <param name="pos">대상 격자 좌표</param>
    public Vector3 GetLocalPos(GridPos pos)
    {
        if (_board == null)
        {
            return Vector3.zero;
        }

        float offsetX = (_board.Width - 1) * cellSize / 2f;
        float offsetY = (_board.Height - 1) * cellSize / 2f;

        float xPos = pos.X * cellSize - offsetX;
        float yPos = pos.Y * cellSize - offsetY;

        // 육각형(Hexagon) 오프셋 처리 (Even-Q Flat-Top)
        if (_cachedBoardShape == BoardShape.Hexagon)
        {
            if (pos.X % 2 == 0)
            {
                yPos -= cellSize * 0.5f; // 짝수 열은 반 칸 아래로 배치
            }
        }

        return new Vector3(xPos, yPos, 0);
    }

    /// <summary> 보드를 화면 중앙에 배치하고 카메라 크기를 조정합니다. </summary>
    private void AlignBoardToCenter()
    {
        if (_board == null)
        {
            return;
        }

        // 육각형 보드일 때 짝수 열의 반 칸 오프셋을 실제 보드 높이에 반영
        float hexOffsetHeight = 0f;
        if (_cachedBoardShape == BoardShape.Hexagon && _board.Width > 1)
        {
            hexOffsetHeight = cellSize * 0.5f;
        }

        float boardHeight = (_board.Height * cellSize) + hexOffsetHeight;
        float totalRequiredWidth = (_board.Width * cellSize) + (padding * 2f);
        float totalRequiredHeight = boardHeight + (padding * 2f);

        Camera mainCamera = Camera.main;
        if (mainCamera != null)
        {
            float screenAspect = (float)Screen.width / Screen.height;
            float sizeByHeight = totalRequiredHeight / 2f;
            float sizeByWidth = (totalRequiredWidth / 2f) / screenAspect;

            mainCamera.orthographicSize = Mathf.Max(sizeByHeight, sizeByWidth);
            mainCamera.transform.position = new Vector3(0, 0, -10f);
        }

        float finalY = 0f;
        if (mainCamera != null)
        {
            float camHeightHalf = mainCamera.orthographicSize;
            float boardHeightHalf = boardHeight / 2f;
            float availableSpace = camHeightHalf - boardHeightHalf - padding;
            finalY = offsetY * 2f * availableSpace;
        }

        transform.localPosition = new Vector3(0, finalY, 0);
    }

    /// <summary><paramref name="camera"/>의 <paramref name="pixels"/> 안에 육각 셀까지 맞추고 <paramref name="alignTop"/>이면 위로, 기본은 아래로 정렬해 화면 영역을 반환한다.</summary>
    internal Rect FitBattleBoard(Camera camera, Rect pixels, bool alignTop = false)
    {
        float cell = cellSize;
        bool hexagonal = _cachedBoardShape == BoardShape.Hexagon;
        float width = (_board.Width + (hexagonal ? 1f / 3f : 0f)) * cell;
        float bottom = GetLocalPos(new GridPos(0, 0)).y - cell * 0.5f;
        int highestColumn = Mathf.Min(1, _board.Width - 1);
        float top = GetLocalPos(new GridPos(highestColumn, _board.Height - 1)).y + cell * 0.5f;
        float height = top - bottom;
        float pixelsPerUnit = Mathf.Min(pixels.width / width, pixels.height / height);
        Vector2 size = new Vector2(width, height) * pixelsPerUnit;
        float y = alignTop ? pixels.yMax - size.y : pixels.yMin;
        Rect boardPixels = new Rect(pixels.center.x - size.x * 0.5f, y, size.x, size.y);

        float worldScale = pixelsPerUnit * camera.orthographicSize * 2f / camera.pixelHeight;
        Transform parent = transform.parent;
        float parentScale = parent == null ? 1f : parent.lossyScale.x;
        transform.localScale = Vector3.one * (worldScale / parentScale);
        float depth = camera.WorldToScreenPoint(transform.position).z;
        Vector2 center = boardPixels.center;
        Vector3 worldCenter = camera.ScreenToWorldPoint(new Vector3(center.x, center.y, depth));
        transform.position = worldCenter - transform.TransformVector(Vector3.up * ((top + bottom) * 0.5f));
        return boardPixels;
    }

    /// <summary>보드마다 독립된 마스크를 사용한다. 중간 생성기는 낙하 중에만 <paramref name="topRow"/> 위쪽 칸을 가린다.</summary>
    private Transform GetBlockLayer(int topRow)
    {
        topRow = Mathf.Min(topRow, _board.Height - 1);
        if (_blockLayers.TryGetValue(topRow, out Transform layer))
        {
            return layer;
        }

        layer = new GameObject($"BlocksThroughRow_{topRow}").transform;
        layer.SetParent(blockRoot, false);
        SortingGroup group = layer.gameObject.AddComponent<SortingGroup>();
        group.sortingLayerName = "Ingame";
        group.sortingOrder = 10;
        _blockLayers.Add(topRow, layer);

        bool hex = Shape == BoardShape.Hexagon;
        Vector2 span = new Vector2(_board.Width + (hex ? 1f / 3f : 0f), topRow + 1 + (hex ? 0.5f : 0f));
        Vector2 origin = (Vector2)GetLocalPos(new GridPos(0, 0)) / cellSize - new Vector2(hex ? 2f / 3f : 0.5f, 0.5f);
        Vector2[] corners = hex ? HexCorners : SquareCorners;
        List<Vector2> vertices = new List<Vector2>();
        List<ushort> triangles = new List<ushort>();
        foreach (KeyValuePair<GridPos, PuzzleCell> entry in _board.Cells)
        {
            GridPos pos = entry.Key;
            if (pos.X < 0 || pos.X >= _board.Width || pos.Y < 0 || pos.Y > topRow || entry.Value.CellType == CellType.Close)
            {
                continue;
            }
            // 스프라이트의 16비트 인덱스 범위 안에서 여러 칸을 한 번에 그린다.
            if (vertices.Count + corners.Length > ushort.MaxValue)
            {
                AddBlockMask(layer, origin, span, vertices, triangles);
                vertices.Clear();
                triangles.Clear();
            }
            int first = vertices.Count;
            Vector2 center = (Vector2)GetLocalPos(pos) / cellSize - origin;
            foreach (Vector2 corner in corners)
            {
                Vector2 point = (center + corner) / span;
                vertices.Add(new Vector2(Mathf.Clamp01(point.x), Mathf.Clamp01(point.y)));
            }
            for (int i = 2; i < corners.Length; i++)
            {
                triangles.Add((ushort)first);
                triangles.Add((ushort)(first + i - 1));
                triangles.Add((ushort)(first + i));
            }
        }
        if (vertices.Count > 0)
        {
            AddBlockMask(layer, origin, span, vertices, triangles);
        }
        return layer;
    }

    private static readonly Vector2[] SquareCorners =
    {
        new Vector2(-0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, -0.5f), new Vector2(-0.5f, -0.5f)
    };
    private static readonly Vector2[] HexCorners =
    {
        new Vector2(-1f / 3f, 0.5f), new Vector2(1f / 3f, 0.5f), new Vector2(2f / 3f, 0f),
        new Vector2(1f / 3f, -0.5f), new Vector2(-1f / 3f, -0.5f), new Vector2(-2f / 3f, 0f)
    };

    /// <summary><paramref name="layer"/> 아래 <paramref name="origin"/>부터 <paramref name="span"/> 칸 크기로
    /// 정규화한 <paramref name="vertices"/>와 <paramref name="triangles"/>의 영역만 블럭을 표시한다.</summary>
    private void AddBlockMask(Transform layer, Vector2 origin, Vector2 span, List<Vector2> vertices, List<ushort> triangles)
    {
        Sprite sprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 1f, 1f), Vector2.zero, 1f, 0, SpriteMeshType.FullRect);
        sprite.OverrideGeometry(vertices.ToArray(), triangles.ToArray());
        _maskSprites.Add(sprite);
        GameObject mask = new GameObject("BlockMask");
        mask.transform.SetParent(layer, false);
        mask.transform.localPosition = origin * cellSize;
        mask.transform.localScale = new Vector3(span.x * cellSize, span.y * cellSize, 1f);
        mask.AddComponent<SpriteMask>().sprite = sprite;
    }

    /// <summary>다른 맵을 그리거나 씬이 닫힐 때 이전 마스크와 직접 만든 스프라이트를 해제한다.</summary>
    private void ClearBlockMasks()
    {
        foreach (Transform layer in _blockLayers.Values)
        {
            if (layer != null)
            {
                layer.gameObject.SetActive(false);
                Destroy(layer.gameObject);
            }
        }
        _blockLayers.Clear();
        foreach (Sprite sprite in _maskSprites)
        {
            Destroy(sprite);
        }
        _maskSprites.Clear();
        _visibleBlocks = null;
    }

    /// <summary> 기존 셀과 블럭 뷰를 반환하고 보드 표시 상태를 비웁니다. </summary>
    private void ClearBoard()
    {
        // 이전 맵의 낙하가 새 맵의 마스크로 블럭을 옮기지 않게 한다.
        StopAllCoroutines();
        DOTween.Kill(this);
        _batchActions.Clear();
        _batchViews.Clear();
        foreach (PuzzleCellView view in _cellViews.Values)
        {
            if (view != null)
            {
                PoolManager.Instance.Release(view.gameObject);
            }
        }

        foreach (PuzzleBlockView view in _blockViews.Values)
        {
            if (view != null)
            {
                PoolManager.Instance.Release(view.gameObject);
            }
        }

        _cellViews.Clear();
        _blockViews.Clear();
        ClearBlockMasks();
        _changedBlocks.Clear();

        while (_actionQueue.Count > 0)
        {
            ReleaseActionGroupList(_actionQueue.Dequeue());
        }

        _isAnimating = false;
        _previousLinkPath.Clear();
        HideAllLinkPointMarkers();
        ClearFeedback();

        if (_lineRenderer != null)
        {
            _lineRenderer.positionCount = 0;
        }
    }

    /// <summary> 지정 좌표에 셀 뷰를 생성하고 초기화합니다. </summary>
    /// <param name="gridPos">뷰를 배치할 격자 좌표</param>
    /// <param name="cellData">표시할 셀 데이터</param>
    private void CreateCellView(GridPos gridPos, PuzzleCell cellData)
    {
        if (_cellPrefabObj == null)
        {
            return;
        }

        GameObject cellObj = PoolManager.Instance.Get(_cellPrefabObj, cellRoot);
        cellObj.transform.localPosition = GetLocalPos(gridPos);
        cellObj.name = $"Cell_{gridPos.X}_{gridPos.Y}";

        PuzzleCellView cellView = cellObj.GetComponent<PuzzleCellView>();
        cellView.Initialize(cellData, this);
        _cellViews[gridPos] = cellView;
    }

    /// <summary> 지정 좌표에 블럭 뷰를 생성하고 초기화합니다. </summary>
    /// <param name="gridPos">뷰를 배치할 격자 좌표</param>
    /// <param name="blockData">표시할 블럭 데이터</param>
    private void CreateBlockView(GridPos gridPos, Block blockData)
    {
        if (_blockPrefabObj == null)
        {
            return;
        }

        GameObject blockObj = PoolManager.Instance.Get(_blockPrefabObj, _visibleBlocks);
        blockObj.transform.localPosition = GetLocalPos(gridPos);
        blockObj.name = $"Block_{gridPos.X}_{gridPos.Y}";

        PuzzleBlockView blockView = blockObj.GetComponent<PuzzleBlockView>();
        if (blockView != null)
        {
            blockView.Initialize(blockData, gridPos, this);
            _blockViews[gridPos] = blockView;
        }
    }

    /// <summary> 블럭 상태와 링크 경로를 갱신하고 모델의 연출 액션을 수집합니다. </summary>
    private void Update()
    {
        if (_presentationPaused || _board == null)
        {
            return;
        }

        UpdateLineRenderer();

        foreach (PuzzleBlockView view in _changedBlocks)
        {
            if (view != null && view.isActiveAndEnabled && view.BoardView == this)
            {
                view.UpdateStateVisual();
            }
        }
        _changedBlocks.Clear();

        _board.SwapActions(ref _frameActions);
        if (_frameActions.Count > 0)
        {
            // 연출 그룹에는 값을 복사하므로 다음 프레임에 원본 버퍼를 다시 넘길 수 있다.
            GroupActionsByFrameAndOrder(_frameActions);
        }

        if (!_isAnimating && _actionQueue.Count > 0)
        {
            StartCoroutine(ProcessActionQueue());
        }
    }

    /// <summary> 링크의 전체 좌표를 비교하고 변경된 경로를 별도 버퍼에 복사합니다. </summary>
    /// <param name="path">현재 모델의 읽기 전용 링크 경로</param>
    /// <returns>화면에 반영할 경로가 변경되었으면 참</returns>
    private bool CacheLinkPathIfChanged(IReadOnlyList<GridPos> path)
    {
        bool changed = path.Count != _previousLinkPath.Count;
        for (int i = 0; !changed && i < path.Count; i++)
        {
            if (path[i] != _previousLinkPath[i])
            {
                changed = true;
            }
        }
        if (!changed)
        {
            return false;
        }

        _previousLinkPath.Clear();
        for (int i = 0; i < path.Count; i++)
        {
            _previousLinkPath.Add(path[i]);
        }
        return true;
    }

    /// <summary> 변경된 링크 경로를 선과 포인트 마커에 반영합니다. </summary>
    private void UpdateLineRenderer()
    {
        if (_lineRenderer == null)
        {
            return;
        }

        if (_board is LinkPuzzleBoard linkBoard)
        {
            IReadOnlyList<GridPos> path = linkBoard.GetCurrentLinkPath();
            if (path != null && path.Count > 0)
            {
                bool wasReady = _previousLinkPath.Count >= LinkPuzzleBoard.MinimumLinkLength;
                bool hasNewSegment = HasNewTipSegment(_previousLinkPath, path);
                // 길이와 끝점이 같아도 중간 경로가 달라졌으면 다시 그립니다.
                if (!CacheLinkPathIfChanged(path))
                {
                    return;
                }

                // LineRenderer는 최소 2개 포인트가 필요하므로,
                // 포인트가 1개일 때는 같은 위치에 2개를 찍어 점으로 표시
                int pointCount = Mathf.Max(path.Count, 2);
                _lineRenderer.positionCount = pointCount;

                for (int i = 0; i < path.Count; i++)
                {
                    Vector3 localPos = GetLocalPos(path[i]);
                    localPos.z = -1f;
                    Vector3 worldPos = this.transform.TransformPoint(localPos);
                    _lineRenderer.SetPosition(i, worldPos);
                }

                // 포인트가 1개인 경우 두 번째 포인트를 동일 위치에 배치
                if (path.Count == 1)
                {
                    _lineRenderer.SetPosition(1, _lineRenderer.GetPosition(0));
                }

                // 각 연결 지점에 포인트 마커 표시
                UpdateLinkPointMarkers(path);
                bool isReady = path.Count >= LinkPuzzleBoard.MinimumLinkLength;
                _lineRenderer.startColor = isReady ? _readyTrailColor : _linkTrailColor;
                AnimateLinkTip(path, hasNewSegment);
                float width = isReady ? 0.15f : 0.1f;
                float worldWidth = cellSize * Mathf.Abs(transform.lossyScale.x) * width;
                _lineRenderer.startWidth = worldWidth;
                _lineRenderer.endWidth = worldWidth;
                if (!wasReady && isReady)
                {
                    PlayLinkRing(path[LinkPuzzleBoard.MinimumLinkLength - 1]);
                }
                else if (!isReady)
                {
                    HideLinkRing();
                }
            }
            else
            {
                if (_previousLinkPath.Count != 0)
                {
                    _previousLinkPath.Clear();
                    _lineRenderer.positionCount = 0;
                    HideAllLinkPointMarkers();
                    HideLinkRing();
                }
            }
        }
        else
        {
            if (_previousLinkPath.Count != 0)
            {
                _previousLinkPath.Clear();
                _lineRenderer.positionCount = 0;
                HideAllLinkPointMarkers();
                HideLinkRing();
            }
        }
    }

    /// <summary> 링크가 처음 성립한 <paramref name="pos"/>에서 원을 한 번 펼칩니다.</summary>
    private void PlayLinkRing(GridPos pos)
    {
        if (_linkRing == null)
        {
            _linkRing = CreateRing("LinkReadyRing", 102, cellSize * 0.48f);
        }
        HideLinkRing();
        _linkRing.gameObject.SetActive(true);
        _linkRing.transform.localPosition = GetLocalPos(pos);
        _linkRing.transform.localScale = Vector3.one * 0.3f;
        _linkRing.widthMultiplier = cellSize * 0.035f;
        _linkRing.transform.DOScale(1f, 0.18f).SetId(this).SetEase(Ease.OutQuad)
            .OnComplete(() => _linkRing.gameObject.SetActive(false));
    }

    /// <summary> 진행 중인 링크 성립 표시를 즉시 숨깁니다.</summary>
    private void HideLinkRing()
    {
        if (_linkRing != null)
        {
            _linkRing.transform.DOKill();
            _linkRing.gameObject.SetActive(false);
        }
    }

    /// <summary> 주어진 이름과 정렬 순서로 보드의 로컬 좌표에 지정한 반경의 원을 만듭니다. </summary>
    private LineRenderer CreateRing(string objectName, int sortingOrder, float radius)
    {
        LineRenderer ring = CreateLoop(objectName, sortingOrder);
        ring.positionCount = 32;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float angle = 2f * Mathf.PI * i / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(angle), Mathf.Sin(angle)) * radius);
        }
        return ring;
    }

    /// <summary><paramref name="objectName"/>의 닫힌 선을 보드의 <paramref name="sortingOrder"/> 순서에 만듭니다.</summary>
    private LineRenderer CreateLoop(string objectName, int sortingOrder)
    {
        GameObject obj = new GameObject(objectName);
        obj.transform.SetParent(transform, false);
        LineRenderer line = obj.AddComponent<LineRenderer>();
        line.sharedMaterial = _lineMaterial;
        line.useWorldSpace = false;
        line.loop = true;
        line.sortingLayerName = "Ingame";
        line.sortingOrder = sortingOrder;
        return line;
    }

    /// <summary><paramref name="active"/>인 동안 보드 외곽에 금빛 테두리를 표시합니다.</summary>
    public void SetPivotBorderVisible(bool active)
    {
        PivotPulse = 0f;
        if (!active)
        {
            if (_pivotBorder != null)
            {
                _pivotBorder.enabled = false;
                _pivotGlow.enabled = false;
            }
            return;
        }
        if (!isActiveAndEnabled || _board == null || _lineMaterial == null)
        {
            return;
        }
        if (_pivotBorder == null)
        {
            _pivotGlow = CreateOutline("PivotGlow", 95, new Color(1f, 0.55f, 0.06f, 0.42f));
            _pivotBorder = CreateOutline("PivotBorder", 96, new Color(1f, 0.91f, 0.55f));
        }
        if (!_pivotBorder.enabled)
        {
            BuildPivotOutline(out _);
            _pivotBorder.positionCount = _pivotOutlinePoints.Count;
            _pivotGlow.positionCount = _pivotOutlinePoints.Count;
            for (int i = 0; i < _pivotOutlinePoints.Count; i++)
            {
                _pivotBorder.SetPosition(i, _pivotOutlinePoints[i]);
                _pivotGlow.SetPosition(i, _pivotOutlinePoints[i]);
            }
            _pivotBorder.widthMultiplier = cellSize * 0.045f;
            _pivotBorder.enabled = true;
            _pivotGlow.enabled = true;
        }
        PivotPulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 4f);
        _pivotGlow.widthMultiplier = cellSize * Mathf.Lerp(0.12f, 0.20f, PivotPulse);
    }

    /// <summary>피벗과 젤리 팝이 공유할 외곽 꼭짓점을 시계 방향으로 모으고 윗변의 선분 수를 <paramref name="topEdges"/>에 반환한다.</summary>
    internal IReadOnlyList<Vector3> BuildPivotOutline(out int topEdges)
    {
        _pivotOutlinePoints.Clear();
        int lastX = _board.Width - 1;
        int lastY = _board.Height - 1;
        if (_cachedBoardShape != BoardShape.Hexagon)
        {
            float margin = cellSize * 0.55f;
            Vector3 low = GetLocalPos(new GridPos(0, 0)) - new Vector3(margin, margin);
            Vector3 high = GetLocalPos(new GridPos(lastX, lastY)) + new Vector3(margin, margin);
            _pivotOutlinePoints.Add(low);
            _pivotOutlinePoints.Add(new Vector3(low.x, high.y));
            _pivotOutlinePoints.Add(high);
            _pivotOutlinePoints.Add(new Vector3(high.x, low.y));
            topEdges = 1;
            return _pivotOutlinePoints;
        }

        // 평평한 윗변의 반폭은 열 간격의 1/3이고, 좌우 끝 꼭짓점까지는 2/3입니다.
        Vector3 upperLeft = new Vector3(-cellSize / 3f, cellSize / 2f);
        Vector3 upperRight = new Vector3(cellSize / 3f, cellSize / 2f);
        Vector3 tip = Vector3.right * (2f * cellSize / 3f);
        for (int x = 0; x <= lastX; x++)
        {
            Vector3 center = GetLocalPos(new GridPos(x, lastY));
            _pivotOutlinePoints.Add(center + upperLeft);
            _pivotOutlinePoints.Add(center + upperRight);
        }
        topEdges = _pivotOutlinePoints.Count - 1;
        for (int y = lastY; y >= 0; y--)
        {
            Vector3 center = GetLocalPos(new GridPos(lastX, y));
            _pivotOutlinePoints.Add(center + tip);
            if (y > 0)
            {
                _pivotOutlinePoints.Add(center - upperLeft);
            }
        }
        for (int x = lastX; x >= 0; x--)
        {
            Vector3 center = GetLocalPos(new GridPos(x, 0));
            _pivotOutlinePoints.Add(center - upperLeft);
            _pivotOutlinePoints.Add(center - upperRight);
        }
        for (int y = 0; y <= lastY; y++)
        {
            Vector3 center = GetLocalPos(new GridPos(0, y));
            _pivotOutlinePoints.Add(center - tip);
            if (y < lastY)
            {
                _pivotOutlinePoints.Add(center + upperLeft);
            }
        }
        return _pivotOutlinePoints;
    }

    /// <summary><paramref name="objectName"/>의 외곽선을 <paramref name="sortingOrder"/> 순서에 만들고 <paramref name="color"/>로 칠합니다.</summary>
    private LineRenderer CreateOutline(string objectName, int sortingOrder, Color color)
    {
        LineRenderer outline = CreateLoop(objectName, sortingOrder);
        outline.positionCount = 4;
        outline.numCornerVertices = 5;
        outline.startColor = color;
        outline.endColor = color;
        outline.enabled = false;
        return outline;
    }

    /// <summary> 파괴 액션에 담긴 폭탄마다 해당 좌표에서 판정 반경까지 충격파를 펼칩니다. </summary>
    private void PlayBombWaves(BoardViewAction action)
    {
        if (action.blockData == null || !action.blockData.HasGimmicks)
        {
            return;
        }
        foreach (IGimmick gimmick in action.blockData.Gimmicks)
        {
            if (gimmick is BombGimmick bomb)
            {
                LineRenderer wave = GetBombWave();
                wave.gameObject.SetActive(true);
                wave.transform.localPosition = GetLocalPos(action.position);
                wave.transform.localScale = Vector3.one * 0.12f;
                wave.widthMultiplier = cellSize * 0.045f / bomb.Radius;
                wave.transform.DOScale((float)bomb.Radius, 0.24f).SetId(this).SetEase(Ease.OutQuad)
                    .OnComplete(() => wave.gameObject.SetActive(false));
            }
        }
    }

    /// <summary> 쉬고 있는 충격파를 재사용하고, 연쇄 폭발로 모두 사용 중이면 하나를 추가합니다. </summary>
    private LineRenderer GetBombWave()
    {
        foreach (LineRenderer wave in _bombWaves)
        {
            if (!wave.gameObject.activeSelf)
            {
                return wave;
            }
        }
        LineRenderer created = CreateRing("BombShockwave", 21, cellSize);
        Color orange = new Color(1f, 0.62f, 0.18f, 0.85f);
        created.startColor = orange;
        created.endColor = orange;
        _bombWaves.Add(created);
        return created;
    }

    /// <summary> 파괴되는 <paramref name="block"/>의 스프라이트를 작은 파편 세 개로 흩뿌립니다.</summary>
    private void PlayMatchFragments(PuzzleBlockView block)
    {
        SpriteRenderer source = block.SpriteRenderer;
        if (source == null || source.sprite == null)
        {
            return;
        }
        Vector3 origin = transform.InverseTransformPoint(source.bounds.center);
        for (int i = 0; i < 3; i++)
        {
            SpriteRenderer fragment = GetFreeFragment();
            if (fragment == null)
            {
                return;
            }
            fragment.sprite = source.sprite;
            fragment.gameObject.SetActive(true);
            float angle = (90f + 120f * i) * Mathf.Deg2Rad;
            Vector3 direction = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle));
            float scale = cellSize * 0.17f / source.sprite.bounds.size.x;
            fragment.transform.localPosition = origin;
            fragment.transform.localScale = Vector3.one * scale;
            fragment.transform.DOScale(0f, 0.19f).SetId(this).SetEase(Ease.InQuad);
            fragment.transform.DOLocalMove(origin + direction * cellSize * 0.48f, 0.19f).SetId(this)
                .SetEase(Ease.OutQuad).OnComplete(() => fragment.gameObject.SetActive(false));
        }
    }

    /// <summary> 보드의 동시 표시 상한 안에서 재사용할 파편을 가져옵니다.</summary>
    private SpriteRenderer GetFreeFragment()
    {
        foreach (SpriteRenderer fragment in _matchFragments)
        {
            if (!fragment.gameObject.activeSelf)
            {
                return fragment;
            }
        }
        if (_matchFragments.Count >= MaxMatchFragments)
        {
            return null;
        }
        GameObject obj = new GameObject("MatchFragment");
        obj.transform.SetParent(transform, false);
        SpriteRenderer renderer = obj.AddComponent<SpriteRenderer>();
        renderer.sortingLayerName = "Ingame";
        renderer.sortingOrder = 20;
        _matchFragments.Add(renderer);
        return renderer;
    }

    /// <summary> 보드를 비우거나 종료할 때 파편과 링크 표시의 트윈을 정리합니다.</summary>
    private void ClearFeedback()
    {
        SetPivotBorderVisible(false);
        HideLinkRing();
        foreach (LineRenderer wave in _bombWaves)
        {
            wave.transform.DOKill();
            wave.gameObject.SetActive(false);
        }
        foreach (SpriteRenderer fragment in _matchFragments)
        {
            if (fragment != null)
            {
                fragment.transform.DOKill();
                fragment.sprite = null;
                fragment.gameObject.SetActive(false);
            }
        }
    }

    /// <summary> 현재 경로의 지점을 표시하고 이전 끝점의 이동과 크기를 초기화합니다. </summary>
    private void UpdateLinkPointMarkers(IReadOnlyList<GridPos> path)
    {
        StopLinkTipAnimation();
        // 필요한 만큼 마커 오브젝트 확보
        while (_linkPointMarkers.Count < path.Count)
        {
            GameObject marker = new GameObject("LinkPoint");
            marker.transform.SetParent(transform, false);

            SpriteRenderer sr = marker.AddComponent<SpriteRenderer>();
            sr.sprite = _circleSprite;
            sr.sortingLayerName = "Ingame";
            sr.sortingOrder = 101;
            sr.color = Color.white;

            marker.SetActive(false);
            _linkPointMarkers.Add(marker);
        }

        // 경로에 맞춰 마커 위치, 색상 지정 및 활성화
        for (int i = 0; i < path.Count; i++)
        {
            GameObject marker = _linkPointMarkers[i];
            Vector3 localPos = GetLocalPos(path[i]);
            localPos.z = -2f;
            marker.transform.localPosition = localPos;
            marker.transform.localScale = Vector3.one * GetLinkMarkerScale(0.19f);

            marker.SetActive(true);
        }

        // 남는 마커는 비활성화
        for (int i = path.Count; i < _linkPointMarkers.Count; i++)
        {
            _linkPointMarkers[i].SetActive(false);
        }
    }

    /// <summary> 셀 너비에 대한 마커 지름 비율을 스프라이트 배율로 바꿉니다. </summary>
    private float GetLinkMarkerScale(float diameterRatio) => cellSize * diameterRatio / _circleSprite.bounds.size.x;

    /// <summary> 이전 경로와 현재 경로의 마지막 선분을 비교해 같은 프레임에 되짚고 새로 이은 경우도 찾습니다. </summary>
    private static bool HasNewTipSegment(IReadOnlyList<GridPos> previous, IReadOnlyList<GridPos> current)
    {
        int last = current.Count - 1;
        if (last < 1)
        {
            return false;
        }
        if (last >= previous.Count)
        {
            return true;
        }
        return current[last] != previous[last] || current[last - 1] != previous[last - 1];
    }

    /// <summary> 경로의 끝점을 강조하고 새 선분이 생겼을 때 그 구간을 따라 빛이 이동하게 합니다. </summary>
    private void AnimateLinkTip(IReadOnlyList<GridPos> path, bool hasNewSegment)
    {
        int last = path.Count - 1;
        Transform tip = _linkPointMarkers[last].transform;
        float restingScale = GetLinkMarkerScale(0.31f);
        tip.localScale = Vector3.one * restingScale;
        if (!hasNewSegment)
        {
            return;
        }

        Vector3 destination = tip.localPosition;
        tip.localPosition = _linkPointMarkers[last - 1].transform.localPosition;
        UpdateTipLine();
        _linkTipTravel = tip.DOLocalMove(destination, 0.07f).SetId(this).SetRecyclable(false).SetEase(Ease.OutQuad).OnUpdate(UpdateTipLine);
        tip.localScale = Vector3.one * GetLinkMarkerScale(0.43f);
        _linkTipPulse = tip.DOScale(restingScale, 0.14f).SetId(this).SetRecyclable(false).SetEase(Ease.OutQuad);

        /// <summary> 마지막 선분이 이동 중인 끝점 마커에 닿도록 갱신합니다. </summary>
        void UpdateTipLine()
        {
            Vector3 point = tip.localPosition;
            point.z = -1f;
            _lineRenderer.SetPosition(last, transform.TransformPoint(point));
        }
    }

    /// <summary> 드래그 경로가 바뀌거나 닫힐 때 이전 끝점 연출을 멈춥니다. </summary>
    private void StopLinkTipAnimation()
    {
        if (_linkTipTravel != null)
        {
            _linkTipTravel.Kill();
            _linkTipTravel = null;
        }
        if (_linkTipPulse != null)
        {
            _linkTipPulse.Kill();
            _linkTipPulse = null;
        }
    }

    /// <summary> 드래그 끝점 연출을 중단하고 모든 포인트 마커를 숨깁니다. </summary>
    private void HideAllLinkPointMarkers()
    {
        StopLinkTipAnimation();
        for (int i = 0; i < _linkPointMarkers.Count; i++)
        {
            _linkPointMarkers[i].SetActive(false);
        }
    }

    /// <summary>
    /// 뷰 액션 리스트를 (frame, orderIndex) 기준으로 그룹화하여 큐에 넣습니다.
    /// LINQ GroupBy/OrderBy 대신 수동 정렬/그룹화로 GC 할당을 방지합니다.
    /// </summary>
    /// <param name="actions">그룹화할 뷰 액션 리스트 (정렬 완료 상태)</param>
    private void GroupActionsByFrameAndOrder(IReadOnlyList<BoardViewAction> actions)
    {
        // SwapActions()에서 이미 frame → orderIndex 순으로 정렬되어 반환됨
        List<BoardViewAction> currentGroup = GetActionGroupList();
        uint prevFrame = actions[0].frame;
        uint prevOrder = actions[0].orderIndex;

        for (int i = 0; i < actions.Count; i++)
        {
            BoardViewAction action = actions[i];
            if (action.frame != prevFrame || action.orderIndex != prevOrder)
            {
                _actionQueue.Enqueue(currentGroup);
                currentGroup = GetActionGroupList();
                prevFrame = action.frame;
                prevOrder = action.orderIndex;
            }
            currentGroup.Add(action);
        }

        if (currentGroup.Count > 0)
        {
            _actionQueue.Enqueue(currentGroup);
        }
    }

    /// <summary>
    /// 액션 그룹 리스트를 풀에서 가져옵니다.
    /// </summary>
    private List<BoardViewAction> GetActionGroupList()
    {
        if (_actionGroupPool.Count > 0)
        {
            return _actionGroupPool.Pop();
        }

        return new List<BoardViewAction>();
    }

    /// <summary>
    /// 사용이 끝난 액션 그룹 리스트를 비우고 재사용 풀에 반환합니다.
    /// </summary>
    /// <param name="group">반환할 액션 그룹 리스트</param>
    private void ReleaseActionGroupList(List<BoardViewAction> group)
    {
        if (group == null)
        {
            return;
        }

        group.Clear();
        _actionGroupPool.Push(group);
    }

    /// <summary> ProcessActionQueue 내부에서 이동 액션을 재사용하는 임시 리스트 </summary>
    private readonly List<BoardViewAction> _tempMovementActions = new List<BoardViewAction>();

    /// <summary> ProcessActionQueue 내부에서 기타 액션을 재사용하는 임시 리스트 </summary>
    private readonly List<BoardViewAction> _tempOtherActions = new List<BoardViewAction>();

    /// <summary> 연출 액션 그룹을 순서대로 재생하고 완료를 기다립니다. </summary>
    private IEnumerator ProcessActionQueue()
    {
        _isAnimating = true;

        while (_actionQueue.Count > 0)
        {
            // 이전 그룹의 대기 시간이 정지 중에 끝나도 다음 그룹을 꺼내지 않는다.
            while (_presentationPaused)
            {
                yield return null;
            }
            List<BoardViewAction> actionGroup = _actionQueue.Dequeue();

            // LINQ 대신 수동 분류로 GC 할당 방지
            _tempMovementActions.Clear();
            _tempOtherActions.Clear();
            for (int i = 0; i < actionGroup.Count; i++)
            {
                BoardViewAction action = actionGroup[i];
                if (action.type == ViewType.Move || action.type == ViewType.Fall || action.type == ViewType.CreateAndFall)
                {
                    _tempMovementActions.Add(action);
                }
                else
                {
                    _tempOtherActions.Add(action);
                }
            }

            if (_tempMovementActions.Count > 0)
            {
                yield return StartCoroutine(ExecuteBatchMovement(_tempMovementActions));
                while (_presentationPaused)
                {
                    yield return null;
                }
            }

            if (_tempOtherActions.Count > 0)
            {
                int completedCount = 0;
                int totalCount = _tempOtherActions.Count;
                TweenCallback onComplete = () => completedCount++;

                for (int i = 0; i < _tempOtherActions.Count; i++)
                {
                    ExecuteSingleAction(_tempOtherActions[i], onComplete);
                }

                if (Jelly != null && Jelly.isActiveAndEnabled)
                {
                    Jelly.EndGroup();
                }
                while (completedCount < totalCount)
                {
                    yield return null;
                }
            }

            ReleaseActionGroupList(actionGroup);
            yield return _actionGroupDelay;
        }

        _isAnimating = false;
    }

    /// <summary> ExecuteBatchMovement 내부에서 액션-뷰 매핑을 재사용하는 임시 리스트 (Dictionary 할당 방지) </summary>
    private readonly List<BoardViewAction> _batchActions = new List<BoardViewAction>();
    private readonly List<PuzzleBlockView> _batchViews = new List<PuzzleBlockView>();

    /// <summary> 기존 블럭 이동을 먼저 확보한 뒤 생성 낙하를 준비하고 함께 재생합니다. </summary>
    /// <param name="moveActions">함께 재생할 이동 및 낙하 액션 목록</param>
    private System.Collections.IEnumerator ExecuteBatchMovement(List<BoardViewAction> moveActions)
    {
        int completedCount = 0;
        int totalCount = moveActions.Count;

        _batchActions.Clear();
        _batchViews.Clear();

        // Move/Fall을 먼저 처리하여 기존 뷰를 _blockViews에서 제거한 뒤,
        // CreateAndFall을 처리해야 HandleImmediateDestroy가 이동 예정 블럭을 파괴하지 않음
        for (int i = 0; i < moveActions.Count; i++)
        {
            BoardViewAction action = moveActions[i];
            if (action.type == ViewType.Move || action.type == ViewType.Fall)
            {
                if (_blockViews.TryGetValue(action.position, out PuzzleBlockView view))
                {
                    _batchActions.Add(action);
                    _batchViews.Add(view);
                    _blockViews.Remove(action.position);
                }
            }
        }

        int firstSpawn = _batchViews.Count;
        for (int i = 0; i < moveActions.Count; i++)
        {
            BoardViewAction action = moveActions[i];
            if (action.type == ViewType.CreateAndFall)
            {
                if (action.blockData != null && _blockPrefabObj != null)
                {
                    if (_blockViews.ContainsKey(action.targetPosition))
                    {
                        HandleImmediateDestroy(action.targetPosition);
                    }

                    Transform layer = GetBlockLayer(action.position.Y);
                    GameObject blockObj = PoolManager.Instance.Get(_blockPrefabObj, layer);
                    // 생성기 위에 원래 크기 그대로 줄을 세운다. 표시 범위는 낙하 경로와 독립적이다.
                    Vector3 offset = Vector3.up * (cellSize * (1 + action.spawnIndex));
                    blockObj.transform.localPosition = GetLocalPos(action.position) + offset;
                    blockObj.name = $"Block_{action.targetPosition.X}_{action.targetPosition.Y}";

                    PuzzleBlockView bView = blockObj.GetComponent<PuzzleBlockView>();
                    if (bView != null)
                    {
                        bView.Initialize(action.blockData, action.position, this);
                        _batchActions.Add(action);
                        _batchViews.Add(bView);
                    }
                }
            }
        }

        TweenCallback onComplete = () => completedCount++;
        for (int i = 0; i < _batchActions.Count; i++)
        {
            BoardViewAction action = _batchActions[i];
            PuzzleBlockView view = _batchViews[i];
            GridPos to = action.targetPosition;

            _blockViews[to] = view;

            Vector3 targetPos = GetLocalPos(to);
            view.PlayMovement(action.type, to, targetPos, onComplete);
        }

        int processedCount = _batchActions.Count;
        if (processedCount < totalCount)
        {
            completedCount += (totalCount - processedCount);
        }

        while (completedCount < totalCount)
        {
            yield return null;
        }

        // 착지 후에는 위쪽 구간으로 교환되더라도 보드 전체의 마스크를 따른다.
        if (_blockLayers.Count == 1)
        {
            yield break;
        }
        for (int i = firstSpawn; i < _batchViews.Count; i++)
        {
            PuzzleBlockView view = _batchViews[i];
            if (view.transform.parent != _visibleBlocks)
            {
                view.transform.SetParent(_visibleBlocks, false);
            }
        }
    }

    /// <summary> 단일 연출 액션을 실행하고 완료 콜백을 전달합니다. </summary>
    /// <param name="action">실행할 연출 액션</param>
    /// <param name="onComplete">연출 완료 시 호출할 콜백</param>
    private void ExecuteSingleAction(BoardViewAction action, TweenCallback onComplete)
    {
        if (action.type == ViewType.Destroy)
        {
            PlayBombWaves(action);
            if (_blockViews.TryGetValue(action.position, out PuzzleBlockView view))
            {
                _blockViews.Remove(action.position);
                if (Jelly != null)
                {
                    if (Jelly.isActiveAndEnabled)
                    {
                        Jelly.Pop(action);
                    }
                }
                else
                {
                    PlayMatchFragments(view);
                }
                view.PlayDestroyAnimation(onComplete);
                return;
            }
        }
        else if (action.type == ViewType.Create && action.blockData != null && _blockPrefabObj != null)
        {
            HandleImmediateDestroy(action.position);
            GameObject blockObj = PoolManager.Instance.Get(_blockPrefabObj, _visibleBlocks);
            blockObj.transform.localPosition = GetLocalPos(action.position);
            blockObj.name = $"Block_{action.position.X}_{action.position.Y}";
            if (blockObj.TryGetComponent(out PuzzleBlockView view))
            {
                view.Initialize(action.blockData, action.position, this);
                _blockViews[action.position] = view;
                view.PlayCreateAnimation(onComplete);
                return;
            }
            PoolManager.Instance.Release(blockObj);
        }
        onComplete.Invoke();
    }

    /// <summary> 지정 좌표의 블럭 뷰를 즉시 제거하고 풀에 반환합니다. </summary>
    /// <param name="pos">대상 격자 좌표</param>
    private void HandleImmediateDestroy(GridPos pos)
    {
        if (_blockViews.TryGetValue(pos, out PuzzleBlockView view))
        {
            _blockViews.Remove(pos);
            if (view != null && view.gameObject != null)
            {
                view.transform.localScale = Vector3.one;
                PoolManager.Instance.Release(view.gameObject);
            }
        }
    }

    /// <summary> 현재 모델의 블럭 배치에 맞춰 블럭 뷰를 다시 생성합니다. </summary>
    public void RefreshBlocks()
    {
        if (_board == null)
        {
            return;
        }

        foreach (PuzzleBlockView view in _blockViews.Values)
        {
            if (view != null && view.gameObject != null)
            {
                PoolManager.Instance.Release(view.gameObject);
            }
        }
        _blockViews.Clear();

        foreach (KeyValuePair<GridPos, PuzzleCell> kvp in _board.Cells)
        {
            GridPos gridPos = kvp.Key;
            PuzzleCell cell = kvp.Value;
            if (cell.Block != null)
            {
                CreateBlockView(gridPos, cell.Block);
            }
        }
    }
}
