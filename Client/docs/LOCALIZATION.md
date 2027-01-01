# 언어와 폰트

화면 문구를 언어별로 분리하고, 언어에 필요한 폰트를 앱과 따로 배포하는 방법을 정리한다. 현재 지원 언어는 영어(`en`, 기본)와 한국어(`ko`)다.

## 콘텐츠와 C# 매핑

| 콘텐츠 | 파일 | 주요 심볼 |
|---|---|---|
| [문구 표](../Assets/04_Resources/Localization.xml)의 언어·폰트 팩·로컬 키 검증 | [LocalizationTable.cs](../Assets/02_Scripts/Manager/LocalizationTable.cs) | `TryParse`, `Languages`, `DefaultCode`, `Find`, `Get` |
| 선택 언어 보관, 로컬 키 조회, 폰트 연결과 표시 언어 전환 | [LocalizationManager.cs](../Assets/02_Scripts/Manager/LocalizationManager.cs) | `Apply`, `SetLanguage`, `AttachFont`, `ShowNickname`, `LoadNicknameFont`, `HasHangul`, `NeedsFont`, `DisplayCode`, `Get`, `Text`, `TextLanguage`, `Changed` |
| CDN의 콘텐츠 팩 수신·검증·설치와 다음 시작 때의 교체 | [ContentPackDownloader.cs](../Assets/02_Scripts/Manager/ContentPackDownloader.cs) · [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs) | `Install`, `ApplyStaged`, `Platform`, `AssetManager.HasPack`, `RefreshCatalogs` |
| 시작 로딩에서 문구 표 적용과 언어 폰트 준비 | [Main.cs](../Assets/02_Scripts/Manager/Main.cs) | `LoadTexts`, `EnsureLanguageFont`, `EnsureLobbyData` |
| [내장 시작 문구](../Assets/04_Resources/StartupLocalization.xml)와 타이틀·로딩·재시도 | [TitleMain.cs](../Assets/02_Scripts/Title/TitleMain.cs) · [LoadingScreen.cs](../Assets/02_Scripts/Title/LoadingScreen.cs) · [StartupRetry.cs](../Assets/02_Scripts/UI/StartupRetry.cs) | `LocalizationManager.PrepareStartup`, `StartupText`, `TitleMain.OnEnable`, `LoadingScreen.Awake`, `StartupRetry.Show` |
| 서버 기본 이름과 로그인 브라우저 복귀 안내 | [GameText.cs](../../Server/GameText.cs) · [SocialLogin.cs](../../Server/SocialLogin.cs) | `GameText.Get`, `SocialLogin.CallbackAsync` |
| 시작 문구 일치, 수량·시간 형식과 [일시정지 도움말](../Assets/Resources/Prefab/UI/Popup/PopupPause.prefab)의 한영 키 검사 | [LocalizationRegression.cs](../Tests/PuzzleCore/LocalizationRegression.cs) | `Run`, `CheckStartupAndDisplay`, `CheckPauseGuide`, `CheckTranslation` |
| 화면 문구 직접 입력과 정적 키 누락 검사 | [check_localization.py](../Tests/check_localization.py) | `check_assets`, `check_script`, `check_startup` |

## 문구 표

화면에 보이는 문구는 코드에 쓰지 않고 [문구 표](../Assets/04_Resources/Localization.xml)에 로컬 키로 등록한 뒤 `LocalizationManager.Text("키")`로 읽는다. 값이 들어가는 자리는 `{0}`, `{1}`로 쓰고 `Text("키", 값)`으로 채운다. 언어 설정과 관계없이 한 언어로 고정할 문구는 `Text(TextLanguage.English, "키")`처럼 언어를 지정하고, `TextLanguage.Default`는 언어 설정을 따른다.

```xml
<Localization default="en">
  <Language code="en" />
  <Language code="ko" fontPack="Font_Ko" fontAddress="Font_Ko" />
  <Text key="startup.retry" en="Retry" ko="다시 시도" />
</Localization>
```

