# Blender 연동과 전장 캐릭터 개선 작업 계획서

[프로젝트 문서](README.md) · [로비 방어전](LOBBY-DEFENSE.md) · [유닛 원화 기준](ART-STYLE.md) · [구현 현황](IMPLEMENTATION.md)

## 목표와 현재 범위

공격 몬스터를 새로 만들 때는 [꼬마 해적단 원화와 프롬프트 사용법](ART-STYLE.md#꼬마-해적단을-추가할-때)을 먼저 확인한다.

전장 32~40px에서 유닛의 역할과 공격 방향을 알아보고, 카드 초상 90px에서 표정과 장비가 선명하게 보이도록 한다. 모델링과 렌더링은 제작 PC에서 진행한다. 게임에는 기존 2D 시트와 Unity 애니메이션을 사용한다.

- **완료**　Unity 편집기에서 Blender Python API 연결을 확인하고, 저장된 모델의 구성과 한 프레임을 검사할 수 있다.
- **방울펭귄**　[그림책 5번](../../Design/PenguinBubble/05-SoftCartoon/05.png)의 색과 명암을 [로비에서 비교](../../Design/PenguinBubble/06-LobbyCheck/index.html)한 뒤 [게임 시트](../Assets/Resources/Texture/LobbyRoster/PenguinBubble.png)에 반영했다. [Blender 모델](../../Design/PenguinBubble/PenguinBubble.blend)은 이전 비교 시안으로 보관한다.
- **변경하지 않는 영역**　전투 판정, 발사 시점, 카드 능력치, 서버와 리플레이 데이터는 그대로 둔다.

## 꼬마 해적단 모델과 시트 재출력

[Blender 원본](../Tools/Blender/Pirates/LittlePirates.blend)에는 기본 4종과 후속 15종을 번호순 컬렉션으로 담았다. [남동 걷기와 전장 크기 비교](art/pirates/Blender-Crew.png)에서 장비와 표정을 확인한다. [로비·대전](LOBBY-DEFENSE.md#배치-캐릭터와-등불유령)에서 렌더 시트를 사용한다. 원본 파일을 열거나 재출력해도 게임 리소스는 자동으로 바뀌지 않는다.

- 머리, 몸통, 손, 발, 장비는 부모 오브젝트의 키로 움직인다. 카메라와 조명은 선택한 캐릭터로 이동한다. 타임라인은 방향별 대표 자세를 모은 것으로 연속 재생용 동작은 별도로 만든다.
- 시트 출력 후 [게임 텍스처 폴더](../Assets/Resources/Texture/LobbyRoster/)에서 등불유령은 `GhostLantern.png`, 나머지는 `Pirate` 뒤에 번호를 뺀 이름을 붙인 PNG로 교체한다. 병사는 `PirateCutlass`, 호위병은 `PirateHelm`이다. [로비 배우](../Assets/02_Scripts/Lobby/LobbyRaiderView.cs)가 방향과 자세를 고르고, 등불유령은 기존 프리팹의 애니메이션을 쓴다. 해적 18장의 원본과 모바일 시트는 2048×1024로 유지한다. PC는 Standalone에만 1024×512 BC7을 적용하고 읽기/쓰기는 끈다.
- 캐릭터 번호가 1부터 시작할 때 첫 프레임은 `(번호 - 1) × 32 + 1`이다. 정찰병 1–32, 병사 33–64, 호위병 65–96, 등불유령 97–128, 화약 부대부터 왕의 근위대까지 129–608이다. 각 8칸은 남·남동·동·북동·북·북서·서·남서 순서다. 4개 행은 대기·걷기·공격·특수 순서다.
- 새 모델은 [생성기](../Tools/Blender/Pirates/build.py)의 `CREW` 끝에 넣는다. `costume`, `prop`, `torso`, `pirate`에서 장비와 자세를 설정하고 [미리보기](../Tools/Blender/Pirates/preview.html)의 캐릭터 이름과 부대 구성을 맞춘다. 기존 작업을 보존하려면 새 폴더로 출력하고 수동 편집한 모델과 비교한다.

저장소 루트에서 아래 명령을 실행한다. `BLENDER_PATH`는 Blender 실행 파일 경로다. [구도 검사](../Tools/Blender/Pirates/check.py)는 메시와 곡선의 카메라 투영 범위를 검사한다. [시트 출력기](../Tools/Blender/Pirates/pack.py)는 빈 칸과 가장자리, 투명도 및 저장 후 픽셀 값을 검증한다.

```powershell
$tool = 'Client/Tools/Blender/Pirates'
$model = "$tool/LittlePirates.blend"
$out = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
$run = @('-b', '--disable-autoexec', $model, '--python-exit-code', '1')
& $env:BLENDER_PATH @run --python "$tool/check.py"
if ($LASTEXITCODE) { throw '구도 검사 실패' }
& $env:BLENDER_PATH @run --python "$tool/build.py" -- "$out/frames" --reuse --all --size 256 --samples 10
if ($LASTEXITCODE) { throw '렌더 실패' }
& $env:BLENDER_PATH @run --python "$tool/pack.py" -- "$out/frames" "$out/sheets"
if ($LASTEXITCODE) { throw '시트 검사 실패' }
Copy-Item -LiteralPath "$tool/preview.html" -Destination $out.FullName
Invoke-Item -LiteralPath "$out/preview.html"
```

모델 자체를 재생성할 때는 `& $env:BLENDER_PATH -b --factory-startup --disable-autoexec --python-exit-code 1 --python "$tool/build.py" -- "$out"`을 실행한다. 위 명령의 `$model`을 새 폴더의 `LittlePirates.blend`로 바꾸고 `$run`부터 다시 실행한다. 기존 모델의 한 장만 확인할 때는 렌더 명령에서 `--all` 대신 `--frames 10`처럼 프레임 번호를 지정한다.

## 편집기에서 사용하기

검증 환경은 Windows x64, Unity 6000.3.28f1, [Blender 4.5 LTS](https://download.blender.org/release/Blender4.5/)의 4.5.16이다. 다른 PC에서는 Blender를 설치하거나 공식 ZIP을 풀고 다음 순서로 확인한다. 별도 Python 패키지는 필요 없다.

1. Unity에서 `Client`를 열고 스크립트 컴파일이 끝나면 **Tools → Blender → 연결 확인**을 누른다. Console의 `blender`와 `background` 값을 확인한다.
2. 자동으로 찾지 못하면 **실행 파일 지정**에서 `blender.exe`를 고른다. 지정 경로는 이 PC의 EditorPrefs에만 저장한다. 탐색 순서는 지정 파일, 환경 변수 `BLENDER_PATH`, 아래 두 Windows 경로다.
   - `%LOCALAPPDATA%\Programs\Blender Foundation\blender-4.5.16-windows-x64\blender.exe`
   - `%ProgramFiles%\Blender Foundation\Blender 4.5\blender.exe`
3. **캐릭터 파일 검사**에서 신뢰할 수 있는 `.blend`를 선택한다. Console에서 현재 씬, 저장된 프레임, 활성 카메라, 씬의 메시·뼈대 오브젝트 수와 파일의 액션 목록을 확인한다.
4. **현재 프레임 미리보기**에서 원본을 선택한다. 저장된 활성 카메라로 한 장을 렌더링한다. 카메라가 없는 파일은 검사만 가능하다. 편집 중인 Blender의 변경 사항을 보려면 먼저 저장한다.
5. 미리보기 창에서 원본·전장 32·전장 40·초상 90을 전환한다. 선택한 픽셀 수는 이미지의 긴 변 기준이며 창이 작으면 축소한다. **PNG 위치 열기**로 결과 폴더를 확인한다.

작업별 결과는 `Client/Library/BlenderBridge/<작업 ID>/report.json`과 `preview.png`에 남는다. 확인·검사 작업에는 PNG가 없다. 결과 폴더는 재생성할 수 있다. 원본을 저장하거나 게임 에셋을 자동으로 덮어쓰지 않는다.

미리보기는 CPU Cycles 8샘플, 긴 변 최대 512px, 투명 배경 RGBA PNG를 사용한다. 컴포지터와 시퀀서는 제외하므로 최종 재질·광원은 제작용 렌더와 비교해야 한다. 모델에 포함된 스크립트의 자동 실행은 끈다. 작업 중에는 중복 실행을 막고 **작업 취소**를 제공한다. 확인·검사 60초, 미리보기 180초를 넘기면 해당 프로세스를 종료한다.

## 콘텐츠와 C# 매핑

| 확인할 내용 | 구현 | 진입점 |
|---|---|---|
| 메뉴, 경로 선택, 프로세스 수명과 결과 | [BlenderBridge.cs](../Assets/02_Scripts/Editor/BlenderBridge.cs) | `Check`, `Inspect`, `Preview`, `Run`, `Poll`, `Stop` |
| 임시 PNG 표시·크기 전환·해제 | [BlenderPreview.cs](../Assets/02_Scripts/Editor/BlenderPreview.cs) | `ShowFrame`, `OnGUI`, `ReleaseFrame` |
| 모델 검사·단일 렌더 | [character_bridge.py](../Tools/Blender/character_bridge.py) | `main`, `render_preview` |
| 회귀 검사 | [test_character_bridge.py](../Tools/Blender/test_character_bridge.py) | `CharacterBridgeTests` |
| 게임의 8방향과 동작 선택 | [LobbyDefenseView.cs](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [LobbyUnitRig.cs](../Assets/02_Scripts/Lobby/LobbyUnitRig.cs) | `ShowUnit`, `PoseState`, `AnimateRabbit`, `Load` |
| 방울펭귄 사격과 대기 중 점프 | [유닛 동작](../Assets/02_Scripts/Lobby/LobbyDefenseView.cs) · [로비](../Assets/02_Scripts/Lobby/LobbyDefenseView.Combat.cs) · [배틀](../Assets/02_Scripts/Battle/BattleSummonFieldView.cs) · [물방울](../Assets/02_Scripts/Battle/BattleHitGraphic.cs) | `AnimateShot`, `BeginEffect`, `ShowBubble`, `DrawBubble`, `AnimateIdlePenguins` · [공통 높이](../Assets/02_Scripts/Lobby/LobbyUnitRig.cs) `PenguinJumpHeight` |

## 방울펭귄 게임 시트 재출력

[방향별 원화](../../Design/PenguinBubble/07-Storybook/)의 남·남동·동·북동·북 5장과 [동쪽 걷기](../../Design/PenguinBubble/07-Storybook/E-Walk.png)를 [출력기](../../Design/PenguinBubble/07-Storybook/pack.cjs)로 묶는다. 서쪽 세 방향은 반전하고, 256px 칸마다 발을 위에서 245px에 맞춘다. [동작 미리보기](../../Design/PenguinBubble/index.html)에서 게임 시트의 방향과 동작을 선택한다.

Chrome과 Node.js가 있는 환경에서 저장소 루트 기준으로 실행한다. `playwright-core`가 이미 설치돼 있으면 첫 두 줄은 생략한다. 출력기는 32칸의 여백과 불투명 영역을 검사한다. 출력 후 [현재 게임 시트](../Assets/Resources/Texture/LobbyRoster/PenguinBubble.png)와 대조한다.

```powershell
npm install --prefix "$env:TEMP/penguin-tools" playwright-core@1.66.1
$env:NODE_PATH = "$env:TEMP/penguin-tools/node_modules"
node Design/PenguinBubble/07-Storybook/pack.cjs "$env:TEMP/PenguinBubble.png"
```

[공격 자세](../Assets/Resources/Animation/LobbyRoster/Attack_SE.anim)가 나타나는 0.16초에 총구에서 물방울이 출발해 0.48초에 착탄한다. 총구가 바뀌면 클립의 발 피벗·회전·크기를 반영해 `BattleHitGraphic.BubbleTips`와 [미리보기](../../Design/PenguinBubble/preview.js)의 `tips`를 함께 맞춘다.

[방울펭귄과 등불유령 녹화](../../Design/PenguinBubble/07-Storybook/IdleAttack.mp4)는 Unity 6000.3.14f1 복사본의 게임 뷰를 800×1422로 기록했다. 테스트용 로비에서 자동 배치와 입력으로 중앙의 처치 사격(7초), 오른쪽 위의 대기 점프(13초), 상세 초상 클릭(18초), 돋보기 사격(20초)을 확인했다. 24초부터는 거북이 벽의 빈칸으로 우회하는 등불유령과 완전히 막힌 벽을 공격하는 등불유령을 비교한다.

점프와 사격을 분리하기 전의 [그림책 펭귄 로비 녹화](../../Design/PenguinBubble/07-Storybook/Lobby.mp4)는 Unity 6000.3.14f1 복사본의 800×1422 게임 뷰를 초당 25프레임으로 기록했다. 테스트 계정으로 방울펭귄·불꽃여우·서리고양이를 자동 배치하고 전장을 확대했다. 7초대에 [마무리 사격](../../Design/PenguinBubble/07-Storybook/Finish.png)이 나온다.

[이전 실크햇 원화](../../Design/PenguinBubble/07-Storybook/Previous.png)는 Unity 6000.3.14f1에서 [기본 배율](../../Design/PenguinBubble/Final/Lobby.png)과 [아군 확대](../../Design/PenguinBubble/Final/Team.png)를 확인했다. [로비 녹화](../../Design/PenguinBubble/Final/UnityLobby.mp4)는 첫 웨이브에 펭귄을 한 장 배치하고 초당 25프레임으로 진행한 화면이다. [마무리 사격 확대](../../Design/PenguinBubble/Final/BubbleSlow.mp4)는 0.5배속이다.

## 이전 Blender 시안 재출력

[시안](../../Design/PenguinBubble/index.html)의 부품을 [추출기](../../Design/PenguinBubble/export.cjs)로 옮겼다. 모델은 뼈대 없이 부모 오브젝트에 연결한 부품별 키로 움직인다. 프레임 1~8은 대기, 9~16은 걷기, 17~24는 공격, 25~32는 특수다. 각 행의 두 번째 프레임이 남동이다.

저장된 모델을 다시 렌더링하려면 아래 명령을 실행한다. `BLENDER_PATH`는 Blender 4.5 실행 파일의 경로다. [출력 스크립트](../../Design/PenguinBubble/build.py)는 투명 여백과 32칸의 내용을 확인한다.

```powershell
$out = New-Item -ItemType Directory -Path (Join-Path $env:TEMP ([guid]::NewGuid().ToString()))
& $env:BLENDER_PATH -b --disable-autoexec Design/PenguinBubble/PenguinBubble.blend --python-exit-code 1 --python Design/PenguinBubble/build.py -- $out.FullName sheet
```

시안부터 재생성할 때만 Chrome과 Node.js의 `playwright-core`를 준비한 후 같은 출력 폴더를 사용한다. 아래 명령은 출력 폴더에 새 모델을 만든다.

```powershell
node Design/PenguinBubble/export.cjs "$out/penguin.json"
& $env:BLENDER_PATH -b --factory-startup --disable-autoexec --python-exit-code 1 --python Design/PenguinBubble/build.py -- $out.FullName build sheet
```

## 제작 계획과 완료 기준

### 1. 방울펭귄 원화와 기준 화면 고정

- [방울펭귄 게임 시트](../Assets/Resources/Texture/LobbyRoster/PenguinBubble.png)와 [프리팹](../Assets/Resources/Prefab/LobbyRoster/PenguinBubble.prefab)을 기준으로 남동 대기·공격과 정면·측면·후면을 기록한다.
- 몸통 대비 얼굴 크기, 부리, 물방울 발사기, 접지점과 장비를 드는 손을 표시한다. 실제 로비와 대결에서 원본의 크기와 발사 시점, 프레임 시간과 메모리도 기록한다.
- [시안 선택 절차](DEVELOPMENT.md#이미지-생성과-시안-선택)에 따라 최소 5개 시안을 실제 표시 크기로 비교한다. 선택된 시안의 실루엣과 표식을 모델링 기준으로 확정한다.

### 2. 모델링과 리깅

- 제작 원본은 Unity의 Assets 밖에 보관한다. 머리·몸통·날개·발·발사기를 분리하고, 발 중앙을 기준점으로 둔다. 직교 카메라와 왼쪽 위 조명을 고정한다.
- 대기·걷기·공격·특수의 대표 포즈를 만든다. **남동 대기와 공격**부터 미리보기로 비교한다. 32px에서 부리와 발사기의 방향을 구분할 수 있고 90px에서 눈과 장비가 겹치지 않아야 한다.
- 공격을 준비·발사·반동으로 구분한다. 원본 [남동 공격 클립](../Assets/Resources/Animation/LobbyRoster/Attack_SE.anim)은 총 0.48초이며 0.16~0.35초에 공격 그림을 사용한다. 실제 투사체가 나오는 순간도 게임에서 별도로 대조한다.

### 3. 8방향 출력기와 시트 검증

- 조명·카메라를 유지한 채 모델을 45도씩 돌린다. 열 순서는 S, SE, E, NE, N, NW, W, SW이고 행 순서는 위부터 대기·걷기·공격·특수다.
- 한 칸 256×256, 총 2048×1024 RGBA 시트를 임시 경로에 만든다. 방향별 표식 반전, 빈 칸, 불투명 배경, 잘린 장비, 발 기준점 흔들림을 검토하고 통과한 결과만 가져온다.
- [캐릭터 방향 시트](../Assets/Resources/Texture/LobbyRoster)는 Android와 iOS 모두 최대 크기를 2048px로 지정해 한 칸을 원본 256×256으로 유지한다. Android는 ETC2 RGBA8, iOS는 ASTC 6×6으로 임포트한 뒤 윤곽과 색 번짐을 확인한다. 추가 자세가 필요하면 방울펭귄 전용 시트와 클립에서 먼저 시험한다.

### 4. Unity 적용과 확대 판단

- 공용 컨트롤러는 [카탈로그](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)의 일반 캐릭터 18종과 등불유령이 공유한다. 방울펭귄은 기존 프리팹의 전용 텍스처와 공용 클립을 유지하고 전용 텍스처의 그림을 바꾼다. 토끼 사수의 별도 시트 판정과 새싹거북의 파츠 리그는 별도 작업으로 남긴다.
- 로비·배치 확대·카드 상세·대결에서 방향 8개와 동작 4개를 점검한다. 재생 종료 후 방향 유지, 발 미끄러짐, 이웃 칸 침범과 효과 잘림이 없어야 한다.
- 같은 기기·같은 전장·같은 배치 수로 기존판과 후보의 프레임 시간, 드로우 콜, 텍스처 메모리를 비교한다. 원화와 수치를 함께 검토한 뒤 적용한다. 문제가 있으면 후보만 비활성화하고 기존 시트와 클립을 유지한다.
- 한 종의 검증이 끝나면 원거리·근접·방어 유닛별로 하나씩 확장해 리그 재사용 범위를 결정한다.

## 검증 명령

저장소 루트의 PowerShell에서 실행한다. 테스트는 Blender 기본 씬으로 임시 모델을 만들며 게임 에셋에 쓰지 않는다.

```powershell
$env:BLENDER_PATH = "$env:LOCALAPPDATA\Programs\Blender Foundation\blender-4.5.16-windows-x64\blender.exe"
py -3 -B Client/Tools/Blender/test_character_bridge.py -v
```

Unity를 닫은 프로젝트 사본에서 연결만 검증할 때는 다음 명령을 사용한다. 완료 후 편집기가 성공은 0, 실패는 1을 반환하므로 비동기 작업을 기다리는 동안 `-quit`을 붙이지 않는다.

```powershell
$unity = "$env:ProgramFiles\Unity\Hub\Editor\6000.3.28f1\Editor\Unity.exe"
& $unity -batchmode -nographics -projectPath (Resolve-Path Client).Path -executeMethod BlenderBridge.Check -logFile "$env:TEMP\BlenderCheck.log" | Out-Null
$LASTEXITCODE
```

[Blender 실행 옵션](https://docs.blender.org/manual/en/4.5/advanced/command_line/arguments.html) · [렌더 API](https://docs.blender.org/api/current/bpy.ops.render.html) · [Unity 편집기 메뉴](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/MenuItem.html)
