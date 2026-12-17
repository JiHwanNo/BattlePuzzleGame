#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEngine.Events;
using UnityEngine.Scripting;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>로비와 배틀 UI의 필수 연결을 현재 편집 중인 씬에 영향을 주지 않고 검사한다.</summary>
internal static class UIPrefabValidation
{
    private const string Root = "Assets/Resources/Prefab/UI/";

    /// <summary>모든 프로젝트 씬과 독립적으로 생성하는 프리팹의 버튼 및 필수 참조를 검사한다.</summary>
    [MenuItem("Tools/UI/씬과 프리팹 참조 검사")]
    public static void Run()
    {
        CheckFieldSkins();
        int count = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/01_Scenes" }))
        {
            Scene preview = EditorSceneManager.OpenPreviewScene(AssetDatabase.GUIDToAssetPath(guid));
            try
            {
                foreach (GameObject root in preview.GetRootGameObjects())
                {
                    count += CheckButtons(root);
                    foreach (CameraController camera in root.GetComponentsInChildren<CameraController>(true))
                    {
                        Check(camera);
                    }
                    foreach (LobbyMain main in root.GetComponentsInChildren<LobbyMain>(true))
                    {
                        Check(main);
                        using SerializedObject scene = new SerializedObject(main);
                        Check((LobbyMainControls)scene.FindProperty("_controls").objectReferenceValue);
                        LobbyNavigation navigation = (LobbyNavigation)scene.FindProperty("_navigation").objectReferenceValue;
                        Check(navigation);
                        using SerializedObject lobby = new SerializedObject(navigation);
                        Check((InventorySortMenu)lobby.FindProperty("_sortMenu").objectReferenceValue);
                        Check((LobbyDefenseView)scene.FindProperty("_field").objectReferenceValue);
                    }
                    foreach (PuzzleGameController game in root.GetComponentsInChildren<PuzzleGameController>(true))
                    {
                        using SerializedObject scene = new SerializedObject(game);
                        if (scene.FindProperty("_platePrefab").objectReferenceValue == null)
                        {
                            throw new InvalidOperationException("게임 화면에 공용 패널 프리팹이 없습니다.");
                        }
                        Check((BattleHudView)scene.FindProperty("_hudPrefab").objectReferenceValue);
                        BattleSummonFieldView battle = (BattleSummonFieldView)scene.FindProperty("_fieldPrefab").objectReferenceValue;
                        Check(battle);
                        using SerializedObject field = new SerializedObject(battle);
                        LobbyDefenseView board = (LobbyDefenseView)field.FindProperty("_board").objectReferenceValue;
                        Check(board);
                        LobbyDefenseView original = PrefabUtility.GetCorrespondingObjectFromSource(board);
                        if (original == null || AssetDatabase.GetAssetPath(original) != Root + "Lobby/DefenseWorld.prefab" || board.enabled)
                        {
                            throw new InvalidOperationException("배틀은 로비 조작을 끈 DefenseWorld 원본을 중첩해야 합니다.");
                        }
                    }
                    foreach (ReplayController replay in root.GetComponentsInChildren<ReplayController>(true))
                    {
                        using SerializedObject scene = new SerializedObject(replay);
                        Check((BattleReplayPreview)scene.FindProperty("_previewPrefab").objectReferenceValue);
                    }
                    if (root.TryGetComponent(out Main shared))
                    {
                        using SerializedObject scene = new SerializedObject(shared);
                        Check((StartupRetry)scene.FindProperty("_retryPrefab").objectReferenceValue);
                    }
                    foreach (StageMapToolController tool in root.GetComponentsInChildren<StageMapToolController>(true))
                    {
                        using SerializedObject scene = new SerializedObject(tool);
                        UIButton block = (UIButton)scene.FindProperty("_blockButtonPrefab").objectReferenceValue;
                        count += CheckButtons(block.gameObject, true);
                    }
                }
            }
            finally
            {
                EditorSceneManager.ClosePreviewScene(preview);
            }
        }
        Check(Load<TutorialBackdrop>("TutorialBackdrop"));
        Check(Load<BattleRaiderView>("BattleRaider"));
        Check(Load<BattleHitGraphic>("BattleHit"));
        Check(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/Prefab/LobbyTurtle.prefab").GetComponent<LobbyUnitRig>());
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Resources/Prefab/LobbyRoster" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            Check(AssetDatabase.LoadAssetAtPath<GameObject>(path).GetComponent<LobbyUnitRig>());
        }
        Check(Load<RechargeView>("Lobby/Recharge"));
        Check(Load<LobbyRaiderView>("Lobby/Raider"));
        foreach (Component view in new Component[] { Load<ForestPackView>("Lobby/ForestPack"),
            Load<ForestPackCard>("Lobby/ForestPackCard"), Load<InventoryTagView>("Lobby/TagChip"),
            Load<InventorySortRow>("Lobby/InventorySortRow"), Load<InventoryCardView>("Lobby/InventoryCard"), Load<InventoryCardView>("Lobby/PlacementCard"),
            Load<StartupRetry>("StartupRetry"), Load<PopupReady>("Popup/PopupReady"), Load<PopupBattle>("Popup/PopupBattle") })
        {
            Check(view);
            count += CheckButtons(view.gameObject);
        }
        GameObject cell = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/01_Scenes/ToolPrefab/MapCell.prefab");
        count += CheckButtons(cell);
        Debug.Log($"[UI] 씬과 프리팹 참조 검사 통과, 버튼 {count}개");
    }

