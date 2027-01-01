# 작업별 개발 규칙

[공통 작업 규칙](../../AI/AGENTS.md) · [작업 지도](MAP.md) · [리뷰 체크리스트](CONVENTIONS.md)

경로는 `Client/` 기준이다. [아키텍처](ARCHITECTURE.md)의 MVC 분리와 결정론을 유지한다.

## 코딩 규칙

### 파일 및 인코딩

- 새 C#은 UTF-8 BOM으로 저장한다. 설명과 주석은 한글로 쓰고 복잡한 로직·구조의 변경 의도를 남긴다.
- 모든 클래스와 함수(생성자·지역 함수 포함)에 XML 주석을 단다. 선언 위 전체 주석은 클래스 책임 4줄, 함수 동작과 매개변수 의미 2줄 이내로 쓴다.
  `/// <summary><paramref name="pos"/> 위치의 블럭을 제거한다.</summary>`

### 명명 규칙

| 대상 | 형식 |
|---|---|
| 클래스·메서드·공개 필드·구조체·열거형 | `PascalCase` |
| 인터페이스 | `I` + `PascalCase` |
| 비공개 필드 | `_camelCase` |
| 지역 변수·매개변수 | `camelCase` |

### 코드 스타일

- 주니어 개발자도 위에서 아래로 흐름을 따라갈 수 있게 변수와 함수 이름에 역할을 담는다. 복잡한 조건은 변수로 분리한다. 중첩 삼항식과 긴 체인은 조건문과 중간 변수로 푼다.
- 한 줄 제어문도 중괄호를 새 줄에 쓰는 Allman 스타일을 따른다. 스타일 교정 시 로직·호출·조건 결과를 유지한다.

### 명시적인 변수 타입

지역 변수·`foreach`·`out` 모두 `var` 대신 실제 타입을 쓴다. 기존 추론 타입을 그대로 명시해 오버로드·값 복사·동작을 보존한다.

[재화](ITEMS-AND-CURRENCIES.md)는 잔액·보상량·가격을 `ulong`으로 통일한다. 음수는 거절한다. 합산 전 여유량, 곱셈 전 최대 배수, 차감 전 잔액을 확인한다. 부호가 있는 증감 이력은 `decimal`로 기록한다. JSON과 UI에서도 실수나 더 작은 정수로 변환하지 않는다. 0, 기존 `int` 상한 초과, `ulong.MaxValue`와 초과 입력, 저장 후 복원을 검사한다. 점수·웨이브·단계·시간은 해당 규칙의 타입을 유지한다.

### 람다 및 null 처리

- 람다 본문은 빈 줄·주석·중괄호만 있는 줄을 빼고 3줄 이하다. 줄마다 한 문장만 쓰고 더 길면 이름 있는 메서드나 지역 함수로 분리한다.
- 단순 반환 메서드와 단순 접근자만 `=>`를 쓰고 분기·null 검사·여러 단계는 블록으로 쓴다. `??`·`?.`보다 명시적 검사와 `if`를 우선한다.
- 평가 순서, 콜백 시점, 캡처한 변수의 수명과 null 처리 결과를 유지한다.

### 에셋 및 리소스

