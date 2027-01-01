# 모바일 빌드

[프로젝트 문서](README.md) · [구현 현황](IMPLEMENTATION.md) · [게임 시작 흐름](GAME-FLOW.md#스플래시)

## 로컬 실행

저장소의 `Client` 폴더에서 실행한다. 각 실행은 저장소 루트의 `build/` 아래 새 폴더를 만들고 시작할 때 경로를 출력한다. 이 폴더는 Git에 올리지 않는다.

C# 컴파일만 검사하려면 다음 명령을 사용한다. 검사 결과로 로컬 로그만 남는다.

```sh
python3 -B Tools/Build/mobile.py Android --compile-only
python3 -B Tools/Build/mobile.py iOS --compile-only
```

앱 파일이 필요하면 아래 명령 중 하나를 실행한다.

```sh
python3 -B Tools/Build/mobile.py Android
python3 -B Tools/Build/mobile.py iOS
```

| 대상 | 결과 | 사용 범위 |
|---|---|---|
| Android | `PuzleBattleGame.apk` | ARM64 기기에 설치하는 테스트용 APK. 기본은 디버그 서명이고 Windows에서 [USB 키스토어 서명](#android-usb-서명)을 선택할 수 있다. |
| iOS | `PuzleBattleGame-Xcode.zip` | 압축을 풀고 `Unity-iPhone.xcodeproj`에서 팀과 서명을 설정해 기기용 앱을 만들 수 있다. |
| iOS | `PuzleBattleGame-unsigned.zip` | Xcode가 실제 기기용 Release로 컴파일한 미서명 앱이다. iPhone에 바로 설치하거나 시뮬레이터에서 실행할 수 없다. |

현재 전달 범위는 빌드 파일까지다. AAB 생성, iOS 배포 서명, IPA 내보내기와 스토어 업로드는 포함하지 않는다. [App Store Connect API](https://developer.apple.com/help/app-store-connect/get-started/app-store-connect-api/)의 `.p8` 키는 USB의 `D:\BattlePuzzleGame_Key\AppStoreConnect\`에 보관한다. 게임 서버와 Unity 빌드는 이 폴더를 읽지 않는다.

각 결과 폴더의 `build.json`에 플랫폼, 접속 환경, 앱 식별자, 빌드 번호, Unity 버전과 `sourceSha256`을 기록한다. 두 플랫폼의 해시가 같으면 임포트 전 임시 프로젝트의 파일 경로와 내용이 같다. 플랫폼별 빌드 옵션이나 설치된 SDK는 해시에 포함하지 않는다.

Android 빌드 프로필은 전역 씬 목록을 사용한다. [Unity IAP](../Packages/manifest.json)의 [Android 스토어](../Assets/Resources/BillingMode.json)는 Google Play로 지정했다. 실제 결제 처리는 이번 설정에 포함되지 않는다.

## Android USB 서명

1. USB 루트의 `BattlePuzzleGame_Key\Android` 폴더에 키스토어를 둔다. 업데이트에는 같은 키를 계속 사용한다. 키스토어의 암호화된 백업과 비밀번호를 따로 보관한다.
2. [공유 플레이어 설정](../ProjectSettings/ProjectSettings.asset)은 디버그 서명을 기본으로 한다. 에디터에서 직접 서명할 때는 **Edit → Project Settings → Player → Android → Publishing Settings**에서 **Custom Keystore**를 켜고 [Keystore Manager](https://docs.unity3d.com/6000.3/Documentation/Manual/android-keystore-manager.html)에서 기존 파일과 별칭을 선택한 뒤 비밀번호를 입력한다. PC별 경로와 서명 설정은 커밋에서 제외한다.
3. Windows 터미널에서 빌드할 때는 `Client` 폴더에서 `py -3 -B Tools/Build/mobile.py Android --usb-sign battlepuzzle`을 실행한다. 실제 별칭을 사용한다. 이동식 디스크의 위 폴더에서 `.keystore` 또는 `.jks`를 하나만 찾는다. Unity Hub 기본 설치 경로 또는 `UNITY_EDITOR`에 지정한 에디터의 Android Build Support와 SDK·NDK·OpenJDK를 사용한다.
4. 임시 프로젝트의 APK 빌드가 끝나면 터미널에서 키스토어와 키 비밀번호를 입력한다. 두 값이 같으면 두 번째 입력에서 Enter를 누른다. `apksigner`가 표준 입력으로만 비밀번호를 받아 APK를 다시 서명하고 검증한다. 실패 시 APK를 배포 폴더로 복사하지 않는다. `build.json`의 `signing`은 `usb` 또는 `debug`다. 옵션 없는 명령줄 빌드와 CI는 USB를 읽지 않는다.

## Mac 준비

- Git, Python 3.9 이상, [프로젝트 버전](../ProjectSettings/ProjectVersion.txt)과 일치하고 실행 가능한 Unity 에디터가 필요하다. 에디터 기본 경로는 `/Applications/Unity/Hub/Editor/<버전>/Unity.app/Contents/MacOS/Unity`다. 다른 경로에서는 `UNITY_EDITOR`에 실행 파일의 절대 경로를 지정한다.
- 컴파일 검사에는 해당 플랫폼의 Unity Build Support가 필요하다. 앱을 만들 때는 Android에 SDK, NDK, OpenJDK가 필요하고 iOS에 기기용 SDK가 설치된 Xcode가 필요하다. `xcrun --sdk iphoneos --show-sdk-path`로 확인한다.
- 처음 빌드할 때는 [의존 패키지](../Packages/manifest.json)를 받을 수 있어야 한다. 플랫폼마다 별도 임시 프로젝트를 만들므로 에디터에서 열어 둔 원본의 설정과 캐시를 변경하지 않는다.

## GitHub Actions

신뢰하는 브랜치 전용 Mac 러너에 위 도구를 준비하고 `self-hosted`, `macOS`, `unity-mobile` 레이블을 지정한다. 두 워크플로 모두 `Develop`, `main`에서 실행하며, 기본 브랜치에 반영하면 수동 실행 메뉴를 사용할 수 있다.

| 워크플로 | 실행 시점 | 결과 |
|---|---|---|
| [Mobile CI](../../.github/workflows/mobile-ci.yml) | `Client/Assets/`, `Client/Packages/`, `Client/ProjectSettings/`, `Client/Tools/Build/` 또는 CI 워크플로 변경을 푸시하거나 수동 실행 | Android와 iOS의 에디터·플레이어 C# 컴파일 성공 여부를 표시한다. 같은 브랜치에서 새 검사가 시작되면 이전 검사를 취소한다. |
| [Mobile CD](../../.github/workflows/mobile.yml) | **Actions → Mobile CD → Run workflow**에서 브랜치와 `Both`, `Android`, `iOS` 중 하나를 선택 | `pack`을 비우면 앱을, 그룹명을 입력하면 해당 팩만 빌드한다. 실행 요약의 **Artifacts**에서 성공한 플랫폼별 결과와 `build.json`을 14일간 받을 수 있다. |

CI는 플레이어에서만 활성화되는 코드까지 검사한다. Addressables 빌드, IL2CPP 변환, 네이티브 컴파일과 패키징 오류는 CD에서 확인한다. CI 성공 후에도 CD는 수동으로 시작한다. 두 워크플로 모두 원본 로그를 업로드하지 않는다.

## 독립 콘텐츠 팩

기존 [Addressables 그룹](../Assets/AddressableAssetsData/AssetGroups) 하나를 앱과 별도로 빌드한다. 기존 그룹 구성과 기본 앱의 내장 콘텐츠는 유지한다. 아래 그룹은 실행 예시다.

```sh
python3 -B Tools/Build/mobile.py Android --pack BuildIn_Document
python3 -B Tools/Build/mobile.py iOS --pack GameData
```

- `--pack`은 영문자·숫자로 시작하고 영문자·숫자·밑줄·하이픈으로 구성한 1~80자 그룹명을 받는다. 빈 그룹이나 번들 스키마가 없는 그룹은 실패한다.
- 임시 프로젝트에서 선택한 그룹만 활성화한다. 그룹이 참조하는 의존 에셋은 번들에 포함될 수 있다. APK 생성과 Xcode 빌드는 생략한다.
- `<플랫폼>-<그룹>.zip` 안에 `ContentPacks/<플랫폼>/<그룹>/catalog.bin`, `catalog.hash`, `*.bundle`이 있다. 함께 제공하는 `build.json`의 `pack`과 `catalogHash`로 팩을 구분한다.
- 팩 로더를 포함한 앱을 종료한 상태에서 일치하는 플랫폼의 ZIP을 `Application.persistentDataPath` 기준으로 풀면 다음 시작 시 읽는다. 그룹 폴더명은 유지한다. 이전 앱에는 로더가 없으므로 최초 한 번은 새 앱이 필요하다.
- 첫 로비 진입 전 설치된 그룹별 카탈로그를 연다. 같은 주소와 타입은 팩을 우선하고 나머지는 기존 조회 경로를 쓴다. 팩 사이에 같은 주소를 등록하지 않는다.
- 설치 도중 앱을 실행하거나 세션 중 파일을 교체하지 않는다. 카탈로그나 해시가 비어 있거나 참조 번들이 누락된 팩은 경고 후 건너뛰고 기존 주소 조회를 유지한다. 언어 폰트 팩은 [CDN에서 받아 설치](LOCALIZATION.md#폰트-팩-배포와-설치)하고, 게임 데이터 XML을 담은 `GameData` 팩은 [서비스 설정 에셋](../Assets/04_Resources/ServiceSettings.asset)에서 고른 환경의 CDN 폴더(`dev`·`alpha`·`live`) 아래 같은 경로 규칙으로 올리면 [로딩 화면에서 카탈로그를 열기 전에 받아 동기화](DATA.md#데이터-흐름)한다. 그 밖의 팩의 서버 목록 수신과 자동 설치는 이번 범위에 포함하지 않는다.

## 앱 정보와 접속 환경

- 접속 환경은 `--env dev|dev_cdn|alpha|live`로 고르며 기본은 `dev`다. `dev` 앱은 CDN에서 팩을 받지 않고 기기에 설치된 팩도 읽지 않으며, CDN 전용 그룹(`Font_Ko`)을 앱에 포함해 어드레서블로 직접 읽는다. `dev_cdn` 앱은 `dev`와 같은 서버·CDN 주소를 쓰되 `alpha`·`live`처럼 이 그룹을 빼고 CDN 팩으로 받는다. 임시 프로젝트의 [서비스 설정 에셋](../Assets/04_Resources/ServiceSettings.asset)과 CDN 전용 그룹의 빌드 포함 여부만 바꾸므로 원본 파일은 유지되고, 선택한 환경은 `build.json`의 `environment`와 결과 폴더 이름에 남는다. CD는 **Run workflow**의 `environment`로 고른다. 팩 내용은 환경과 무관하므로 같은 팩을 CDN의 `dev`·`alpha`·`live` 폴더 중 배포할 곳에 올린다. Dev가 아닌 환경에 서버 주소가 없으면 빌드 때 경고하고, 앱은 로컬 서버로 넘어가지 않고 안내 문구에서 멈춘다. CD의 `live`는 `main`에서만 빌드한다. 데이터를 바꿀 때는 CDN 팩과 서버를 먼저 맞춘 뒤 앱을 배포하며, 새로 설치한 앱은 이전 앱이 받아 둔 `GameData` 팩을 지우고 다시 받는다.
- `python3 -B Tools/Build/cdn.py GameData --env dev`는 두 플랫폼의 팩을 빌드해 저장소 루트의 `cdn/<환경>/<플랫폼>/<팩>/`에 `build.json`과 ZIP을 둔다([cdn.py](../Tools/Build/cdn.py)). 이 폴더는 Git에 올리지 않으며 S3 버킷 루트에 같은 경로로 그대로 올린다. `--env dev alpha live`처럼 여러 환경을, `--platform Android`로 한 플랫폼만 고를 수 있다.
- 앱 버전은 [PlayerSettings](../ProjectSettings/ProjectSettings.asset)의 `bundleVersion`을 유지한다. 빌드 번호는 로컬에서 기본 1이며 `--number 42`처럼 지정할 수 있다. CD는 두 플랫폼에 동일한 `GITHUB_RUN_NUMBER`를 사용한다. 같은 실행을 재시도하면 번호가 유지된다.
- 모바일 식별자 기본값은 테스트용 `com.puzlebattle.game`이다. 로컬 `--app-id` 또는 GitHub 저장소 변수 `MOBILE_APP_ID`로 바꾼다. 모바일 앱 이름은 `PuzleBattleGame`이다.
- 두 플랫폼 모두 `--env`로 환경을 선택하고 서버·CDN 주소는 해당 환경의 에셋 값으로 정한다. URL을 직접 전달하는 빌드 옵션은 없다. [Main.ReadBuildEnvironment](../Assets/02_Scripts/Manager/Main.cs)가 플랫폼·앱 버전·빌드 종류를 읽는다. [서버·CDN 주소 수신](GAME-FLOW.md#스플래시)은 별도 연동 항목이다.
- **실기기 연결**　기본 Dev 주소 `localhost:7777`은 기기 자신을 가리킨다. [PC 서버](../../Server/Program.cs)는 루프백만 사용한다. Android USB 디버깅 환경에서는 [계정 응답](../../Server/README.md#플레이-테스트)을 먼저 확인하고 `adb reverse tcp:7777 tcp:7777`을 실행한다. `adb reverse --list`에서 연결을 확인한 뒤 앱의 로비 진입과 계정 표시를 검사한다. 종료 후 `adb reverse --remove tcp:7777`로 해제한다. iOS는 기기에서 접근 가능한 테스트 서버 URL이 필요하다. 두 플랫폼의 실기기 검증은 남아 있다.

## 콘텐츠와 C# 매핑

| 단계 | 구현 | 검증 내용 |
|---|---|---|
| 입력 준비 | [mobile.py](../Tools/Build/mobile.py)의 `build_directory`, `snapshot`, `build` | Git 관리 파일과 무시되지 않은 신규 파일을 현재 작업 트리에서 읽어 임시 프로젝트를 만든다. CI에서는 체크아웃한 버전을 사용한다. Windows에서는 종료 시 긴 경로의 패키지 캐시까지 정리한다. |
| C# 컴파일 | [MobileBuild.cs](../Tools/Build/MobileBuild.cs)의 `ValidateTarget`, `Compile` | Unity 버전과 플랫폼을 확인하고 `PlayerBuildInterface.CompilePlayerScripts`로 게임 어셈블리 생성을 확인한다. [실행 도구](../Tools/Build/mobile.py)의 `report_compile_errors`가 실패 시 C# 오류 위치와 번호를 표시한다. |
| 앱 빌드 | [MobileBuild.cs](../Tools/Build/MobileBuild.cs)의 `Run`, `GetScenes`, `ConfigurePlayer`, `BuildContent` | 임시 프로젝트의 `Assets/Editor`에서 실행한다. [활성 씬](../ProjectSettings/EditorBuildSettings.asset)의 시작 순서와 필수 씬 5개를 검사하고 Addressables와 플레이어 빌드 실패를 전파한다. |
| 그룹 단독 빌드 | [MobileBuild.cs](../Tools/Build/MobileBuild.cs)의 `Pack`, `PrepareSettings`, `VerifyPack` · [mobile.py](../Tools/Build/mobile.py)의 `archive_pack` | 생성한 카탈로그를 다시 열고 그룹의 주소와 팩 내부 번들 경로를 검사해 ZIP으로 묶는다. |
| 설치된 팩 조회 | [AssetManager.cs](../Assets/02_Scripts/Manager/AssetManager.cs)의 `LoadInstalledPacks`, `OpenPackCatalog`, `CountValidPackBundles`, `LoadFromCatalog` | 팩별 설치 경로를 연결해 번들 위치와 크기를 검사하고 씬을 이동해도 카탈로그를 유지한다. |
| 산출물 | [mobile.py](../Tools/Build/mobile.py)의 `usb_keystore`, `select_keystore`, `sign_apk`, `verify_apk`, `build_ios`, `verify_content` | 선택한 USB 서명과 APK 무결성·ARM64 라이브러리, Xcode 빌드 결과·앱 정보·실행 파일을 확인한다. 양쪽 모두 같은 aa 폴더에 설정·카탈로그·해시·로컬 번들이 있고 비어 있지 않아야 한다. |

실패하면 출력 폴더의 `unity.log`와 iOS의 `xcode.log`에서 해당 단계의 오류를 확인한다. [도구 테스트](../Tools/Build/test_mobile.py)는 `python3 -B -m unittest discover -s Tools/Build -v`로 별도 실행할 수 있다.
