---
name: add-field-skin
description: 로비 디펜스 전장 스킨 추가, 테마별 배경 시안 제작·비교, 이전 시안 확정 후 Unity LobbyFieldSkin 에셋과 Addressables 등록에 사용한다. 여러 시안을 보여 주고 사용자가 고른 사양만 신규 스킨으로 만든다. 단순 장착 변경이나 결제 구현은 제외한다.
---

# 전장 스킨 추가

작업 단위는 스킨 ID 하나와 시안 회차 하나다. **사용자가 확정하기 전에는 실제 프로젝트의 `Client`를 수정하지 않는다.** 이미 제시한 시안의 번호를 지목하면 해당 회차를 찾아 곧바로 확정 단계로 이어간다. 시안을 다시 보여 달라는 요청은 같은 파일을 사용한다.

## 1. 제작 기준과 회차

- 저장소 루트에서 [작업 규칙](../../AGENTS.md), [이미지 생성과 시안 선택](../../../Client/docs/DEVELOPMENT.md#이미지-생성과-시안-선택), [스킨 규격](../../../Client/docs/ART-STYLE.md#전장-스킨-추가), [교체 규칙](../../../Client/docs/LOBBY-DEFENSE.md#전장-배경-스킨)을 확인한다. [기본 묶음](../../../Client/Assets/04_Resources/LobbyFieldBrook.asset)과 [렌더러](../../../Client/Assets/02_Scripts/Lobby/LobbyMeadowImage.cs)의 실제 분할 위치를 대조한다.
- 테마·계절·분위기·참고 이미지 등 사용자가 지정한 조건을 유지한다. 테마가 열려 있으면 서로 다른 5개 이상의 방향을 제안해 실제 이미지까지 제작한다. 지정한 테마가 있으면 그 안에서 소재·구조·색·광원을 구분한다.
- 이미 보유한 ID와 주소를 먼저 검색한다. 미지정이면 짧은 고유 영문 ID를 정해 시안과 함께 알린다. 아래 `moon_garden`은 예시다. [실행 도구](scripts/skin.py)는 Python 3.9 이상에서 표준 라이브러리만 사용한다.

```sh
python3 -B AI/Skills/add-field-skin/scripts/skin.py init moon_garden --count 5
```

출력된 회차 경로를 이후 명령의 `$ROUND`로 사용한다. 경로는 `build/Design/FieldSkin-<ID>-v<회차>`이며 이전 회차를 보존한다. `round.json`의 `Options`는 1부터 순서대로 번호를 매긴다. 각 항목의 `Title`, `Notes`에 이름, 특징, 생성 조건과 공용 이미지 재사용 여부를 기록한다. `Upper`, `Lower`는 실제 여백에 곱할 `#RRGGBB` 색이다.

## 2. 같은 조건으로 시안 만들기

[원본 이미지 폴더](../../../Client/Assets/04_Resources/Images)에서 아래 기준 원화와 `LobbyNavigation.png`, `LobbyPlaceIcon.png`, `LobbyArcher8Way.png`, [유닛 크기 비교](../../../Client/docs/art/lobby-units/Puzzle-unit-scale.png)를 직접 열어 본다. 이미지 생성 도구에 최신 원본과 사용자 레퍼런스를 첨부한다. 실제 아이콘과 유닛은 스타일·크기 기준으로 사용하고 배경에 그려 넣지 않는다.

각 번호의 `source/01/` 같은 폴더에 아래 세 PNG를 준비한다. 텍스처는 독립 파일로 만들고 확정 전에도 실제 조합으로 비교한다. 공용 지면을 그대로 쓰는 안은 해당 원본을 복사한다. 기본 임포터에서 축소되지 않도록 배경과 아틀라스는 가로 2048px 이하, 발판은 512px 이하로 준비한다.

| 파일 | 원본 | 제작 기준 |
|---|---|---|
| `Background.png` | `LobbyBrookMeadow.png` | 1536×1024 기준 3∶2. 바탕 영역 (174,230)~(1316,788)은 저대비로 비운다. 왼쪽 입구와 오른쪽 출구는 높이 532에 한 번씩 둔다. 위아래 울타리 기둥 간격과 양옆 반복 지형의 경계를 유지한다. |
| `Terrain.png` | `LobbyTerrain.png` | 512×256 기준 4열×2행. 왼쪽 두 열은 빈칸, 오른쪽 두 열은 점유 칸이다. 왼쪽 아래 흰 표본 영역을 보존해 경로와 선택 표시가 변색되지 않게 한다. |
| `Ground.png` | `LobbyBrookGround.png` | 정사각형 투명 배경의 단일 발판. 점유 칸과 같은 재질로 만들고 캐릭터 발과 트랩을 가리지 않게 한다. |

프롬프트에는 공통 구도, 실제 화면 크기, 테마별 재질과 형태, 확인한 광원, 글자·UI·격자·캐릭터 제외 조건을 담는다. 파일을 열어 비율·알파·유닛 가독성·테두리 접합을 검사한다. 원본을 임의로 늘이거나 잘라서 맞추지 않는다.

## 3. 실제 화면 비교와 선택

1. 아래 `prepare`로 원본과 사양을 기록한다. [미리보기 템플릿](assets/FieldSkinPreview.cs.template)을 **격리한 프로젝트 사본**의 `Client/Assets/FieldSkinPreview.cs`로 복사한다. 같은 어셈블리의 부분 클래스를 쓰므로 `Editor/` 밖에 둔다. 사본은 현재 Client의 Assets, Packages, ProjectSettings를 포함해야 한다. 원본과 Library를 공유하지 않는다.
2. `$UNITY`는 [지정 버전](../../../Client/ProjectSettings/ProjectVersion.txt)의 실행 파일, `$COPY`는 사본의 루트다. 경로는 모두 절대 경로로 전달한다. 로비 진입 전 [계정 응답](../../../Server/README.md#플레이-테스트)을 확인한다. 편집기에서 임시 보드와 카드를 사용하며 게임 계정에 배치 요청을 보내지 않는다. GPU 렌더링을 위해 `-nographics`를 사용하지 않는다.

```sh
python3 -B AI/Skills/add-field-skin/scripts/skin.py prepare "$ROUND"
"$UNITY" -batchmode -quit -projectPath "$COPY/Client" -executeMethod LobbyNavigation.RenderFieldSkins -fieldSkinRound "$ROUND" -logFile "$ROUND/preview.log"
python3 -B AI/Skills/add-field-skin/scripts/skin.py review "$ROUND"
```

3. Unity 종료 코드 0과 `FIELD_SKIN_PREVIEWS_OK` 및 시안 수를 확인한 뒤 `review`를 실행한다. PNG 세트의 크기와 해시가 `reviewed.json`에 기록된다. Unity 실행이 불가능하면 같은 원화·아이콘·유닛·실제 배율로 모의 화면을 구성하고 그 한계를 명시한다. 실제 Unity 검증으로 보고하지 않는다.
4. `Lobby/01.png`는 20×10 일반 로비, `Bridge/01.png`와 `Gate/01.png`는 30×15 입구와 최대 확대 출구다. 모든 번호에서 800×1422 화면을 직접 확인한다. 반복 이음새, 발판·격자 정렬, 경로 가독성에 문제가 있으면 새 회차로 수정한다.
5. [시안 보여주기](../present-design-options/SKILL.md)에 따라 실제 이미지와 개별 번호가 보이는 폴더를 연다. macOS에서는 `open "$ROUND/Lobby/01.png"`와 `open -R "$ROUND/Lobby/01.png"`를 사용한다. 번호·제목·특징과 실제 이미지, 확대 화면 및 폴더 링크를 제공한다.
6. **확정 번호를 묻고 기다린다.** 추천, 무응답, 수정 요청은 확정으로 간주하지 않는다. “2번 다리와 4번 바닥을 합쳐줘”처럼 새 조합이면 새 회차에 변경 결과를 보여 주고 그 사양을 확인받는다. 이미 확정한 번호는 다시 묻지 않는다.

## 4. 확정한 한 묶음만 등록

대화와 `reviewed.json`을 대조해 회차, 번호, ID가 일치하는지 확인한다. `$CHOICE`에는 사용자가 확정한 번호를 넣는다. 확정 원본을 재생성하지 않는다. 도구가 기존 ID·주소·경로 충돌이나 사양 변경을 감지하면 덮어쓰지 않는다. 과거 시안을 지목했는데 기록이 없으면 기존 이미지와 당시 사양을 먼저 찾아 복원한다. 시각적으로 달라지는 부분만 다시 확인받는다.

```sh
python3 -B AI/Skills/add-field-skin/scripts/skin.py install "$ROUND" --confirmed "$CHOICE"
```

- `Client/Assets/04_Resources/LobbyField_<ID>.asset`, 필요한 새 PNG와 임포트 메타데이터, `BuildIn_Resource`의 `LobbyFieldSkin/<ID>` 한 건을 확인한다. 기본 원본과 같은 이미지는 기존 참조를 재사용한다. 기본 스킨, 기존 상품, 장착 상태, 판매·보유권, 전투 판정은 유지한다.
- 등록 결과를 검증 사본에 동기화하고 같은 Unity 명령을 로그 이름만 `installed.log`로 바꿔 재실행한다. `reviewed.json`이 있으면 템플릿은 시안을 덮어쓰지 않고 참조 검사와 실제 주소 로드를 수행한다. 종료 코드 0, 참조 검사 통과, `FIELD_SKIN_INSTALLED_OK`와 해당 ID를 확인한다.
- [교체 검증](../../../Client/docs/LOBBY-VERIFICATION.md#단계별-통과-기준)에 따라 로비에서 교체, 확대 중 위치·선택 유지, 배틀 전장의 발판을 확인한다. [아트 문서](../../../Client/docs/ART-STYLE.md#전장-스킨-추가)에 새 스킨 ID와 실제 묶음·원본을 연결한다. 문서 검사와 diff를 확인하고 확정 시안, 에셋 경로, 주소, 검증 결과와 미실행 항목을 보고한다.