- 스프라이트·TextAsset 등 데이터는 `Assets/04_Resources/`에 두고 Addressables에 등록한다. 예외로 [시작 영문 표](LOCALIZATION.md#문구-표)는 타이틀·로딩·공용 씬에 직접 연결하고 Addressables에서 제외한다. 프리팹은 `Assets/Resources/Prefab/`에만 두고 중복 등록하지 않는다.
- Resources는 Prefab·Texture·Animation·Font·Stage 등 타입별로 나눈다. 직접 참조로 빌드에 포함하는 비등록 텍스처는 `Resources/Texture/`에 둔다.
- 로드는 AssetManager의 `LoadAsset<T>`·`LoadAssetAsync<T>`, `LoadResource<T>`·`LoadGameObjectFromResources(Async)`만 쓴다. Addressables나 Resources를 직접 호출하지 않는다.
- 인게임 시각 요소는 `Ingame` Sorting Layer에 그린다.

### UI 배치와 연결

- [공용 UI 리소스](ART-STYLE.md#공용-ui-리소스)를 먼저 찾는다. 크기·색·문구·아이콘만 다르면 원본을 복제하지 않고 같은 스프라이트의 테두리 설정과 Sliced·Tint, 중첩 프리팹·Variant로 조정한다. 공용 요소를 바꿀 때는 사용처의 긴 문구와 입력 상태도 함께 확인한다.
- 씬에 기본 화면과 상주 요소를 두고 페이지·팝업·반복 요소는 [프리팹](../Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md)으로 만든다. 유사한 형태는 중첩이나 Variant를 쓴다.
- 계층·앵커·여백·기본 크기·색·글꼴·입력 영역·초기 표시를 에디터에서 정한다. 코드로 덮어쓰거나 고정 UI를 조립하는 대체 경로를 두지 않는다.
- 컴포넌트와 뷰의 `[SerializeField]` 참조를 저장한다. 가능하면 뷰 타입으로 받아 복제한다. 필수 연결 누락은 검사로 찾는다. `GetComponent`·`TryGetComponent`·부모 및 자식 탐색은 런타임에 대상이 정해질 때만 하고 결과를 캐시한다. `AddComponent`는 미리 구성할 수 없는 런타임 전용 객체에만 쓴다.
- 원화·문구는 준비 후 AssetManager·LocalizationManager로 연결한다. 이벤트는 인스턴스당 한 번 연결하고 종료 시 외부 구독을 해제한다.
- 모든 버튼은 [UIButton](../Assets/02_Scripts/UI/UIButton.cs)으로 만든다. 동적 버튼도 같은 프리팹을 복제해 데이터만 바꾼다. 에디터에 `UIButton.OnClickEvent` 한 건과 대상·메서드·인자를 저장한다. 직접 `onClick.AddListener`를 쓰지 않는다.
- 뷰마다 [UILayout.TryUpdate](../Assets/02_Scripts/UI/UILayout.cs)로 안전 영역·화면 변화를 감지하고 `SetAnchors`·`SetFrame`으로 위치·크기를 바꾼다. 공통 계산은 무상태 정적 함수에, 화면별 수치·배치는 뷰에 둔다.
- 목록은 보이는 수만큼만 복제해 재사용한다. 화면 비율과 데이터에 따른 격자·전장·스크롤 범위·상태·애니메이션은 코드로 계산한다.
- 변경 후 `Tools → UI → 씬과 프리팹 참조 검사`를 실행한다. 초기 표시·탭 전환·팝업·스크롤 재사용·긴 번역·다양한 비율을 확인하고 미검증 항목을 보고한다.

### 디버깅

씬 뷰·GUI에는 실제 뷰 상태를 우선 표시한다. 씬 이동·데이터 로드 실패는 원인을 알 수 있게 기록한다.

## 주의사항 (Known Pitfalls)

### 데이터 타입 (struct vs class)
- JSON 직렬화 데이터 중 **struct**: `RuleData`, `ObjectiveData`, `InputRecord`, `InputEndRecord`, `GridPos`, `BattleDefenseResult`
- JSON 직렬화 데이터 중 **class**: `GameSpec`, `GameRuleContainer`, `BlockData`, `StageData`, `CellData`, `ReplayData`
- struct는 `== null` 비교 불가. 파싱 실패 시 기본값(zero)이 들어가므로, class 컨테이너의 null 체크로 파싱 실패를 감지.
- 실제 사례: `StageInjection`에서 `ruleContainer.rule == null` 비교 시 CS0019 컴파일 에러 발생.

### Model 레이어 로깅
- `PuzzleCore/Module/` 하위 클래스는 `UnityEngine` 종속성 금지이므로 `Debug.LogError` 사용 불가.
- 대신 `Action<string> OnLog` 델리게이트 + `Log()` 메서드로 외부에 로그 전달.

### 정렬 안정성
- `List.Sort()`는 **불안정 정렬**. 동일 키 요소의 상대 순서 보장 안 됨.
- 삽입 순서 의존 로직은 **처리 순서 분리** 또는 **명시적 타이브레이커** 필요.
- 사례: `FetchActions()` 정렬 시 Fall/CreateAndFall 순서 뒤바뀜 → `ExecuteBatchMovement` 루프 분리로 해결.

### 뷰 액션 처리 순서
- `ExecuteBatchMovement`는 Move/Fall → CreateAndFall 순서 분리 필수. 상세: `docs/INGAME-VIEW-AND-BATTLE.md` "ExecuteBatchMovement 처리 순서 규칙".

### 기믹 컴포지션 / 연출 책임 분리
- 블럭은 단일 `Block` 클래스 + 기믹 부착(`IGimmick`) 구조. `BaseBlock`/`NormalBlock`/`BombBlock` 서브클래스는 폐기됨 — 새 행동은 상속이 아니라 기믹으로 추가.
- 조작 가능 여부(스왑/링크/터치)는 데이터(`inputType` 플래그)로 보드에서 게이팅. 블럭/기믹에 `return true` 하드코딩 금지.
- **기믹/`Block`은 `frame`/`orderIndex`(연출 데이터)를 다루지 않는다.** 파괴 큐 등록은 `GimmickUtil.DestroyBlock` → `board.AddView`가 담당하며, frame 스탬프/order 부여는 `AddView`의 책임.
- 파괴 연쇄는 `destroyed.FireDestroyed(board, pos)` → 부착 기믹 `OnDestroyed` 경로로만 발화. `GimmickUtil.DestroyBlock`은 빈 칸/막힘·잠금 셀에서 종료하므로 무한 연쇄가 방지됨.
- `inputType`/`gimmickIds`는 JSON 문자열 목록 → `Enum.TryParse`로 enum 변환. 새 값은 `GimmickType` enum + `GimmickFactory` 분기를 함께 갱신. 상세: `docs/INGAME.md`, `docs/DATA.md`.

### 결정론 (Model 레이어)
- `UnityEngine.Random` / `System.Random` / `Time.deltaTime` / `DateTime.Now` / Dictionary 순회 의존 금지.
- 랜덤은 `PuzzleRandom`(시드 주입), 시간은 논리 프레임. 상세: `ARCHITECTURE.md` §5.

### 최적화 체크리스트
- LINQ 제거 시: 정렬 안정성, 지연 평가(Lazy Evaluation) 차이 확인.
- 컬렉션 재사용 시: 반환 참조의 외부 보관 여부 확인 (예: `_connectedBuffer`).
- 코루틴 전달 리스트: yield 중 외부 변경 여부 확인.
- Dictionary foreach 대신 List 기반 병렬 인덱스 (Enumerator GC 방지).
- `using System.Linq` 제거 후 `.Last()`, `.Any()`, `.Where()` 잔존 확인.

### FetchActions() 리스트 스왑 패턴
- 내부 `_views` 리스트를 **참조 스왑** 방식으로 반환 (`var res = _views; _views = new List<>(); return res;`).
- 반환된 리스트는 호출자 소유, 다음 호출/코루틴 yield 중 안전.

### ExecuteBatchMovement 리스트 기반 매핑
- Dictionary 대신 `_batchActions`/`_batchViews` 병렬 인덱스 리스트 사용 (GC 할당 방지, 삽입 순서 보장).

### Pool/Addressable 생명주기
- `PoolManager`는 `DontDestroyOnLoad`로 씬 전환 후에도 유지.
- `AssetManager.ReleaseAll()`은 `MarkPersistent()` 되지 않은 에셋 해제.
- 풀 인스턴스가 해제된 에셋을 참조할 수 있으므로 씬 전환 전후 상태 주의.

## Unity 플레이 테스트

로비 진입, 게임 진행, 녹화 전에는 [로컬 서버 실행 절차](../../Server/README.md#플레이-테스트)에 따라 계정 응답을 확인한다. 서버가 꺼져 있으면 저장소 루트에서 `dotnet run --project Server`로 시작한다. 이미 실행 중인 서버는 재사용한다.

Unity 6000.3.28f1에서 새 사본을 열어 자동 녹화할 때는 편집기의 초기화가 끝난 뒤 플레이 모드에 진입한다. 시작 시 검색 인덱싱을 쓰는 경우 첫 `EditorApplication.delayCall` 이후 `UserSettings/Search.index`가 생성됐는지 확인한다. 먼저 재생하면 `SearchDatabase.EnumerateAll`에서 빈 목록을 읽어 예외가 날 수 있다. 개인 검색 설정과 인덱스는 커밋하지 않는다.

서버와 연결해 고정 프레임으로 녹화할 때는 각 프레임의 실제 경과 시간을 확인한다. 느린 프레임 뒤에 밀린 시간을 한꺼번에 따라잡으면 복귀 직후 방어 진행 요청이 서버 시각을 앞질러 거절될 수 있다.

## 이미지 생성과 시안 선택

- 프로젝트용 이미지를 생성하거나 다시 생성할 때는 먼저 [아트 스타일](ART-STYLE.md)의 해당 화면·에셋 절을 읽는다. 문서에서 연결한 최신 프로젝트 원본을 직접 열어 확인하고 이미지 생성 도구에 레퍼런스로 첨부한다. 로비 배경은 실제 로비 아이콘과 전장 유닛 원화를 함께 사용한다.
- 각 시안의 생성 프롬프트에 확인한 색·형태·광원과 실제 표시 크기·구도를 반영한다. 사용자 레퍼런스와 요청 용도를 유지하며 서로 다른 시안을 **최소 5개** 제작한다. 생성 후에는 대상 화면 크기에서 원본과 대조한다. 로비 배경은 800×1422 화면에서 아이콘과 유닛을 겹쳐 가독성과 좌우 통로를 확인한다.
- 같은 대상을 비교할 수 있도록 용도와 핵심 요소를 유지하고, 색감·형태·재질·구도 등에서 차이가 보이게 한다. 모든 시안이 완성되면 [시안 보여주기 스킬](../../AI/Skills/present-design-options/SKILL.md)로 **실제 이미지와 시안 폴더를 열고 사용자의 선택을 기다린다**.
- 사용자가 고른 뒤에는 그 시안을 기준으로 요청 범위 안에서 최종 제작과 적용을 진행한다. 사용자가 앞서 보여 준 시안을 직접 지목하면 그 응답을 선택으로 인정한다.
