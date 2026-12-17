using UnityEngine;

/// <summary>한 전장의 원화와 두 종류의 지면, 여백 색을 하나의 주소로 읽는다.
/// 씬을 넘길 때는 선택한 ID만 유지하고 실제 원화는 해당 씬의 에셋 캐시에서 받는다.</summary>
[CreateAssetMenu(fileName = "LobbyFieldSkin", menuName = "PuzzleGame/Lobby Field Skin")]
internal sealed class LobbyFieldSkin : ScriptableObject
{
    internal const string DefaultId = "brook";
    [Tooltip("상품과 연결할 고유 ID. 주소는 LobbyFieldSkin/ID 형식으로 등록합니다.")]
    [SerializeField] private string _id;
    [Tooltip("다리와 성문, 울타리가 포함된 3:2 전장 원화")]
    [SerializeField] private Texture2D _background;
    [Tooltip("배치 모드의 4열 2행 지면 아틀라스")]
    [SerializeField] private Texture2D _terrain;
    [Tooltip("일반 로비와 배틀에서 배치한 카드 아래에 놓는 정사각형 지면")]
    [SerializeField] private Sprite _ground;
    [SerializeField, ColorUsage(false)] private Color _upperTint = Color.white;
    [SerializeField, ColorUsage(false)] private Color _lowerTint = Color.white;

    internal string Id => _id;
    internal Texture2D Background => _background;
    internal Texture2D Terrain => _terrain;
    internal Sprite Ground => _ground;
    internal Color UpperTint => _upperTint;
    internal Color LowerTint => _lowerTint;
    internal static string SelectedId { get; private set; } = DefaultId;
    private static int _request;

    /// <summary>스킨 <paramref name="id"/>를 전장 전용 주소로 바꾼다.</summary>
    internal static string Address(string id) => "LobbyFieldSkin/" + id;

    /// <summary>빈 ID와 주소 구분자 또는 하위 에셋 표기가 섞인 <paramref name="id"/>를 거부한다.</summary>
    internal static bool ValidId(string id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return false;
        }
        foreach (char letter in id)
        {
            if (!char.IsLetterOrDigit(letter) && letter != '-' && letter != '_')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>요청한 <paramref name="id"/>와 실제 에셋이 일치하고 모든 지면을 함께 교체할 수 있는지 확인한다.</summary>
    internal bool Matches(string id) => _id == id && ValidId(id) &&
        _background != null && _background.width * 2 == _background.height * 3 &&
        _terrain != null && _terrain.width == _terrain.height * 2 &&
        _ground != null && _ground.rect.width == _ground.rect.height;

    /// <summary>계정 초기화 시 이전 계정의 늦은 응답을 무시하고 기본 스킨으로 돌아간다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void ResetSelection()
    {
        _request++;
        SelectedId = DefaultId;
    }

    /// <summary>로비와 배틀의 <paramref name="batch"/>에 현재 스킨을 등록한다. 선택한 묶음이 없으면 기본 묶음으로 한 번만 재시도한다.</summary>
    internal static void Preload(AssetManager.PreloadBatch batch)
    {
        string id = SelectedId;
        batch.AddChecked<LobbyFieldSkin>(Address(id), Accept);

        /// <summary>로드한 <paramref name="skin"/>의 참조를 확인하고 대체 요청도 같은 로딩 단계에서 기다린다.</summary>
        bool Accept(LobbyFieldSkin skin)
        {
            if (skin != null && skin.Matches(id))
            {
                return true;
            }
            Debug.LogWarning($"[전장 스킨] {id}의 주소와 원화 구성을 확인하세요.");
            if (id == DefaultId)
            {
                return false;
            }
            ResetSelection();
            Preload(batch);
            return true;
        }
    }

    /// <summary>진입 전 준비한 스킨을 현재 씬의 캐시에서 읽는다.</summary>
    internal static LobbyFieldSkin Current => AssetManager.Instance.LoadAsset<LobbyFieldSkin>(Address(SelectedId));

    /// <summary>로비 <paramref name="field"/>에서 <paramref name="id"/> 묶음을 교체하고 결과를 <paramref name="completed"/>에 알린다.
    /// 새 요청이나 계정 변경이 있으면 이전 응답이 화면과 선택을 덮지 못하게 한다.</summary>
    internal static void Change(LobbyDefenseView field, string id, System.Action<bool> completed = null)
    {
        int request = ++_request;
        if (!ValidId(id) || field == null || !field.CanChangeSkin)
        {
            Finish(null);
            return;
        }
        AssetManager.Instance.LoadAssetAsync(new AssetManager.AssetArguments<LobbyFieldSkin>
        {
            address = Address(id),
            successCallback = Finish,
            failedCallback = () => Finish(null)
        });

        /// <summary>같은 로비에 남아 있을 때만 완성된 <paramref name="skin"/>을 한 번에 반영한다.</summary>
        void Finish(LobbyFieldSkin skin)
        {
            bool apply = request == _request && field != null && field.CanChangeSkin && skin != null && skin.Matches(id);
            if (apply)
            {
                field.ApplyFieldSkin(skin);
                SelectedId = id;
            }
            if (completed != null)
            {
                completed(apply);
            }
        }
    }

#if UNITY_EDITOR
    /// <summary>판매 화면을 연결하기 전에도 플레이 중인 로비에서 이 에셋의 등록 주소와 교체 결과를 확인한다.</summary>
    [ContextMenu("플레이 중인 로비에 적용")]
    private void ApplyInEditor()
    {
        if (!Application.isPlaying)
        {
            Debug.LogWarning("[전장 스킨] 로비를 실행한 뒤 적용하세요.", this);
            return;
        }
        Change(FindFirstObjectByType<LobbyDefenseView>(), _id, Report);

        /// <summary>선택한 스킨의 적용 결과 <paramref name="success"/>를 에디터에 알린다.</summary>
        void Report(bool success)
        {
            if (!success)
            {
                Debug.LogWarning($"[전장 스킨] {_id} 교체 실패. 로비 상태와 등록된 에셋을 확인하세요.", this);
            }
        }
    }
#endif
}
