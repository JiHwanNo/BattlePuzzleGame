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
        PuzzleSkins skins = AssetDatabase.LoadAssetAtPath<PuzzleSkins>("Assets/04_Resources/PuzzleSkins.asset");
        CheckPuzzleSkins(skins);
        int count = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Scene", new[] { "Assets/01_Scenes" }))
        {
            Scene preview = EditorSceneManager.OpenPreviewScene(AssetDatabase.GUIDToAssetPath(guid));
            try
            {
                foreach (GameObject root in preview.GetRootGameObjects())
                {
                    count += CheckButtons(root);
                    foreach (PuzzleSkinPicker picker in root.GetComponentsInChildren<PuzzleSkinPicker>(true))
                    {
                        Check(picker);
                        using SerializedObject previewSkin = new SerializedObject(picker);
                        if (previewSkin.FindProperty("_skins").objectReferenceValue != skins ||
                            previewSkin.FindProperty("_blocks").arraySize != previewSkin.FindProperty("_tiles").arraySize)
                        {
                            throw new InvalidOperationException("미리보기의 스킨 목록과 블록·타일 개수를 확인하세요.");
                        }
                    }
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
                        Check((ShopPage)lobby.FindProperty("_shop").objectReferenceValue);
                        Check((LeaguePage)lobby.FindProperty("_leaguePage").objectReferenceValue);
                        Check((InventorySortMenu)lobby.FindProperty("_sortMenu").objectReferenceValue);
                        CheckResourceTooltip((UIResourceTooltip)lobby.FindProperty("_resourceTip").objectReferenceValue);
                        CheckResourceBalance(lobby, "_sandButton", "_inventorySandIcon", "_inventorySand");
                        CheckResourceBalance(lobby, "_detailSandButton", "_detailSandIcon", "_detailSand", horizontal: true);
                        CheckResourceBalance(lobby, "_detailGoldenSandButton", "_detailGoldenSandIcon", "_detailGoldenSand", horizontal: true);
                        CheckDetailStars(lobby.FindProperty("_detailStars"));
                        CheckInventoryTabs(lobby);
                        CheckTreatmentNavigation(lobby);
                        CheckInventoryActions(lobby);
                        foreach (UIResourceAmount item in navigation.GetComponentsInChildren<UIResourceAmount>(true))
                        {
                            Check(item);
                            using SerializedObject amount = new SerializedObject(item);
                            bool horizontal = item == lobby.FindProperty("_upgradeSand").objectReferenceValue
                                || item == lobby.FindProperty("_upgradeGoldenSand").objectReferenceValue
                                || item == lobby.FindProperty("_fusionCardCount").objectReferenceValue
                                || item == lobby.FindProperty("_fusionGoldAmount").objectReferenceValue;
                            if (amount.FindProperty("_horizontal").boolValue != horizontal)
                            {
                                throw new InvalidOperationException($"{item.name} 재료 이름과 수량의 배치 방향을 확인하세요.");
                            }
                            CheckResourceBalance(amount, "_button", "_icon", "_amount", horizontal);
                        }
                        Check((LobbyDefenseView)scene.FindProperty("_field").objectReferenceValue);
                    }
                    foreach (PuzzleGameController game in root.GetComponentsInChildren<PuzzleGameController>(true))
                    {
                        using SerializedObject scene = new SerializedObject(game);
                        if (scene.FindProperty("_platePrefab").objectReferenceValue == null)
                        {
                            throw new InvalidOperationException("게임 화면에 공용 패널 프리팹이 없습니다.");
                        }
                        GameObject panel = (GameObject)scene.FindProperty("_resultPanel").objectReferenceValue;
                        RectTransform content = (RectTransform)scene.FindProperty("_resultContent").objectReferenceValue;
                        TMPro.TMP_Text summary = (TMPro.TMP_Text)scene.FindProperty("_summaryText").objectReferenceValue;
                        if (panel == null || content == null || content.parent != panel.transform ||
                            summary == null || !summary.transform.IsChildOf(content) ||
                            content.GetComponentsInChildren<Button>(true).Length != 2)
                        {
                            throw new InvalidOperationException("라운드 결과창의 확대 패널 안에 요약과 버튼 두 개를 연결하세요.");
                        }
                        BattleResultView result = (BattleResultView)scene.FindProperty("_battleResult").objectReferenceValue;
                        Check(result);
                        BattleVictoryBurst burst = result.GetComponentInChildren<BattleVictoryBurst>(true);
                        Check(burst);
                        if (burst.enabled || burst.raycastTarget)
                        {
                            throw new InvalidOperationException("승리 효과의 초기 표시와 입력을 꺼야 합니다.");
                        }
                        Canvas resultCanvas = result.GetComponent<Canvas>();
                        if (resultCanvas == null || !resultCanvas.overrideSorting || resultCanvas.sortingLayerName != "Popup" ||
                            result.GetComponent<GraphicRaycaster>() == null || result.GetComponentsInChildren<BattleScoreBars>(true).Length != 3)
                        {
                            throw new InvalidOperationException("대결 결과창의 팝업 레이어, 버튼 입력과 점수 막대 세 줄을 확인하세요.");
                        }
                        if (result.gameObject.activeSelf)
                        {
                            throw new InvalidOperationException("경기가 끝날 때까지 대결 결과창을 숨겨야 합니다.");
                        }
                        PopupPause pause = (PopupPause)scene.FindProperty("_pause").objectReferenceValue;
                        Check(pause);
                        using SerializedObject pauseView = new SerializedObject(pause);
                        foreach (string pauseField in new[] { "_menu", "_guide", "_details", "_stylePanel", "_confirm" })
                        {
                            GameObject pausePage = (GameObject)pauseView.FindProperty(pauseField).objectReferenceValue;
                            if (pausePage == null || pausePage.activeSelf != (pauseField == "_menu"))
                            {
                                throw new InvalidOperationException($"일시정지 첫 화면은 메뉴만 활성화해야 합니다. {pauseField}");
                            }
                        }
                        RectTransform trigger = (RectTransform)pauseView.FindProperty("_trigger").objectReferenceValue;
                        Image triggerImage = (Image)pauseView.FindProperty("_triggerImage").objectReferenceValue;
                        if (triggerImage == null || triggerImage.rectTransform != trigger || !triggerImage.raycastTarget)
                        {
                            throw new InvalidOperationException("일시정지 버튼의 퍼즐 입력 차단 영역을 확인하세요.");
                        }
                        ScrollRect scroll = (ScrollRect)pauseView.FindProperty("_scroll").objectReferenceValue;
                        if (!scroll.vertical || scroll.horizontal || scroll.viewport == null || scroll.content == null ||
                            !scroll.content.IsChildOf(scroll.viewport) || scroll.verticalScrollbar == null)
                        {
                            throw new InvalidOperationException("일시정지 도움말의 세로 스크롤 영역과 스크롤바를 확인하세요.");
                        }
                        if (pause.IsOpen || trigger.gameObject.activeSelf)
                        {
                            throw new InvalidOperationException("카운트다운 전에는 일시정지 버튼과 팝업을 숨겨야 합니다.");
                        }
                        JellyPopView jelly = (JellyPopView)scene.FindProperty("_jellyPrefab").objectReferenceValue;
                        Check(jelly);
                        using SerializedObject puzzle = new SerializedObject(game.boardView);
                        if (jelly.raycastTarget || puzzle.FindProperty("_skins").objectReferenceValue != skins)
                        {
                            throw new InvalidOperationException("젤리 팝의 입력 차단과 보드 스킨 연결을 확인하세요.");
                        }
                        BattleHudView hud = (BattleHudView)scene.FindProperty("_hudPrefab").objectReferenceValue;
                        Check(hud);
                        Check(hud.Tutorial);
                        LobbyMeadowImage meadow = (LobbyMeadowImage)scene.FindProperty("_tutorialBackground").objectReferenceValue;
                        Canvas backdrop = meadow.GetComponentInParent<Canvas>(true);
                        if (meadow.gameObject.activeSelf || meadow.raycastTarget || backdrop == null ||
                            backdrop.renderMode != RenderMode.ScreenSpaceCamera || backdrop.worldCamera == null ||
                            backdrop.sortingLayerName != "Ingame" || backdrop.sortingOrder >= 0)
                        {
                            throw new InvalidOperationException("튜토리얼 배경의 초기 숨김, 입력 해제, 보드 뒤 카메라 캔버스를 확인하세요.");
                        }
                        foreach (Graphic graphic in hud.GetComponentsInChildren<Graphic>(true))
                        {
                            if (!graphic.TryGetComponent(out CanvasRenderer renderer))
                            {
                                throw new InvalidOperationException($"배틀 HUD {graphic.name}의 CanvasRenderer가 없습니다.");
                            }
                        }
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
        foreach (Component view in new Component[] { Load<ForestPackView>("Lobby/ForestPack"), Load<UIResourceAmount>("Module/UIResourceAmount"),
            Load<ForestPackCard>("Lobby/ForestPackCard"), Load<InventoryTagView>("Lobby/TagChip"),
            Load<InventorySortRow>("Lobby/InventorySortRow"), Load<InventoryCardView>("Lobby/InventoryCard"), Load<InventoryCardView>("Lobby/PlacementCard"),
            Load<StartupRetry>("StartupRetry"), Load<PopupReady>("Popup/PopupReady"), Load<PopupBattle>("Popup/PopupBattle"),
            Load<PopupTutorial>("Popup/PopupTutorial") })
        {
            Check(view);
            if (view is PopupTutorial tutorial)
            {
                Check(tutorial.GetComponentInChildren<TutorialDemoView>(true));
            }
            count += CheckButtons(view.gameObject);
        }
        GameObject cell = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/01_Scenes/ToolPrefab/MapCell.prefab");
        count += CheckButtons(cell);
        Debug.Log($"[UI] 씬과 프리팹 참조 검사 통과, 버튼 {count}개");
    }

    /// <summary><paramref name="skins"/>의 각 목록에서 기본 원화와 개별 저장 키, 추가 스킨의 재질을 확인한다.</summary>
    private static void CheckPuzzleSkins(PuzzleSkins skins)
    {
        if (skins == null)
        {
            throw new InvalidOperationException("퍼즐 스킨 목록이 없습니다.");
        }
        using SerializedObject source = new SerializedObject(skins);
        foreach (string name in new[] { "_blocks", "_tiles" })
        {
            SerializedProperty styles = source.FindProperty(name);
            if (styles.arraySize == 0)
            {
                throw new InvalidOperationException($"기본 퍼즐 스킨이 없습니다. {name}");
            }
            System.Collections.Generic.HashSet<string> keys = new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < styles.arraySize; i++)
            {
                SerializedProperty style = styles.GetArrayElementAtIndex(i);
                string key = style.FindPropertyRelative("Key").stringValue;
                bool hasMaterial = style.FindPropertyRelative("Finish").objectReferenceValue != null;
                if (string.IsNullOrWhiteSpace(key) || !keys.Add(key) || hasMaterial != (i > 0) ||
                    i == 0 && key != Puzzle.Core.SkinCatalog.Key(name == "_blocks", 0))
                {
                    throw new InvalidOperationException($"퍼즐 스킨의 저장 키와 재질을 확인하세요. {name} {i}");
                }
            }
            for (int i = 0; i < Puzzle.Core.SkinCatalog.Count; i++)
            {
                string key = Puzzle.Core.SkinCatalog.Key(name == "_blocks", i);
                if (!keys.Contains(key))
                {
                    throw new InvalidOperationException($"판매할 퍼즐 스킨의 원화가 없습니다. {key}");
                }
            }
        }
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

    /// <summary><paramref name="view"/>의 <paramref name="buttonField"/> 안에서
    /// <paramref name="amountField"/> 수량이 <paramref name="horizontal"/>에 따라 <paramref name="iconField"/> 오른쪽 또는 아래에 있는지 확인한다.</summary>
    private static void CheckResourceBalance(SerializedObject view, string buttonField, string iconField, string amountField, bool horizontal = false)
    {
        Transform button = ((Button)view.FindProperty(buttonField).objectReferenceValue).transform;
        RectTransform icon = ((Graphic)view.FindProperty(iconField).objectReferenceValue).rectTransform;
        RectTransform amount = ((TMPro.TMP_Text)view.FindProperty(amountField).objectReferenceValue).rectTransform;
        bool separated = horizontal
            ? amount.TransformPoint(amount.rect.min).x >= icon.TransformPoint(icon.rect.max).x
            : amount.TransformPoint(amount.rect.max).y <= icon.TransformPoint(icon.rect.min).y;
        if (!icon.IsChildOf(button) || !amount.IsChildOf(button) || !separated)
        {
            throw new InvalidOperationException($"{button.name} 버튼 안에서 {amountField} 수량을 아이콘과 겹치지 않게 지정된 방향으로 배치하세요.");
        }
    }

    /// <summary><paramref name="lobby"/>의 치료 팝업에서 방향키가 뒤쪽 상세 화면으로 넘어가지 않는지 검사한다.</summary>
    private static void CheckTreatmentNavigation(SerializedObject lobby)
    {
        GameObject popup = (GameObject)lobby.FindProperty("_treatment").objectReferenceValue;
        foreach (Button button in popup.GetComponentsInChildren<Button>(true))
        {
            Navigation navigation = button.navigation;
            if (navigation.mode != Navigation.Mode.Explicit)
            {
                throw new InvalidOperationException($"치료 팝업 {button.name}의 방향키 이동 대상을 명시하세요.");
            }
            foreach (Selectable next in new[] { navigation.selectOnUp, navigation.selectOnDown, navigation.selectOnLeft, navigation.selectOnRight })
            {
                if (next != null && !next.transform.IsChildOf(popup.transform))
                {
                    throw new InvalidOperationException($"치료 팝업 {button.name}에서 뒤쪽 화면으로 이동할 수 있습니다.");
                }
            }
        }
    }

    /// <summary><paramref name="lobby"/>에서 세 탭의 기본 표시와 전용 조작부의 소속을 검사한다.</summary>
    private static void CheckInventoryTabs(SerializedObject lobby)
    {
        GameObject tabs = (GameObject)lobby.FindProperty("_inventoryTabs").objectReferenceValue;
        GameObject cards = (GameObject)lobby.FindProperty("_cardsPanel").objectReferenceValue;
        GameObject items = (GameObject)lobby.FindProperty("_itemsPanel").objectReferenceValue;
        InventorySkins shelf = (InventorySkins)lobby.FindProperty("_skinShelf").objectReferenceValue;
        Check(shelf);
        if (!tabs.activeSelf || !cards.activeSelf || items.activeSelf || shelf.Panel.activeSelf || !shelf.Tab.transform.IsChildOf(tabs.transform))
        {
            throw new InvalidOperationException("인벤토리는 탭과 카드 목록만 표시한 상태로 시작해야 합니다.");
        }
        SerializedProperty potions = lobby.FindProperty("_potionItems");
        SerializedProperty choices = lobby.FindProperty("_potionChoices");
        SerializedProperty labels = lobby.FindProperty("_potionLabels");
        GameObject treatment = (GameObject)lobby.FindProperty("_treatment").objectReferenceValue;
        if (potions.arraySize != 4 || choices.arraySize != 4 || labels.arraySize != 4)
        {
            throw new InvalidOperationException("아이템과 치료 창에 회복약 네 종류를 연결하세요.");
        }
        for (int i = 0; i < 4; i++)
        {
            SerializedProperty item = potions.GetArrayElementAtIndex(i);
            Button button = (Button)item.FindPropertyRelative("Button").objectReferenceValue;
            Button choice = (Button)choices.GetArrayElementAtIndex(i).objectReferenceValue;
            Component label = (Component)labels.GetArrayElementAtIndex(i).objectReferenceValue;
            if (!button.transform.IsChildOf(items.transform) || !choice.transform.IsChildOf(treatment.transform) ||
                !label.transform.IsChildOf(choice.transform))
            {
                throw new InvalidOperationException($"회복약 {i}의 아이템 탭과 치료 창 연결을 확인하세요.");
            }
        }
        foreach (string field in new[] { "_cardsTab", "_itemsTab", "_inventoryHeader", "_inventoryScroll", "_tagInput",
            "_sortMenu", "_sandButton" })
        {
            GameObject panel = field switch
            {
                "_cardsTab" or "_itemsTab" => tabs,
                "_sandButton" => items,
                _ => cards
            };
            Component control = (Component)lobby.FindProperty(field).objectReferenceValue;
            if (!control.transform.IsChildOf(panel.transform))
            {
                throw new InvalidOperationException($"{field}는 {panel.name} 아래에 배치하세요.");
            }
        }
    }

    /// <summary><paramref name="lobby"/>에서 일반 목록과 선택 안내의 시작 상태, 상단 버튼 간격과 세 작업의 연결을 검사한다.</summary>
    private static void CheckInventoryActions(SerializedObject lobby)
    {
        RectTransform header = (RectTransform)lobby.FindProperty("_inventoryHeader").objectReferenceValue;
        if (!header.gameObject.activeSelf)
        {
            throw new InvalidOperationException("인벤토리의 일반 헤더는 표시된 상태로 시작해야 합니다.");
        }
        foreach (string field in new[] { "_selectionHeader", "_growthOverlay", "_fusionOverlay" })
        {
            RectTransform panel = (RectTransform)lobby.FindProperty(field).objectReferenceValue;
            if (panel.gameObject.activeSelf || panel.IsChildOf(header))
            {
                throw new InvalidOperationException($"{field}는 일반 헤더 바깥에서 숨긴 상태로 시작해야 합니다.");
            }
        }
        string[] actions = { nameof(LobbyNavigation.OpenSalvage), nameof(LobbyNavigation.OpenUpgrade), nameof(LobbyNavigation.OpenFusion) };
        int found = 0;
        float right = 0f;
        UIButton[] buttons = header.GetComponentsInChildren<UIButton>(true);
        Array.Sort(buttons, (a, b) => ((RectTransform)a.transform).anchorMin.x.CompareTo(((RectTransform)b.transform).anchorMin.x));
        foreach (UIButton button in buttons)
        {
            RectTransform rect = (RectTransform)button.transform;
            if (rect.anchorMin.x < right)
            {
                throw new InvalidOperationException($"인벤토리 상단의 {button.name} 버튼이 다른 버튼과 겹칩니다.");
            }
            right = rect.anchorMax.x;
            using SerializedObject source = new SerializedObject(button);
            string action = source.FindProperty("_callbackName").stringValue;
            if (Array.IndexOf(actions, action) < 0)
            {
                continue;
            }
            RawImage icon = button.GetComponentInChildren<RawImage>(true);
            if (found >= actions.Length || actions[found] != action || !button.gameObject.activeSelf ||
                icon == null || !icon.TryGetComponent(out AspectRatioFitter fitter) || fitter.aspectMode != AspectRatioFitter.AspectMode.FitInParent)
            {
                throw new InvalidOperationException($"{action} 버튼의 순서, 활성 상태와 아이콘 비율 유지를 확인하세요.");
            }
            found++;
        }
        if (found != actions.Length)
        {
            throw new InvalidOperationException("인벤토리 상단에 분해·강화·합성 버튼 세 개를 연결하세요.");
        }
    }

    /// <summary>공용 <paramref name="tip"/>의 시작 상태와 설명, 배경 테두리, 독립된 화살표 리소스를 검사한다.</summary>
    private static void CheckResourceTooltip(UIResourceTooltip tip)
    {
        Check(tip);
        using SerializedObject view = new SerializedObject(tip);
        RectTransform arrow = (RectTransform)view.FindProperty("_arrow").objectReferenceValue;
        if (tip.gameObject.activeSelf || !arrow.TryGetComponent(out Image pointer) || pointer.sprite == null)
        {
            throw new InvalidOperationException("공용 말풍선은 화살표 이미지를 연결하고 숨긴 상태로 시작해야 합니다.");
        }
        if (tip.GetComponentsInChildren<TMPro.TMP_Text>(true).Length != 1)
        {
            throw new InvalidOperationException("재화 말풍선에는 설명 문구 하나만 있어야 합니다.");
        }
        bool hasPanel = false;
        foreach (Image image in tip.GetComponentsInChildren<Image>(true))
        {
            if (image.type != Image.Type.Sliced)
            {
                continue;
            }
            if (image.sprite == null || image.sprite.border == Vector4.zero || image.sprite == pointer.sprite)
            {
                throw new InvalidOperationException("말풍선 배경의 테두리와 화살표 스프라이트 분리를 확인하세요.");
            }
            hasPanel = true;
        }
        if (!hasPanel)
        {
            throw new InvalidOperationException("말풍선에 크기를 조절할 수 있는 분할 배경이 없습니다.");
        }
    }

    /// <summary>카드 상세의 <paramref name="stars"/>가 왼쪽부터 서로 다른 네 칸에 연결됐는지 확인한다.</summary>
    private static void CheckDetailStars(SerializedProperty stars)
    {
        if (stars.arraySize != 4)
        {
            throw new InvalidOperationException("카드 상세에는 별 네 개가 필요합니다.");
        }
        float right = 0f;
        for (int i = 0; i < stars.arraySize; i++)
        {
            RawImage star = (RawImage)stars.GetArrayElementAtIndex(i).objectReferenceValue;
            RectTransform slot = (RectTransform)star.rectTransform.parent.parent;
            if (slot.anchorMin.x < right || slot.anchorMax.x <= slot.anchorMin.x)
            {
                throw new InvalidOperationException($"카드 상세의 {i + 1}번째 별 위치와 상위 칸을 확인하세요.");
            }
            right = slot.anchorMax.x;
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
            if (ui.gameObject != button.gameObject || source.FindProperty("_unityButton").objectReferenceValue != button)
            {
                throw new InvalidOperationException($"{root.name}/{button.name} 같은 오브젝트의 Button과 UIButton을 연결하세요.");
            }
            if (source.FindProperty("_buttonImage").objectReferenceValue is not Image image ||
                !image.raycastTarget || !image.transform.IsChildOf(ui.transform))
            {
                throw new InvalidOperationException($"{root.name}/{button.name} 눌림 영역에 사용할 입력 이미지를 연결하세요.");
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