| 항목 | 규칙 |
|---|---|
| `Language` | `code`는 소문자 두 글자다. 앱에 없는 글자를 쓰는 언어는 `fontPack`(콘텐츠 팩 그룹 이름)과 `fontAddress`(폰트 주소)를 함께 적는다. |
| `default` | 폰트 팩이 없는 언어여야 한다. 폰트를 받기 전이나 받지 못했을 때 이 언어로 표시한다. |
| `Text` | `key`는 소문자·숫자를 점이나 밑줄로 이은 이름이며 중복할 수 없다. 등록한 모든 언어의 문구가 있어야 하고 `{n}` 자리 표시가 언어마다 같아야 한다. |
| 폰트 팩이 없는 언어의 문구 | 기본 폰트에 있는 ASCII 문자만 쓴다. 말줄임표는 `...`로 적는다. |

규칙에 어긋난 표는 시작 로딩에서 거부하고 영문 안내와 다시 시도 버튼을 보여 준다. 표에 없는 키를 조회하면 누락을 알아볼 수 있도록 키 문자열이 그대로 나온다.

**키를 추가하는 순서.** 문구 표에 `Text`를 추가하고, 코드의 문자열을 `LocalizationManager.Text`로 바꾼 뒤 `dotnet run --project Client/Tests/PuzzleCore`로 표를 검사한다.

게임 씬과 프리팹의 TMP 기본 문구와 인스턴스 재정의는 비워 두고 화면을 열 때 키로 채운다. 고정 라벨 묶음에는 `LocalizedCaption`을 쓸 수 있다. TMP 입력란의 폭 없는 공백은 유지한다. 저장소 루트에서 `py -3 -X utf8 -B Client/Tests/check_localization.py`로 씬·프리팹 문구와 게임 C#의 직접 대입, 정적 키 누락을 확인한다. 여러 줄에 걸친 호출이나 실행 중 조합하는 키는 해당 기능의 회귀 검사로 확인한다.

**시작 문구.** 타이틀·로딩·공용 씬이 [내장 영문 표](../Assets/04_Resources/StartupLocalization.xml)를 직접 참조한다. 이 표는 어드레서블 그룹에 등록하지 않는다. 로고부터 다운로드 진행률, 카탈로그 오류, 재시도 버튼, 계정 확인과 씬 전환까지 `LocalizationManager.StartupText`로 읽는다. 일반 문구 표를 적용한 뒤에도 같은 영문 표를 쓴다.

**로딩 문구 수정.** 기본 문구 표와 내장 표의 영문을 함께 고친다. `check_startup`이 시작 키와 씬 참조, 그룹 등록 여부를 확인하고 `CheckStartupAndDisplay`가 두 표의 영문과 치환 형식을 비교한다. 로비·게임에서 사용하는 일반 문구 표는 앱에 포함된 `BuildIn_Document` 그룹에 둔다. 이전 앱에서 설치한 문서 팩이 새 키를 가리지 않도록 게임 데이터 동기화 후 설치 팩 카탈로그를 등록하기 전에 읽는다.

