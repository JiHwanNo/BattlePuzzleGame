# 프리팹 구조 규칙 (Prefab Structure Convention)

UI/위젯 프리팹의 **계층·컴포넌트 배치·입력 배선** 표준. [씬·프리팹과 코드의 역할](../../../docs/DEVELOPMENT.md#ui-배치와-연결)을 기준으로 한다.

> 입력 처리(`UIButton`) 상세는 [UIButton (입력 연결)](../../../docs/UI.md#uibutton-입력-연결) 참고.

---

## 1. 계층

- **독립 위젯의 Root**에는 `RectTransform`과 제어 스크립트를 둔다. 상위 뷰가 직접 제어하는 배경·버튼 묶음은 별도 스크립트 없이 중첩 프리팹으로 분리할 수 있다.
- **시각/입력 요소는 Root 직속 형제로 평탄하게 둔다.** 메인 이미지의 child로 중첩하지 않는다(종속되면 다루기 번거롭다). 겹침은 자식 순번으로 제어한다.

```
[Root]                  ← 제어 스크립트 (예: StageMapCellView)
├─ SelectionImage       ← 선택/상태 표시(뒤쪽 렌더), SetActive 토글  [RaycastTarget off]
├─ CellImage            ← Image(메인 비주얼) + Button + UIButton     [RaycastTarget on]
├─ Label (TMP)          ← 텍스트                                     [RaycastTarget off]
└─ Icon (Image)         ← 추가 비주얼                                [RaycastTarget off]
```

- 클릭을 받는 **메인 이미지에만** `RaycastTarget = on`. 나머지는 off.
- 선택 표시를 **메인 이미지 뒤로** 깔려면 앞 순번에 두고, 메인 이미지보다 **약간 크게** 만들어 가장자리가 후광처럼 보이게 한다.

---

## 2. 입력 배선 (UIButton)

클릭을 받는 노드에 `Button`과 `UIButton`을 함께 둔다. [공용 버튼](../../Resources/Prefab/UI/Module/Button.prefab)은 루트에 두 컴포넌트를 함께 두고 자식 `UnityButton`의 이미지를 입력 영역으로 쓴다. [눌림과 복귀](../../../docs/UI.md#uibutton-입력-연결)는 루트가 처리한다. 이 프리팹의 Variant는 기존 연결을 상속한다.

| UIButton 필드 | 설정 |
|---------------|------|
| `_unityButton` / `_buttonImage` | 입력을 받는 `Button` / 버튼의 `Image` |
| `_root` | Root의 제어 스크립트 |
| `_callbackName` | Root에서 호출할 public 메서드명 |
| `_callbackValue` | 선택 인자(문자열), 없으면 비움 |

- `Button.onClick`에 해당 `UIButton.OnClickEvent`를 Runtime Only로 한 번만 연결한다.
- 동작: `Button.onClick` → `UIButton.OnClickEvent()` → `_root.SendMessage(_callbackName, _callbackValue?)`.
- 좌표 등 다중 인자는 문자열 파싱 대신 **Root가 상태를 보관**하고 인자 없는 콜백에서 처리.
- 수신자는 인자 없이 또는 문자열 하나를 받는 `public void` 메서드에 `[UnityEngine.Scripting.Preserve]`를 붙인다. 중첩 프리팹의 수신자는 상위 프리팹이나 씬에서 연결한다.
- 고정 버튼과 복제 버튼 모두 `Button.onClick.AddListener`를 사용하지 않는다. 카드·태그는 자기 뷰의 현재 데이터를 읽는다. 맵 도구 팔레트처럼 대상이 생성 후 정해질 때만 `SetCallback(root, nameof(...), value)`를 사용한다.
- `Tools → UI → 씬과 프리팹 참조 검사`로 클릭 중복·누락, 수신 메서드 서명, 직렬화 참조를 확인한다. 새로 독립 로드하는 프리팹은 [검사 대상](../../02_Scripts/UI/UIPrefabValidation.cs)에 추가한다.

---

## 3. 선택/상태 표시

- **단일 Image**를 메인 이미지의 형제로 두고 `SetActive`로 토글한다(`_selectionOutline.SetActive(selected)`).
- 하이라이트 형태(테두리/반투명 등)는 **스프라이트·알파로** 표현한다 — 구조로 풀지 않는다.

---

## 4. 체크리스트

1. Root 생성 → 제어 스크립트 부착 (Image/Button 금지).
2. `CellImage`(메인 이미지) → `Image` + `Button` + `UIButton`, `Button.onClick`에 `OnClickEvent` 등록.
3. `UIButton` 필드 배선(2절), Root에 `_callbackName`과 같은 public 콜백 메서드 작성.
4. Label/Icon/Selection은 Root 직속 형제, `RaycastTarget = off`.
5. 프리팹은 `Assets/Resources/Prefab/...`에 저장(프리팹=Resources, 데이터=Addressables).

---

## 5. 예시 — MapCell

```
MapCell                 ← StageMapCellView
├─ SelectionImage       ← _selectionOutline, 뒤쪽 렌더(+4px 후광), SetActive 토글
├─ CellImage            ← Image(_background) + Button + UIButton (_root=StageMapCellView, _callbackName=OnCellClicked)
├─ Label (TMP)
└─ BlockIcon
```

`StageMapCellView`는 `Bind(x, y, ...)`에서 좌표를 보관하고 `public void OnCellClicked()`에서 `(x, y)` 콜백을 호출한다.

## 6. 공용 재화 말풍선

[재화 말풍선 사양](../../../docs/LOBBY-TABS.md#인벤토리) · [프리팹](../../Resources/Prefab/UI/Module/UIResourceTooltip.prefab) · [UIResourceTooltip.cs](../../02_Scripts/UI/UIResourceTooltip.cs)

1. 화면의 안전 영역에 프리팹을 한 번 중첩하고 비활성으로 둔다. 버튼과 같은 캔버스에서 버튼보다 나중에 그려지도록 둔다. 로비는 [LobbyNavigation](../../Resources/Prefab/UI/Lobby/LobbyNavigation.prefab)의 `_resourceTip`과 `LayoutResourceBar`를 참고한다.
2. [수량 프리팹](../../Resources/Prefab/UI/Module/UIResourceAmount.prefab)을 고정 창에 중첩하거나 보상 목록에서 재사용한다. [UIResourceAmount](../../02_Scripts/UI/UIResourceAmount.cs)의 `Bind`에 말풍선, 원화와 영역, 배경색, [설명 키](../../04_Resources/Localization.xml)를 전달한다. `SetBalance`는 잔액과 증감량, `SetReward`는 지급량을 받는다.
3. 성장 재료는 `_captionKey`로 이름을 표시하고 프리팹에 지정한 바탕을 유지한다. 강화·합성은 아이콘 오른쪽, 분해는 아래에 수량을 둔다. 아이콘과 수량은 하나의 `UIButton`이 받는다. `ShowDescription`은 번역한 용도만 `ShowText`로 넘긴다. 아래쪽 조작부를 가리지 않도록 위쪽을 우선하고 공간이 부족하면 반대쪽을 쓴다. 수량 프리팹의 `_tipHeightRatio`로 말풍선이 차지할 최대 높이를 표시 영역의 비율로 정한다.
4. 기존 `UIButton` 수신자에서 `Show(button, descriptionKey)`를 호출하면 설명만 표시된다. 표시 범위를 좁힐 때는 `region`에 안전 영역의 왼쪽 아래를 원점으로 한 0~1 비율의 사각형을 넘긴다. 카드 상세의 `_detailSandTipArea`는 초상 오른쪽에서 명판 위까지의 영역이다.
5. 선택 해제 시 자동으로 닫힌다. 창을 닫거나 알림 항목을 교체할 때는 `HideWithin(parent)`로 그 안의 설명만 닫는다. 탭 전환 등에서 즉시 닫으려면 `Hide`를 호출한다. 뒤쪽 UI를 숨겼다면 `onClosed`에 복원 메서드를 넘긴다.

[테두리·화살표](../../../docs/ART-STYLE.md#카드-포인트)는 독립적으로 교체한다. 패널 크기는 프리팹의 최소 크기와 최대 폭, 본문의 여백으로 조율한다. 화살표의 이동 범위는 `_corner`로 제한하고 테두리와 겹치는 깊이는 `_arrowOverlap`으로 맞춘다.