    /// <summary>기본 전장과 추가 스킨의 고유 ID, 등록 주소, 지면과 원화 규격을 검사한다.</summary>
    private static void CheckFieldSkins()
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        System.Collections.Generic.HashSet<string> ids = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
        foreach (string guid in AssetDatabase.FindAssets("t:LobbyFieldSkin", new[] { "Assets/04_Resources" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            LobbyFieldSkin skin = AssetDatabase.LoadAssetAtPath<LobbyFieldSkin>(path);
            if (skin == null || !skin.Matches(skin.Id) || !ids.Add(skin.Id))
            {
                throw new InvalidOperationException($"전장 스킨의 고유 ID와 배경·지면 이미지를 확인하세요. {path}");
            }
            AddressableAssetEntry entry = settings.FindAssetEntry(guid);
            string address = LobbyFieldSkin.Address(skin.Id);
            if (entry == null || entry.address != address)
            {
                throw new InvalidOperationException($"{path}의 전장 스킨 주소는 {address}여야 합니다.");
            }
        }
        if (!ids.Contains(LobbyFieldSkin.DefaultId))
        {
            throw new InvalidOperationException("기본 전장 스킨이 없습니다.");
        }
    }

    /// <summary><paramref name="root"/> 아래의 클릭은 공용 버튼 한 곳으로 전달한다. <paramref name="dynamicTarget"/>은 생성 후 대상이 정해지는 팔레트다.</summary>
    private static int CheckButtons(GameObject root, bool dynamicTarget = false)
    {
        Button[] buttons = root.GetComponentsInChildren<Button>(true);
        foreach (Button button in buttons)
        {
            Button.ButtonClickedEvent click = button.onClick;
            if (click.GetPersistentEventCount() != 1 || click.GetPersistentTarget(0) is not UIButton ui ||
                click.GetPersistentMethodName(0) != nameof(UIButton.OnClickEvent) ||
                click.GetPersistentListenerState(0) != UnityEventCallState.RuntimeOnly)
            {
                throw new InvalidOperationException($"{root.name}/{button.name} 버튼은 UIButton.OnClickEvent 한 개를 연결하세요.");
            }
            using SerializedObject source = new SerializedObject(ui);
            if (source.FindProperty("_unityButton").objectReferenceValue != button)
            {
                throw new InvalidOperationException($"{root.name}/{button.name} UIButton과 Button의 연결이 다릅니다.");
            }
            if (dynamicTarget)
            {
                continue;
            }
            UnityEngine.Object owner = source.FindProperty("_root").objectReferenceValue;
            string name = source.FindProperty("_callbackName").stringValue;
            string value = source.FindProperty("_callbackValue").stringValue;
            Type[] args = string.IsNullOrEmpty(value) ? Type.EmptyTypes : new[] { typeof(string) };
            MethodInfo method = owner == null ? null : owner.GetType().GetMethod(name, BindingFlags.Public | BindingFlags.Instance, null, args, null);
            if (method == null || method.ReturnType != typeof(void) || !method.IsDefined(typeof(PreserveAttribute)))
            {
                throw new InvalidOperationException($"{root.name}/{button.name} 콜백 대상과 [Preserve] public void {name} 서명을 확인하세요.");
            }
        }
        return buttons.Length;
    }

    /// <summary>에디터에서 <paramref name="path"/> 프리팹에 저장된 루트 뷰를 찾는다.</summary>
    private static T Load<T>(string path) where T : Component
    {
        GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Root + path + ".prefab");
        if (prefab == null || !prefab.TryGetComponent(out T view))
        {
            throw new InvalidOperationException($"{path} 프리팹의 {typeof(T).Name}을 확인하세요.");
        }
        return view;
    }

    /// <summary><paramref name="view"/>의 직렬화 필드에서 누락된 연결을 찾는다. 메인 탭은 별도 전장을 사용한다.</summary>
    private static void Check(Component view)
    {
        if (view == null)
        {
            throw new InvalidOperationException("씬에 필요한 UI 참조가 없습니다.");
        }
        using SerializedObject source = new SerializedObject(view);
        SerializedProperty field = source.GetIterator();
        while (field.NextVisible(true))
        {
            // Graphic의 선택적 재질과 컬링 이벤트는 프리팹 필수 참조가 아니다.
            if ((view is Graphic && (field.propertyPath == "m_Material" ||
                field.propertyPath.StartsWith("m_OnCullStateChanged.", StringComparison.Ordinal))) ||
                (view is LobbyNavigation && field.propertyPath == "_pages.Array.data[2]"))
            {
                continue;
            }
            if (field.isArray && field.propertyType == SerializedPropertyType.Generic && field.arraySize == 0)
            {
                throw new InvalidOperationException($"{view.name} 빈 참조 목록 {field.propertyPath}");
            }
            if (field.propertyType == SerializedPropertyType.ObjectReference && field.objectReferenceValue == null)
            {
                throw new InvalidOperationException($"{view.name} 연결 누락 {field.propertyPath}");
            }
        }
    }
}
#endif