**재화 표시.** [개별 포인트와 공용 포인트](../../Server/PROGRESS.md#공용-보상-번호)의 이름 키는 `currency.card_point`, `currency.all_card_point`다. [아이콘 아래 수량](LOBBY-TABS.md#인벤토리)과 보충 버튼에는 이름을 붙이지 않는다. 인벤토리 탭은 `inv.cards`와 `inv.items`, 용도는 `inv.potion_use`와 `inv.sand_use`, 카드별 모래 제목과 빈 목록은 `inv.unit_sand`와 `inv.no_sand`를 쓴다. 설명은 `inv.card_sand_tip`, `inv.golden_sand_tip`을 공용으로 쓰고, 카드별 보상에는 `inv.unit_sand_tip`에 카드 이름만 넣는다. 보상 번호와 재화 종류는 유지한다.

**카드 데이터.** 공격 유닛의 이름 키에 `.trait`와 `.hint`를 붙여 특성명과 설명을 조회한다. `heal.changes`는 회복약 사용 전후 수량 두 개를, `inv.card_stats`는 공격·방어 두 값을 받는다. `trait.caption`, `heal.*`, `tag.injured`는 [상세·치료 화면](LOBBY-TABS.md#인벤토리)에 쓴다. [카드 XML](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 카드·등급 `name`과 `distance`에는 문구가 아닌 로컬 키(`card.*`, `grade.*`, `distance.*`)를 적는다. 서버와 함께 쓰는 `LobbyUnit`·`LobbyDefenseBoard`는 문구 표를 읽지 않고 이름과 제한 사유를 키로만 돌려주며, 화면 코드가 `LocalizationManager.Text`로 바꿔 표시한다.

**서버 문구.** 서버 빌드에 같은 문구 표를 포함한다. 로그인 브라우저에는 `account.return_to_game`을 한국어와 영어로 함께 표시한다. 서버가 만드는 게스트·테스터 닉네임은 기존대로 한국어, CPU 이름은 영어로 고정한다. 사용자가 입력한 닉네임은 그대로 표시한다.

**개발용 문구.** 로그와 예외 메시지, 오브젝트 이름, 맵 에디터(ToolScene) 문구는 개발용이라 한글로 둔다. 계정·통신 오류의 상세 사유도 화면에 내지 않으므로 옮기지 않았다.

## 표시 언어

1. `LocalizationManager.Apply`가 저장한 언어를 고르고, 없으면 기기 언어가 한국어일 때 `ko`, 그 밖에는 기본 언어를 고른다.
2. 고른 언어에 폰트 팩이 필요하고 아직 연결하지 않았으면 기본 언어로 표시한다(`DisplayCode`).
3. `AttachFont`가 폰트를 연결한 뒤 표시 언어가 달라졌을 때만 `Changed`로 알린다. 닉네임을 위해 한글을 준비해도 선택한 언어는 그대로 유지한다. 언어 선택 화면을 만들 때 떠 있는 화면이 이 알림으로 글자를 다시 넣게 한다.

`SetLanguage`로 언어를 바꾸면 기기에 저장한다. 언어 선택 화면은 아직 없다.

## 폰트

| 폰트 | 위치 | 배포 |
|---|---|---|
| `font_En` (Fredoka, ASCII 95자) | `Assets/Resources/Font/` | 앱에 포함. TMP 기본 폰트다. |
| [`font_Ko`](../Assets/04_Resources/Font/font_Ko.asset) (카페24 써라운드) | `Assets/04_Resources/Font/` | 어드레서블 그룹 `Font_Ko`. `dev` 앱에만 포함하고 그 밖의 빌드는 콘텐츠 팩으로 배포한다. [저작권 안내와 OFL 전문](../Assets/StreamingAssets/Cafe24Ssurround-OFL.txt)은 앱에 포함한다. |
| `font_Jp`, `font_Ch`, `font_Tw`, Noto Sans CJK 원본 TTC | `Assets/04_Resources/Font/` | 어느 그룹에도 없어 빌드에 들어가지 않는다. 언어를 추가할 때 그룹을 만든다. |

- 로비, 상점, 구매 팝업과 대전 등 게임 전체에서 한글은 카페24 써라운드 한 종류를 쓴다. 정적 아틀라스 한 장에 완성형 한글 11,172자, 호환 자모 51자, 가운데점, 말줄임표와 전각 원화 기호를 담는다. 원화 기호 U+20A9는 U+FFE6과 같은 모양으로 표시한다.
- 씬과 프리팹은 `font_En`을 가리킨다. 언어 팩을 씬이나 TMP 설정에 직접 연결하면 앱에 중복 포함되므로 실행 중에 연결한다.
- 닉네임은 태그를 해석하지 않고 긴 이름은 잘라 표시한다. 영어 화면에서도 한글 이름이 있으면 `ShowNickname`과 `LoadNicknameFont`가 한국어 팩 요청을 공유한다. 준비 중이거나 실패하면 기본 이름을 표시하고, 실패 후 30초 동안은 다시 요청하지 않는다. [로비](../Assets/02_Scripts/Lobby/LobbyMain.cs)의 `EnterBattle`은 화면에서 줄이기 전의 상대 닉네임을 대전 결과와 재도전에 전달한다.
- 내려받은 폰트는 `TMP_Settings.fallbackFontAssets`의 맨 앞에 넣는다. 기본 폰트에 없는 글자만 이 폰트에서 찾으므로 한글 문장 안의 영문과 숫자는 `font_En`으로 그린다.
- 에디터는 어드레서블을 에셋 데이터베이스에서 읽으므로 팩 없이도 한글이 나온다.

## 폰트 팩 배포와 설치

폰트 팩은 [독립 콘텐츠 팩](MOBILE-BUILD.md#독립-콘텐츠-팩)과 같은 형식이다.

```sh
python3 -B Tools/Build/mobile.py Android --pack Font_Ko
python3 -B Tools/Build/mobile.py iOS --pack Font_Ko
```

결과 폴더의 `build.json`과 `<플랫폼>-Font_Ko.zip`을 [서비스 설정 에셋](../Assets/04_Resources/ServiceSettings.asset)에 적은 환경별 CDN 폴더의 `<플랫폼>/Font_Ko/` 아래에 그대로 올린다. 게임 데이터 팩과 같은 CDN 폴더를 쓴다.

| 순서 | 동작 |
|---|---|
| 1 | 카탈로그 확인 뒤 `EnsureLanguageFont`가 고른 언어의 팩이 기기에 있는지 본다. |
| 2 | 없으면 `build.json`을 받아 플랫폼·팩 이름과 카탈로그 해시를 확인하고 ZIP을 받는다. 로딩 화면에 수신 비율을 표시한다. |
| 3 | ZIP에서 해당 팩 폴더의 카탈로그와 번들만 풀고, 카탈로그 해시가 `build.json`과 같을 때만 `ContentPacks/<플랫폼>/Font_Ko`에 설치한다. |
| 4 | 카탈로그를 다시 읽어 폰트를 불러오고 연결한다. |

- 팩이 이미 있으면 바로 폰트를 연결한다. CDN의 해시가 바뀌었으면 새 팩을 대기 폴더(`ContentPackStaging`)에 받아 두고 다음 시작 때 교체한다.
- 카탈로그에서 필수 폰트 팩을 거부하면 같은 버전의 파일도 다시 받는다. 팩이 없는데 받지 못하거나 검증에 실패하면 로딩을 넘기지 않고 다시 시도 버튼을 보여 준다. CDN을 쓰지 않는 `dev` 앱이거나 CDN 주소가 비어 있거나 팩을 쓰지 않는 플랫폼에서는 기다리지 않고, 읽을 수 있는 폰트가 없으면 기본 언어로 계속한다.
- CDN을 쓰는 빌드는 ZIP을 기기의 `Application.persistentDataPath`에 직접 풀어도 같은 팩으로 읽는다. `dev` 앱은 기기에 설치된 팩을 읽지 않고 앱에 포함한 콘텐츠만 쓴다.
- 내려받기는 `dev_cdn`·`alpha`·`live`로 빌드한 Android와 iOS 앱에서만 한다. `dev` 앱은 CDN을 쓰지 않는다. 빌드 도구가 `dev` 앱에만 `Font_Ko` 그룹을 포함시키므로 앱에 든 폰트를 주소로 바로 읽는다. [빌드 환경](MOBILE-BUILD.md#앱-정보와-접속-환경)
