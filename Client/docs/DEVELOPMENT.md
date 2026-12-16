# 작업별 개발 규칙

[공통 작업 규칙](../../AI/AGENTS.md) · [작업 지도](MAP.md) · [리뷰 체크리스트](CONVENTIONS.md)

경로는 `Client/` 기준이다. [아키텍처](ARCHITECTURE.md)의 MVC 분리와 결정론을 유지한다.

## 코딩 규칙

### 파일 및 인코딩
- 새 C# 소스 파일은 **UTF-8 (BOM 포함)** 형식.
- 코드 내 모든 설명 및 주석은 **한글**로 작성.
- 모든 클래스와 함수(생성자·메서드·지역 함수 포함)에 한글 XML 주석(`///`)을 작성한다. 클래스의 책임은 4줄 이하, 함수의 동작은 2줄 이하로 설명한다. 선언 위의 XML 주석 전체를 센다.
- 함수 설명에는 매개변수의 의미를 함께 담는다. 예시 — `/// <summary><paramref name="pos"/> 위치의 블럭을 제거한다.</summary>`
- 복잡한 로직이나 데이터 구조를 수정할 때는 의도를 명확히 설명하는 주석을 추가.

### 명명 규칙
| 대상 | 규칙 | 예시 |
|------|------|------|
| 클래스/메서드/공개 필드/구조체/열거형 | `PascalCase` | `PuzzleGameController` |
| 인터페이스 | `I` + `PascalCase` | `IPuzzleBoard` |
| 비공개 필드 | `_camelCase` | `_board`, `_frameCount` |
| 지역 변수/매개변수 | `camelCase` | `targetPos`, `stageData` |

### 코드 스타일
- 주니어 개발자가 위에서 아래로 읽으며 흐름을 따라갈 수 있게 작성한다. 변수와 함수는 역할이 드러나는 이름을 쓰고, 복잡한 조건은 의미 있는 이름의 변수로 분리한다.
- 중첩 삼항식과 긴 메서드 체인은 간단한 조건문과 중간 변수로 풀어 쓴다.
- **Allman 스타일**: 모든 제어문은 단 한 줄이어도 반드시 중괄호 `{}` 사용, 중괄호는 새 줄에서 시작.
```csharp
if (condition)
{
    DoSomething();
}
```
- 스타일 교정 시 기존 실행 로직/메서드 호출/조건문 결과를 변경하지 않는다.

### 명시적인 변수 타입

- 지역 변수는 `var` 대신 실제 타입을 명시한다. `foreach` 변수와 `out var` 선언에도 동일하게 적용한다.
- 예: `var cell = GetCell(pos);` 대신 `PuzzleCell cell = GetCell(pos);`로 작성한다.
- 기존 코드 수정 시 추론되던 타입과 동일한 타입을 사용하여 오버로드 선택, 값 복사 및 실행 동작을 유지한다.

### 람다 및 null 처리

- 람다는 **본문이 3줄 이하인 경우에만 허용**한다. 그보다 길면 이름 있는 메서드 또는 지역 함수로 분리한다.
- 본문 줄 수는 중괄호만 있는 줄, 빈 줄, 주석만 있는 줄을 제외한 코드 줄로 센다. 여러 문장을 한 줄에 합쳐 기준을 맞추지 않는다.
- 단순 반환 메서드·프로퍼티와 단순 필드 접근자는 `=>` 식 본문으로 간결하게 작성한다. 식 본문은 람다와 구분하며, 분기·null 검사·여러 처리 단계가 필요하면 일반 블록을 유지한다.
- `??`, `?.` 사용은 지양하고 명시적인 null 검사와 `if`문으로 작성한다.
- 변경 시 기존 null 처리, 평가 순서, 콜백의 호출 시점과 캡처 변수의 수명을 유지한다.

### 에셋 및 리소스
- 데이터 에셋(스프라이트·TextAsset 등)은 **Addressables**, **프리팹은 `Resources`**로 관리.
- 에셋 로드 시 반드시 `AssetManager.cs` 경유. 직접 `Addressables.LoadAssetAsync` / `Resources.Load` 호출 금지.
  - 데이터: `LoadAsset<T>` / `LoadAssetAsync<T>` (Addressables 소스는 `Assets/04_Resources/`)
  - 프리팹: `LoadResource<T>` / `LoadGameObjectFromResources(Async)` (실물은 `Assets/Resources/Prefab/` 하위, Addressable 중복 등록 금지)
