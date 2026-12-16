# 로컬 계정과 진행도

[테스트 서버 실행과 API](README.md) · [게임 흐름](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [방치형 보상](../Client/docs/LOBBY-DEFENSE.md#5-자리-비움과-복귀)

## 저장 범위

한 테스트 계정을 한 클라이언트에서 사용한다. `Data/player.json`의 UID와 닉네임은 매 요청에서 확인한다. 잔액은 첫 생성 때만 초기값으로 쓴다. [AccountStore](AccountStore.cs)는 성공한 변경을 이력과 함께 `App_Data/progress.json`에 저장한다. 이 파일은 버전 관리에서 제외한다. 같은 작업 디렉터리에서 서버를 두 개 실행하지 않는다.

| 조회 경로 | 내용 |
|---|---|
| `/user/identity` | UID, 닉네임, 무료·유료 골드와 다이아, 라이프, 다음 충전·완충·서버 UTC 초 |
| `/user/cards` | 보유 카드의 종류, 뽑기 보너스, 강화 수치, 배치 칸과 전투 상태, 일반·황금 별의 모래 |
| `/user/progress` | 스테이지, 웨이브 진행에 필요한 소환·시간·적 정보, 최고 클리어 단계, 탭 효과 설정 |
| `/user/replays` | 퍼즐 종류별 최근 90초 완주 기록을 최신순으로 최대 세 건 |
| `/user/history` | 행동, 관련 카드와 대상 값, 시간, 잔액·골드 증감, 라이프, 지급 내역과 경기 점수. 단순 접속 확인과 변화 없는 전투 초는 제외 |

## 첫 연결과 재시도

- 최초 조회에는 `revision=0`을 돌려준다. Unity가 `open`을 보낼 때만 기존 카드·배치·스테이지·골드, 라이프 충전 시각, 비활성 기록, 탭 설정과 이전 완주 기록을 받는다. 기기 원본은 그대로 보존한다. 서버는 접속 시 현재 맵으로 재현되는 기록만 대전 후보로 남긴다. 기존 골드는 무료 골드에 더한다. 초기 이관 자료는 기기를 신뢰하는 테스트용이므로 정식 계정에는 별도 이전 검증이 필요하다.
- 이후 요청은 `POST /user/actions`에 UID, 변경 번호, 요청 ID와 행동을 보낸다. [처리기](ProgressActions.cs)가 서버 시각과 현재 상태로 판정한다. 변경 직후 같은 ID·행동·이전 번호로 재전송하면 기존 결과를 돌려준다. 오래된 요청은 409, 불가능한 행동은 422로 거부한다. 조회가 실패하면 로컬 기록으로 진행하지 않는다.
- [Unity](../Client/Assets/02_Scripts/Manager/UserData/ServerProgress.cs)는 카드와 진행도, 기록의 변경 번호가 일치할 때만 로비를 구성한다. 카드 행동은 서버의 난수 시드와 공용 규칙으로 먼저 표시하고 서버 확인 전에는 다음 행동을 막는다.

## 공용 보상 번호

[RewardCurrency](../Client/Assets/02_Scripts/PuzzleCore/Module/RewardCurrency.cs)는 Unity와 서버가 같은 소스로 컴파일한다. 지급 응답과 이력의 `currency`에는 고정 정수 번호, `amount`에는 실제 증가량을 기록한다. 일반 별의 모래에는 카드 ID `unitKey`도 보낸다. 0은 미지정이며 지급할 수 없다.

| 번호 | 열거형 | 보상표 키 |
|---|---|---|
| 1 | FreeGold | freeGold |
| 2 | PaidGold | paidGold |
| 3 | FreeDia | freeDia |
| 4 | PaidDia | paidDia |
| 5 | Lives | lives |
| 6 | GoldenSand | goldenSand |
| 7 | Sand | sand/카드ID |

새 콘텐츠는 서버에서 산출한 값으로 [Account.Credit](Account.cs)을 호출한다. 퍼즐 완주와 방치형 보상은 이 경로를 사용한다. 스테이지 처치·최초 클리어와 카드 분해는 같은 [보드 잔액 계산](../Client/Assets/02_Scripts/Lobby/LobbyDefenseBoard.cs)을 사용한다. 이전 문자열 재화 키는 저장본을 읽을 때만 변환하며 다시 지급하지 않는다.

## 진행과 정산

- `draw`, `fuse`, `salvage`, `upgrade`, `place`, `recall`, `move`, `next`, `tick`, `motion`은 서버의 [공용 모델](Engine/PuzzleGame.Engine.csproj)과 비용표를 사용한다. 공용 코드·XML·퍼즐 규칙 변경 후 서버를 다시 빌드하고 실행한다.
- `enter`에서 라이프와 상대 기록을 확정한다. `finish`에서 [완주 검증](GameRules.cs)을 통과하면 다음 정산에 반영한다. 최신 기록이 교체되어도 이미 승인한 경기 ID는 이력에서 확인해 거부한다. 완료 후 `retry`는 무료다. `lobby`에서 완주 보상을 받는다.
- `pause`, `resume`, `heartbeat`로 비활성 구간과 최근 접속을 확인한다. 방치형 보상은 [로비 스테이지 규칙 XML](../Client/Assets/04_Resources/LobbyStageRules.xml)에서 최고 클리어 단계의 `idlePerHour`를 읽어 비운 한 시간마다 지급한다. 한 번에 인정하는 최대 시간은 `idleMaxHours`다.
- 한 단계에 `idlePerHour="freeGold:10 paidGold:1 freeDia:2 paidDia:1 lives:1 goldenSand:3 sand/Rabbit:2"`처럼 여러 재화를 공백으로 연결할 수 있다. 각 종류는 한 번씩 지정한다. 일반 별의 모래는 `sand/` 뒤에 카드 ID를 붙인다. 잔액 한도와 라이프 최대치를 적용하고 실제 증가량만 응답과 이력에 남긴다. 현재 게임 설정은 황금 별의 모래만 지급한다.

테스트 계정은 인증이나 기기별 격리가 없다. 로컬 검증은 규칙 재계산과 중복 지급 방지 범위이며, 실제 사용자 인증·공식 매칭·여러 서버의 동시 갱신은 지원하지 않는다.
