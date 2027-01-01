# PuzleBattleGame 씬/매니저/인프라 참고 문서

## 콘텐츠와 C# 매핑

`SharedScene`의 `Main`에 재시도 프리팹을 연결한다. 실패한 화면에서 복제해 버튼 입력을 기다린다. 카메라 컨트롤러는 각 씬에 연결한 `Camera`를 사용한다.

[전체 작업 지도](MAP.md) · [문서 목록](README.md) · [게임 사양서](SPEC.md) · [구현 현황](IMPLEMENTATION.md)

| 찾는 콘텐츠 | 담당 C# 파일 | 주요 메서드·타입·멤버 |
|---|---|---|
| SharedScene 로드·빌드 환경·계정 확인·씬 전환·앱 비활성 시간 기록·종료 정리 | [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | `SceneEnum`, `AutoCreate`, `ReadBuildEnvironment`, `MoveScene`, `CoMoveScene`, `ContinueTutorial`, `RequireAccount`, `EnsureLobbyData`, `EnsureLobbyArt`, `IsMovingScene`, `IsSimulationPaused`, `UpdateAwayClock`, `OnApplicationPause`, `OnApplicationFocus`, `OnApplicationQuit` |
| 로딩·로비 재시도 | [Main.cs](../Assets/02_Scripts/Manager/Main.cs) · [StartupRetry.cs](../Assets/02_Scripts/UI/StartupRetry.cs) · [내장 버튼](../Assets/Resources/Prefab/UI/StartupRetry.prefab) | `SyncGameData`, `WaitForLobbyRetry`, `Show`, `OnClickRetry`, `Requested` |
| 타이틀 첫 화면·텍스트 로고 연출·로딩 진입 | [TitleMain.cs](../Assets/02_Scripts/Title/TitleMain.cs) | `OnEnable`, `SetOpeningCameraColor`, `Start`, `OnDisable` |
| 로딩마다 원화 한 장 로드·화면 비율에 맞춘 표시 범위 조정·안전 영역과 진행 표시 | [LoadingScreen.cs](../Assets/02_Scripts/Title/LoadingScreen.cs) | `Awake`, `UpdateLayout`, `SetProgress`, `Caption`, `Close` |
| 로비 대전 진입 | [LobbyMain.cs](../Assets/02_Scripts/Lobby/LobbyMain.cs) | `PreloadArt`, `PrepareMatchOnce`, `PrepareMatch`, `OnClickPlay`, `JoinAfterSave`, `PrepareBattle`, `CanDismissLoadingScreen` |
| 모션 해제 시 목록 초상 | [LobbyFrameImporter.cs](../Assets/02_Scripts/Lobby/LobbyFrameImporter.cs) · [LobbyFrames.cs](../Assets/02_Scripts/Lobby/LobbyFrames.cs) · [초상 목록](../Assets/Resources/Texture/UI/Lobby/Catalog.lobbyframes) | `OnImportAsset`, `Bind` |
| 에셋 로딩 요청 공유·캐시·해제 | [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs) | `RefreshCatalogs`, `ReadStartupText`, `LoadAsset`, `LoadAssetAsync`, `LoadResourceAsync`, `LoadGameObject`, `LoadGameObjectAsync`, `AddChecked`, `LoadTransientResourceTexture`, `ReleaseTransientResourceTexture`, `MarkPersistent`, `ReleaseAll`, `PreloadBatch`, `UnloadUnusedResources` |
| 모바일 설치 팩과 주소 우선순위 | [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs) | `LoadInstalledPacks`, `OpenPackCatalog`, `CountValidPackBundles`, `LoadFromCatalog` |
| 오브젝트 풀 대여·반환·씬 전환 시 정리 | [PoolManager.cs](../Assets/02_Scripts/Manager/PoolManager.cs) | `Get`, `Release`, `ClearIfCreated`, `Clear` |
| 메인 카메라 접근·중복 처리 | [CameraController.cs](../Assets/02_Scripts/CameraController.cs) | `MainCamera` |
| 사운드 매니저 틀 (스텁) | [SoundManager.cs](../Assets/02_Scripts/Manager/SoundManager.cs) | `Awake` |
| 세션에 적용한 게임 데이터 보관(대전 점수 규칙·로비 스테이지 규칙; 퍼즐 사양 로드는 StageInjection) | [GameDataManager.cs](../Assets/02_Scripts/Manager/GameDataManager.cs) | `Awake`, `Apply`, `BattleScoreRules`, `LobbyStageRules` |
| 공통 UI 매니저 틀 (스텁; 팝업/탭은 DomainManager) | [UIManager.cs](../Assets/02_Scripts/Manager/UIManager.cs) | `Awake` |
| 언어 설정·텍스트와 폰트 | [LocalizationManager.cs](../Assets/02_Scripts/Manager/LocalizationManager.cs) · [LocalizationTable.cs](../Assets/02_Scripts/Manager/LocalizationTable.cs) | `Apply`, `SetLanguage`, `AttachFont`, `TryParse`, `Find`, `Get` |
| [Blender 편집기 도구](BLENDER-CHARACTERS.md#콘텐츠와-c-매핑)와 프레임 표시 | [BlenderBridge.cs](../Assets/02_Scripts/Editor/BlenderBridge.cs) · [BlenderPreview.cs](../Assets/02_Scripts/Editor/BlenderPreview.cs) | `Check`, `Inspect`, `Preview`, `ShowFrame`, `ReleaseFrame` |
| 로딩 중 콘텐츠 팩 설치와 적용 | [ContentPackDownloader.cs](../Assets/02_Scripts/Manager/ContentPackDownloader.cs) | `Install`, `ApplyStaged` |

게임 씬의 Controller는 [INGAME.md](INGAME.md), 팝업/탭 매니저는 [UI.md](UI.md), 네트워크/유저 데이터 매니저는 [SERVER.md](SERVER.md)에 매핑되어 있습니다.

## 씬 구성

| 씬 | 역할 | 메인 스크립트 |
|----|------|-------------|
| [SharedScene](../Assets/01_Scenes/SharedScene.unity) | 영구 상주 (매니저, 카메라, EventSystem) | Main.cs |
| [TitleScene](../Assets/01_Scenes/TitleScene.unity) | 짙은 초록 바탕에 텍스트 로고를 표시하는 동안 실행 환경 확인 | TitleMain.cs |
| [LoadingScene](../Assets/01_Scenes/LoadingScene.unity) | 내장 캐릭터 장면과 하단 게이지를 표시하고 바로 아래에서 현재 작업을 안내 | LoadingScreen.cs |
| [LobbyScene](../Assets/01_Scenes/LobbyScene.unity) | 방어 전장과 하단 탭, 참여하기를 통한 퍼즐 진입 준비 | LobbyMain.cs |
| [GameScene](../Assets/01_Scenes/GameScene.unity) | 인게임 퍼즐 플레이 | PuzzleGameController.cs, ReplayController.cs |
| [ToolScene](../Assets/01_Scenes/ToolScene.unity) | 에디터 전용 [스테이지 맵 편집과 테스트](../Assets/06_Markdown/03_Data/STAGE_MAP_TOOL.md) | StageMapToolController.cs |

## SharedScene (영구 상주)

### 자동 로드
- `Main`의 `[RuntimeInitializeOnLoadMethod(AfterSceneLoad)]`로 앱 시작 시 자동 Additive 로드.
- Active Scene으로 설정 → 다른 씬의 언로드 보장.
- `SceneEnum` enum: None, TitleScene, LoadingScene, LobbyScene, GameScene (Main 클래스 외부 선언).

### 에디터에서 시작할 씬
- 전체 흐름을 확인하려면 `TitleScene`에서 Play를 누른다. `Main.AutoCreate()`가 공용 씬을 열고, 콘솔의 `[시작 환경]`에서 빌드 종류·플랫폼·앱 버전을 확인할 수 있다.

### 포함 오브젝트
- Main (씬 전환 싱글톤)
- CameraController (카메라 싱글톤, 중복 카메라 자동 제거)
- `SharedScene`의 `EventSystem`만 활성화한다. 타이틀·게임·툴 씬의 로컬 입력 오브젝트는 비활성 상태로 두며, 에디터에서 각 씬을 직접 실행해도 공용 씬이 입력을 담당한다.
- 플레이어 종료 시 `Main.OnApplicationQuit()`이 2D Animation 13.0.6의 `ClearFallbackBuffer()`를 호출한다. 패키지가 스프라이트 스킨 없이도 할당하는 기본 본 버퍼를 해제하며, 빌드 스트리핑에서 이 메서드를 보존한다.
- 모든 매니저 (DontDestroyOnLoad)
- SharedPopupController (공용 팝업)

## 씬 전환 (Main.MoveScene)

```
Main.MoveScene(preScene, nextScene, continueTutorial = false)
  → LoadingScene Additive 로드 후 로딩 화면 첫 프레임 표시
    → DomainManager.CloseAll()로 이전 화면의 팝업과 탭 닫기
      → preScene 언로드 후 기존 풀 정리 및 비영구 에셋 해제
        → 로비 진입 시 원화 준비 후 nextScene 비동기 로드 (첫 진입은 카탈로그와 XML부터 확인)
          → 90% 대기
            → nextScene 활성화
              → 목적 화면의 준비 또는 오류 안내 확인 후 로딩 원화 반환 및 LoadingScene 언로드
```

- `_isMovingScene`으로 중복 전환을 막는다. `RequireAccount`는 전환 중 실패 시 같은 로딩에서 재시도를 기다린다. 직접 실행과 진행 중 재확인에는 [계정 확인 경로](SERVER.md#콘텐츠와-c-매핑)를 통해 기존 씬을 보존한다. 서버 대기는 자리 비움 시간에 포함하지 않는다.
- `LobbyMain.PreloadArt`와 `PuzzleGameController.Start`는 `AssetManager.PreloadBatch`로 필요한 화면 원화를 동시에 요청한다. 리그 화면은 첫 선택 때, 상점 배너와 팩 원화는 상점 접근 때 별도로 읽는다. 미완료 팩은 로비 복귀 로딩에 포함해 실패 시 재시도한다. 로비 원화 로드에 실패하면 로딩 화면에서 재시도하고, 대전 원화 로드에 실패하면 라이프 차감 전에 재도전과 복귀를 안내한다.

## 매니저 시스템

공통 매니저는 상주하는 `SharedScene` 또는 `DontDestroyOnLoad` 오브젝트에서 접근한다. 예를 들어 `Main.Awake()`는 직접 `DontDestroyOnLoad`를 호출하고 `UserDataManager.Awake()`는 싱글톤 참조를 등록한다.

### 구현 완료
| 매니저 | 역할 | 주요 API |
|--------|------|----------|
| Main | 씬 전환, 게임 흐름 | `MoveScene(pre, next)` |
| AssetManager | Addressables 에셋 로드/캐싱 | 아래 상세 |
| PoolManager | 오브젝트 풀링 | 아래 상세 |
| DomainManager | 팝업/탭 도메인 관리 | `UI.md` 참고 |
| GameDataManager | 세션의 게임 데이터 버전·대전 점수·로비 스테이지 규칙 | [데이터 흐름](DATA.md#데이터-흐름) |
| LocalizationManager | 언어 선택·문구 키 조회·폰트 연결 | [언어와 폰트](LOCALIZATION.md) |
| CameraController | 메인 카메라 싱글톤 | `MainCamera` 정적 접근 |

`SharedScene`의 `NetworkManager._directEntrySettings`에는 타이틀과 같은 [서비스 설정](../Assets/04_Resources/ServiceSettings.asset)을 연결한다. 로비·게임 씬을 직접 실행해도 [Dev 테스트 계정](../../Server/README.md#unity에서-테스트-계정-바꾸기)을 선택할 수 있다. [통신과 유저 데이터 초기화 순서](SERVER.md#네트워크-초기화-순서) [게스트](../../Server/AUTH.md) 복구·로그아웃·탈퇴·세션 종료 시 `Main.RestartAccount`가 기존 게임 씬과 진행 정보를 정리한 뒤 타이틀로 돌아간다.

### 스텁 (미구현)
| 매니저 | 예정 역할 |
|--------|----------|
| SoundManager | 사운드 재생/정지 |
| UIManager | 공통 UI 연출 (토스트, 로딩 등) |

## AssetManager 상세
- `.lobbyframes`는 키, Resources 기준 PNG 경로, 왼쪽 아래 픽셀 좌표와 폭·높이를 한 줄씩 지정한다. 원본을 바꿀 때 초상 UV와 목록을 맞춘다. 로비는 `LoadResource`로 탭 아이콘 한 장을 읽고 `LoadResourceAsync`로 탭 진입 때 배너와 리그 시트를 연결한다.
데이터는 Addressables, 프리팹은 Resources에서 로드한다.

| 메서드 | 용도 |
|--------|------|
| `LoadAsset<T>(address)` | 동기 로드 (WaitForCompletion) |
| `LoadAssetAsync<T>(AssetArguments<T>)` | 비동기 로드 (콜백 기반). `PreloadBatch.AddChecked`는 전장 스킨처럼 참조 검사와 기본 에셋 재요청까지 기다려야 할 때 쓴다. 씬 전환으로 취소되면 대체 요청도 건너뛴다. |
| `LoadGameObjectFromResources(path, parent?)` | 동기 프리팹 인스턴스 생성 |
| `LoadGameObjectFromResourcesAsync(AssetArguments<GameObject>, parent?)` | 비동기 프리팹 인스턴스 생성 |
| `MarkPersistent(address)` | 씬 전환 시에도 캐시 유지할 에셋 등록 |
| `ReleaseAll()` | 비영구 Addressables 핸들 해제, Resources 캐시 비우기와 이전 씬의 비동기 프리팹 요청 취소 |

- 공유 요청: `_requests` (주소 → 로딩 핸들·완료 결과·대기 콜백). 동기/비동기 호출이 같은 주소의 핸들을 공유하며 타입 불일치는 오류로 반환한다.
- [독립 팩](MOBILE-BUILD.md#독립-콘텐츠-팩)은 첫 로비의 XML보다 먼저 등록한다. 불완전한 팩은 제외하고 작업 핸들은 해제한다. 정상 카탈로그는 재시도 때 다시 등록하지 않으며 같은 주소와 타입은 설치 팩을 우선한다.
- 시작 XML 동시 요청은 같은 원문을 받고, 프리팹의 비동기 요청은 원본 로드를 공유한다. 씬이 바뀌거나 요청 화면이 닫히면 늦은 팝업 생성을 취소한다.
- `LoadAsset<T>`: 빈 주소 전달 시 `Debug.LogError` 출력 후 `default` 반환
- `ReleaseAll()`: 영구 주소를 제외한 완료 캐시와 진행 중인 요청을 분리·해제하고, 취소된 요청에는 실패 콜백을 전달한다. 실패한 로드는 핸들을 해제하여 재시도할 수 있다.

### 데이터 주소와 프리팹의 Resources 경로
| 대상 | 주소 패턴 |
|------|-----------|
| 팝업 프리팹 | `Prefab/UI/Popup/{팝업이름}` |
| 블럭 스프라이트 | `Block_{blockId}` |
| 로딩 원화 | `Texture/Loading/Loading1` ~ `Loading5`. 공용 화면이 닫히면 마지막 참조를 반환하고 언로드한다. |
| 셀 프리팹 | `Prefab/Puzzle/CellPrefab` |
| 블럭 프리팹 | `Prefab/Puzzle/BlockPrefab` |
| Rule JSON | Addressable에 등록된 이름 |
| Stage JSON | Addressable에 등록된 이름 |

## PoolManager 상세

오브젝트 풀링 싱글톤. 셀/블럭 프리팹 반복 생성/파괴 최적화.

| 메서드 | 용도 |
|--------|------|
| `Get(prefab, parent?)` | 풀에서 꺼내기 (없으면 Instantiate) |
| `Release(instance)` | 풀로 반환 (SetActive false) |
| `Clear()` | 전체 풀 정리 |

- 인스턴스 → 프리팹 역참조 딕셔너리로 반환 시 올바른 풀에 배치.
- 이미 풀에서 대기 중인 인스턴스의 중복 반환은 무시한다. 대여할 때는 큐에서 파괴된 항목을 건너뛰고 남은 인스턴스를 먼저 재사용한다.
- 이전 씬의 대여 객체가 언로드된 후 `ClearIfCreated()`가 대기 객체를 파괴 예약하고 역참조를 비운다. 이어서 `AssetManager.ReleaseAll()`이 비영구 핸들과 Resources 캐시 참조를 놓는다. 로비를 떠날 때는 다음 프레임에 `UnloadUnusedResources()`로 더 이상 사용하지 않는 상점 프리팹과 원화를 회수한다.

## CameraController 상세

SharedScene의 메인 카메라는 `CameraController.MainCamera`로 참조한다. 씬 전환 시 `_isMainCamera` 플래그를 확인해 공용 카메라만 남기고 중복 카메라를 제거한다.

## 씬별 초기화 흐름

### TitleScene

`Main.Awake()`가 로컬 빌드 환경을 설정한다. 타이틀 카메라와 공용 카메라의 첫 배경은 검정이다. 에디터에서는 첫 그리기 전에 배경·글꼴 셰이더를 준비한다. `TitleMain.Start()`가 1초 동안 배경과 로고를 밝힌 뒤 1초 유지한다. 공용 매니저가 준비되면 접속 설정을 넘기고 로딩 화면을 연다. 타이틀이 닫힐 때 공용 카메라의 배경색을 복원한다. `Main.CoMoveScene`은 [첫 로딩](GAME-FLOW.md#로딩)에서 게임 데이터 팩을 동기화한 뒤 카탈로그·XML과 [서버 계정](GAME-FLOW.md#서버-계정-확인)을 확인한다.

### LobbyScene

로비 구성과 퍼즐 입장 조건은 [로비 사양서](LOBBY-DEFENSE.md#로비-화면과-탭)와 [인게임 사양서](INGAME-BATTLE.md#한-판의-진행)를 따른다.

```
LobbyMain.PrepareMatchOnce()에서 서버 제안 한 건을 미리 조회
  → PrepareMatch에서 규칙과 대전 상대를 복원해 로비 메모리에 보관
  → OnClickPlay에서 개인 연습은 PopupTutorial의 시작 입력을 기다리고 대전은 PopupBattle에서 모드 공개
  → 입장 비용 확인·예약 후 Main.MoveScene(LobbyScene, GameScene)
```

### GameScene

[개인 연습](INGAME-BATTLE.md#한-판의-진행)에서는 `BattleHudLayout`이 `TutorialScenery` 캔버스를 현재 메인 카메라에 연결한다. [LobbyMeadowImage.SetForest](../Assets/02_Scripts/Lobby/LobbyMeadowImage.cs)가 스킨의 나무만 반복해 시범과 퍼즐 뒤를 채운다. 대전과 스테이지에서는 이 이미지를 숨긴다.

```
PuzzleGameController.Start()
  → StageInjection.GetGameSpec()
    → puzzleType에 따라 Board 생성 (ThreeMatch/Link/TapMatch)
      → board.Initialize(gameSpec) (GameSpec.randomSeed 적용)
        → 보드 뷰 준비 및 상대가 있으면 ReplayController.Initialize(replayData)
          → 필수 보드와 스프라이트 준비 확인 후 공용 로딩 종료
            → StageInjection.TryConfirmBattleEntry()로 입장 확정, 개인 연습·재도전은 무료
              → 3·2·1이 끝나면 양쪽 보드·전장 틱 시작 → 초기 연출 종료 후 새 입력 허용

PuzzleGameController.Update()
  → BoardState.Finish 감지
    → ServerProgress.Send("finish") — 모드/시간/완료 틱/점수 포함
      → 결과 버튼에서 Main.MoveScene 호출 (GameScene 재시작 또는 LobbyScene 이동)
      → 다음 연습을 선택해 승인된 로비 이동에만 ContinueTutorial 전달. 로비 초기화 후 해제
```

## 새 매니저 구현 시 체크리스트

1. `Manager/` 폴더에 클래스 작성
2. MonoBehaviour 싱글톤 패턴 적용 (Awake에서 Instance 할당)
3. DontDestroyOnLoad 설정
4. SharedScene 하이어라키에 빈 GameObject 추가 후 컴포넌트 부착
5. 필요 시 AssetManager를 통해 리소스 로드

## 새 씬 추가 시 체크리스트

1. `Assets/01_Scenes/`에 씬 파일 생성
2. `SceneEnum`에 값 추가 (Main.cs 외부)
3. Build Settings에 씬 등록
4. `Main.CoMoveScene`의 로딩 파이프라인 확인
5. 필요 시 해당 씬용 PopupController/TabController 추가 (`UI.md` 참고)