- `Assets/Resources/` 폴더 구조는 **에셋 타입별**로 분리: `Prefab/`, `Texture/`, `Animation/`(+`Font/`, `Stage/`).
  - **Addressable에 등록되지 않은(직접 참조로 빌드에 포함되는) 텍스처는 `Resources/Texture/`** 하위에 배치. Addressable 텍스처는 `04_Resources/`에 유지.
- 인게임 시각 요소는 **`Ingame` Sorting Layer**에서 렌더링.

### UI 배치와 연결

- 씬을 열면 기본 화면의 배치를 확인할 수 있게 한다. 화면에 상주하는 요소는 씬에 두고, 페이지·팝업·공용 위젯은 [프리팹](../Assets/06_Markdown/00_Guide/PREFAB_STRUCTURE.md)으로 구성한다. 같은 형태에 일부 차이만 있으면 중첩 프리팹이나 Variant를 사용한다.
- 계층, 앵커, 여백, 기본 크기·색·글꼴, 입력 영역, 초기 표시 상태는 에디터에서 설정한다. C#에서 같은 값을 다시 지정하거나 고정 UI를 조립하는 대체 경로를 두지 않는다.
- 참조는 뷰의 `[SerializeField]`로 연결한다. 원화 팩과 문구는 준비 후 AssetManager와 LocalizationManager로 연결한다. 이벤트는 인스턴스당 한 번 연결하고 외부 구독은 종료 시 해제한다.
- 필요한 컴포넌트와 자식 참조는 씬·프리팹에 저장하고 복제할 프리팹도 가능하면 뷰 타입으로 받아 `Instantiate`한다. 필수 연결 누락은 검증에서 찾고 런타임에 `AddComponent`로 보충하지 않는다.
- `GetComponent`·`TryGetComponent`·부모 및 자식 탐색은 충돌 대상, 데이터가 선택한 프리팹 루트, 동적으로 바뀌는 부모처럼 미리 연결할 수 없을 때만 쓴다. 재사용 가능한 결과는 보관한다. `AddComponent`는 사전 구성이 불가능한 런타임 전용 객체에만 사용한다.
- 모든 버튼은 [UIButton](../Assets/02_Scripts/UI/UIButton.cs)을 사용한다. 클릭 영구 호출은 `UIButton.OnClickEvent` 하나로 지정하고 수신 컴포넌트와 메서드, 선택 인자를 에디터에 저장한다. 버튼에 직접 `onClick.AddListener`를 쓰지 않는다. 동적 버튼도 같은 프리팹을 복제해 현재 데이터만 교체한다.
- 화면 크기와 안전 영역은 [UILayout.TryUpdate](../Assets/02_Scripts/UI/UILayout.cs)로 변환한다. 변경 감지 값은 뷰마다 보관한다. 상태에 따라 바뀌는 앵커와 위치·크기는 `SetAnchors`와 `SetFrame`을 사용한다. 반복 계산은 상태를 보관하지 않는 정적 함수로 공유하고 화면 고유의 수치와 배치 결정은 해당 뷰에 둔다.
- 목록은 보이는 수만큼 프리팹 인스턴스를 확보해 재사용한다. 안전 영역, 화면 비율, 데이터에 따라 변하는 격자·전장, 스크롤 범위, 상태와 애니메이션은 코드에서 계산한다.
- 변경 후 `Tools → UI → 씬과 프리팹 참조 검사`를 실행하고 초기 가시성을 검사한다. 관련 화면에서 탭 전환·팝업·스크롤 재사용·긴 번역과 다른 화면 비율을 확인하고 미검증 항목을 보고한다.

### 디버깅
- 씬 뷰/GUI 디버그 정보는 **실제 뷰 객체(View Object) 상태**를 우선 반영.
- 씬 이동/데이터 로드 실패 시 명확한 에러 로그를 남긴다.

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
