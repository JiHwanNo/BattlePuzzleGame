# HTTPS JSON 요청과 응답

[서버 구현 현황](README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [저장 필드 사전](STORAGE.md) · [진행과 정산](PROGRESS.md) · [Unity 연동](../Client/docs/SERVER.md)

서비스에서는 **HTTPS로 UTF-8 JSON**을 주고받는다. 아래 예시는 `https://api.example.com`을 가상의 기본 주소로 쓴다. 실제 서비스 도메인은 미정이다. [현재 서버](Program.cs)와 [Unity 기본 주소](../Client/Assets/02_Scripts/Manager/NetworkManager.cs)는 `http://localhost:7777`이다. HTTPS 배포 설정은 아직 없다.

## 통신 규칙

- [로컬 Dev](README.md#unity에서-테스트-계정-바꾸기)에서만 `/user/*` GET·POST에 `X-Dev-UID: 10001` 같은 헤더 한 개를 보낸다. `EnableLocalAccount`가 켜진 로컬에서 헤더와 인증을 생략하면 기본 계정이다. 헤더와 [기본 프로필](LocalProfileStore.cs)의 `uid`는 모두 ASCII 영문·숫자·`_`·`-` 1~64자이며 대소문자를 구분한다. 기본 UID가 잘못된 경우 기본 개발 계정 조회부터 503이다. 서버 발급 게스트는 기본 UID와 독립된 저장 경로를 사용한다. `POST` 본문의 `uid`는 선택한 계정과 일치해야 한다.
- 지정한 UID가 처음이면 `identity`는 변경 번호 0을 반환하고 `open` 승인 시 저장한다. 헤더를 보낸 요청에는 기기 이관 자료를 넣지 않는다. [저장 위치](STORAGE.md#파일과-조회-경로)
- [게스트·연동 계정](AUTH.md#http-계약)은 `Authorization: Bearer <accessToken>`을 사용한다. 인증 누락이나 만료는 401이며 한 번만 갱신 후 같은 요청을 보낸다. 개발 헤더와 함께 보내면 거절한다.
- GET은 본문 없이 호출한다. POST는 `Content-Type: application/json`을 사용한다. 성공 시 HTTP 200과 JSON 객체를 받는다. [Unity 요청 제한](../Client/Assets/02_Scripts/Manager/Network/HttpNetworkClient.cs)은 10초다.
- 경로와 필드의 대소문자를 그대로 사용한다. 응답 최상위는 주로 camelCase이며 `inventory`와 `defense` 안에는 PascalCase 필드가 있다. 공통 응답 래퍼는 없다.
- 재화 잔액·비용·지급량은 `ulong` 범위의 JSON 정수다. 골드와 다이아는 각각 무료·유료 합계가 한도 이하여야 한다. 이력의 `goldChange`는 음수도 가능하다. 정밀도를 잃는 부동소수점 변환을 피한다.
- 시각은 별도 표시가 없으면 Unix UTC 초다. 변경 번호 `revision`은 64비트 정수다. [리플레이](STORAGE.md#리플레이)의 64비트 검증값도 정밀도를 보존한다.
- 아래 값은 가상 계정 예시다. 같은 계정에서 최초 연결 후 카드 한 장을 86번 셀에 배치한 시점을 변경 번호 2로 표시한다. 요청마다 실제 계정과 로컬 게임 데이터에 맞는 값을 쓴다.

| 순서 | 메서드와 경로 | 용도 |
|---|---|---|
| 선택 | `GET /health` | 서버 상태와 XML 버전 확인 |
| 1 | `GET /user/identity` | 계정과 현재 변경 번호 확인. 진행도 생성 전에는 0 |
| 2 | `POST /user/actions` | 첫 연결 시 `open`, 그 뒤 한 번에 행동 하나씩 요청 |
| 3 | `GET /user/snapshot?replays=0` | 최초 연결과 로비 복귀 시 마지막 성공 응답과 변경 번호가 같을 때 적용 |
| 정기 | `GET /user/session` | 진행도 생성 후 `uid`, `revision`, `dataVersion`, `serverUtc`, `idleWaves`만 조회. 저장과 변경 번호 증가 없음. 생성 전 409 |
| 필요 시 | `GET /user/history` | 행동·보상·경기 점수 확인. 리그 탭의 시즌별 성적은 행동 응답의 `league`에서 조회 |

## 서버 상태와 계정

`GET https://api.example.com/health` 응답 예시다. `dataVersion`은 [판정 버전과 네 개 XML](../Client/Assets/02_Scripts/Manager/GameDataVersion.cs)의 SHA-256을 소문자 16진수로 표시한다. XML 앞에 `LobbyStageRules/5`와 널 문자를 붙여 웨이브 전환 시 표적을 초기화하는 앱을 구분한다. 서버와 앱을 함께 갱신해야 한다. 퍼즐 규칙과 맵 JSON은 계산에서 제외한다.

```json
{"status":"ok","dataVersion":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"}
```

`GET /user/identity`는 행동 결과의 `user`와 같은 필드를 반환한다. PostgreSQL에서 로컬 기본 계정 또는 Test UID로 조회하면 기기 대기 요청을 구분하는 `localStore: "db"`가 추가된다. 닉네임은 [선택한 프로필](STORAGE.md#초기-계정과-현재-잔액)에서 읽는다. `leagueRank`는 참여·정산 이력이 없으면 초기 프로필을 따르고, 배치 중에는 비우며, 배치가 끝나면 현 시즌 점수에서 구한다. `lives`는 보상 초과분까지 합한 잔량이다. 자연 충전 한도 이상이면 `nextLifeAtUtc`는 0이다.

예시는 [행동 응답](#행동-요청과-결과)의 `user` 객체를 참조한다. 계정 단독 조회에는 `user` 래퍼가 없다.

## 행동 요청과 결과

`POST /user/actions`로 카드 배치를 요청하는 예시다. [Command](Account.cs)의 필드 중 이 행동에 필요한 값만 표시했다.

```json
{
  "uid":"sample","revision":1,"requestId":"10101010101010101010101010101010",
  "kind":"place","first":0,"second":86,
  "data":"0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
}
```

| 요청 필드 | JSON 형식 | 의미 |
|---|---|---|
| `uid`, `kind` | 문자열 | 조회한 계정 ID와 행동 이름 |
| `revision` | 정수 | 요청 직전 변경 번호. 최초 생성은 0 |
| `requestId` | 문자열 | 행동마다 새 GUID의 N 형식 32자리. 통신 재시도 시 같은 값 사용 |
| `data` | 문자열 | 기기가 읽은 XML 버전. 이미 승인된 요청 재전송은 버전 검사 전에 영수증을 돌려준다. 새 요청은 불일치 시 412 |
| `first`, `second`, `option` | 정수, 정수, 불리언 | 행동별 인자. 생략하면 0, 0, false |
| `offerId` | 문자열 또는 null | 로비에서 미리 받은 제안 번호. 대전은 같은 응답의 상대 입력 해시도 함께 전송 |
| `opponent`, `replay` | 문자열 또는 null | 입장 시 상대 입력 해시, 완주 시 내 기록을 JSON으로 직렬화한 문자열 |
| `allowUnchanged` | 불리언 | 기본값은 false. `heartbeat`에서 전투 시간과 저장 변경이 없으면 요청 ID를 그대로 돌려주고 `user.revision`을 유지해도 되는지 표시한다. |
| `defenseSeconds` | 정수 | 미승인 로비 전투 시간(기본 0, 최대 60초). 서버가 기존 배치로 먼저 검증한다. 재전송 시 경과 초 또는 배치·이동·회수 대상이 다르면 409로 거절한다. |
| `legacyBoard`, `legacyFullAt`, `legacyRecords` | 문자열, 정수, 문자열 배열 | 계정 생성 시에만 사용하는 기기 이관 자료. 보드·라이프 완충 시각·이전 기록. 기기 시각과 방치형 이월값·평균 시간은 무시한다. 버전이 없는 자료에는 현재 한도를 적용한다. 버전 2·3 자료는 [기존 배치 기준](PROGRESS.md#첫-연결과-재시도)까지 보존하며 초과 시 422로 거부 |

[행동 처리기](ProgressActions.cs)가 해석하는 값은 다음과 같다. 카드 인덱스는 마지막으로 동기화한 `inventory.Cards`의 0부터 시작하는 위치다.

| kind | 인자와 처리 |
|---|---|
| `open` | 첫 생성 시 `option`은 탭 효과 설정. 기존 계정은 기록 호환성을 확인하고 미정산분을 반영 |
| `shop` | `first`는 [상품 번호](../Client/Assets/04_Resources/GameData/SpendingCosts.xml), `second`는 서버 UTC 초에 32400을 더해 86400으로 나눈 몫이다. 0은 무료 선물, 1~3은 일일 할인, 4~11은 상시 구매다. 날짜 불일치, 중복 수령, 잔액 부족, 원화 상품은 422로 거절한다. 응답의 `shopDay`가 오늘이면 `shopMask`의 상품 번호 비트로 수령 여부를 확인한다. |
| `packBuy` | `first`는 1·5·10 중 구매할 팩 수, `second`는 0. 묶음 전체를 보관할 수 없으면 422로 거부하고, 가능하면 단가 × 수량을 한 번 차감 |
| `packPick` | `first`는 0~4 중 한 자리, `second`는 선택 전 획득 수 |
| `packSkip`, `packDone` | `first`는 0, `second`는 현재 획득 수. 5·10팩의 남은 수량 자동 개봉 또는 전체 지급 후 결과 확인 |
| `draw`, `fuse` | 한 장 뽑기, 두 장 합성. 뽑기는 이미 결제하고 받지 않은 장수까지 합산해 한도 초과 시 422로 거부한다. 합성은 `first`, `second`가 재료 카드 인덱스. 배치된 재료가 있으면 전투 중에도 경고를 확인한 `option=true`가 필요하다. |
| `heal` | `first`로 부상 카드, `second`로 10·30·50·100을 지정한다. 0은 이전 미배치 +10 요청이다. [치료 조건](../Client/docs/LOBBY-DEFENSE.md#카드-체력과-치료)을 확인하고 `potions`·`potions30`·`potions50`·`potions100`과 `healed`로 잔액과 체력을 동기화한다. 요청 ID를 다른 인수에 재사용하면 409다. |
| `salvage`, `recall` | `first` 카드 분해 또는 회수. 배치 카드 분해는 경고 확인 후 `option=true`로 요청한다. |
| `upgrade` | `first` 카드, `second`는 공격 0·방어 1·체력 2, `option`은 공용 모래 보충 허용 |
| `place`, `move` | `first`는 배치할 카드 인덱스 또는 이동할 출발 셀, `second`는 도착 셀 |
| `next`, `motion` | 다음 도전 시작, `option`으로 탭 효과 설정 |
| `skin` | `first`는 블록, `second`는 보드 번호다. 미보유 상품은 `option=true`와 유저가 확인한 총액 `skinPrice`를 보낸다. 서버의 [상품표](../Client/Assets/02_Scripts/PuzzleCore/Module/SkinCatalog.cs) 기준과 다르면 거절한다. 보유 조합은 false와 0으로 장착한다. 영수증에 `supportsSkins`, `ownedSkins`, `blockSkin`, `boardSkin`이 포함된다. |
| `enter`, `retry` | 개인 연습은 무료이며 상대 해시를 보내지 않는다. 배치전·대전 선조회는 상대 해시가 필수다. 일반 대전의 단독 입장 예외는 [입장 규칙](PROGRESS.md#진행과-정산)을 따른다. `retry`는 무료로 직전 상대 유지 |
| `leagueJoin` | [참여하기](PROGRESS.md#시즌-성적과-보상)를 별도 요청하는 구형 경로다. 로비 선조회는 `enter`에서 함께 처리한다. 신규 계정은 튜토리얼을 이어가고 완료 후 다음 요청에서 자동으로 가입한다. 이 요청으로 라이프를 차감하지 않는다. |
| `leagueClaim` | `first`에 마감된 시즌 ID를 지정한다. [수령 조건](PROGRESS.md#시즌-성적과-보상)을 확인한 뒤 잔액과 수령 상태를 함께 갱신한다. |
| `finish`, `lobby` | 정지를 제외한 60초 이상 경과 후 공용 지문을 담은 `replay` 재계산과 완주 누적, 로비 복귀와 골드 정산 |
| `pause`, `resume`, `heartbeat`, `idle`, `claim` | 비활성 시작, 복귀, 로비 전투·시즌 갱신, 방치형 보상 조회, 수령 |

팩 지원 서버는 `supportsPacks`를 반환한다. `open`, `lobby`, 구매·선택·자동 개봉 응답의 `pack`은 진행 중인 묶음의 수량 `Total`, 지급 목록 `Won`, 직전 수동 선택의 후보 `Revealed`와 위치 `Choice`를 담는다. 자동 선택은 빈 후보와 -1을 반환한다. 동일한 팩 요청을 재전송할 때 `first` 또는 `second`를 바꾸면 409를 반환한다.

배치 승인 응답 예시다. [Unity](../Client/Assets/02_Scripts/Manager/UserData/ServerProgress.cs)는 `lastRequest`, `user.uid`, `user.revision`을 요청과 대조한다.

```json
{
  "user":{
    "uid":"sample","nickname":"샘플","freeGold":100,"paidGold":5,
    "freeDia":1,"paidDia":0,"lives":5,"fullAtUtc":0,"nextLifeAtUtc":0,
    "serverUtc":1800000000,"revision":2
  },
  "seed":17,"lastRequest":"10101010101010101010101010101010","supportsSnapshot":true,
  "rewards":[],"puzzleGold":0,"pendingPuzzleGold":0,"allCardPoint":0,"idleWaves":0,"potions":3,"potions30":0,"potions50":0,"potions100":0,"actionUtc":1800000000
}
```

`seed`는 로비 뽑기·합성용이다. `pendingPuzzleGold`는 행동 처리 후 보유 한도 안에서 지급할 수 있는 미정산 완주 골드의 합계다. `puzzleGold`는 이번에 지급한 완주 골드다. 첫 입장과 무료 재도전의 완주 금액은 각각 서버 게임 데이터로 정한다. `idleWaves`는 승인 시각 기준 미수령 웨이브 수다. `idleSince`는 서버가 저장한 첫 클리어 또는 마지막 수령 시각(UTC 초, 기준이 없으면 0)이다. `idlePreview`는 `idle` 요청에만 제공하는 예상 보상 배열이다. `rewards`는 실제 지급한 방치형 보상 배열이며 카드별 지급 한 건은 `{"currency":7,"amount":2,"unitKey":"Rabbit"}` 형태다. [보상 번호표](PROGRESS.md#공용-보상-번호)를 따른다. 경기별 점수는 이력에서 확인한다.

| 리그 응답 필드 | 포함 조건과 용도 |
|---|---|
| `user.leagueRank`, `leagueEndsAtUtc` | 프로필 등급과 현 시즌 종료 UTC 초. 등급이 없으면 미배치로 표시한다. |
| `league` | `open`, `lobby`, `enter`, `finish`, `resume`, `leagueJoin`, `leagueClaim`, `heartbeat`에서 현재 성적과 지난 시즌 정산 내역을 받는다. |
| `leagueRules` | `league`가 포함될 때마다 해당 시즌에 고정된 등급별 점수와 보상 규칙을 받는다. `tiers[]`와 `league.history[].reward`에는 `name`과 무료 다이아 수량 `dia`만 담는다. `divisions`는 낮은 단계부터 나열한 문자열 배열이다. 새 시즌은 V·IV·III·II·I, 구형 시즌은 III·II·I를 쓴다. 앱은 목록 길이로 티어와 진행률을 계산한다. |
| `league.tutorialGames`, `tutorialMode` | 완료한 연습 수(0~3, 대상이 아닌 구형 계정은 −1)와 다음 연습 모드(시작 전과 완료 후 0). |
| `league.current` | `joined` 참여 여부, `placementGames` 배치 완료 수, `placementTarget` 필요 횟수, `placed` 등급 확정 여부. `games`는 공식전 수다. |
| `leagueChange` | 배치전과 공식전 완주 시 시즌, 증감, 등급, 승급 여부와 `placementGames`를 받는다. 배치 1~4판은 등급이 비고 5판에서 확정한다. 공식전의 `placementGames`는 0이다. |

## 카드와 진행도

기본 `GET /user/snapshot`은 `revision`, `inventory`, `motion`, `defense`, `records`를 반환한다. 행동 응답의 `supportsSnapshot`이 true이면 로비는 `?replays=0`을 붙여 `records`를 제외한다. 구형 서버에서는 카드와 진행도만 따로 읽는다. 리플레이는 참여하기를 누를 때 조회한다.

`GET /user/cards` 응답 예시다. 가독성을 위해 보유 카드 중 한 장만 표시했다. [카드별 필드](STORAGE.md#카드와-성장-재료)를 참조한다.

```json
{
  "revision":2,
  "inventory":{
    "Cards":[{
      "Kind":0,"UnitKey":"Rabbit","Attack":9,"Defense":9,"Health":5,
      "AttackGrowth":0,"DefenseGrowth":0,"HealthGrowth":0,
      "Cell":86,"RemainingHealth":17,"ReadyAt":0
    }],
    "CardPoints":[],"AllCardPoint":0,"Potions":3,"Potions30":0,"Potions50":0,"Potions100":0,"RecoveryVersion":2
  }
}
```

`GET /user/progress` 응답 예시다. 서버가 [저장된 보드](STORAGE.md#방어-진행도)에서 카드·재료·골드·이관 및 정산 전용 값을 제외한 뒤 반환한다.

```json
{
  "revision":2,"motion":false,
  "defense":{
    "Version":3,"BoardWidth":20,"BoardHeight":10,"IdleWaves":0,"IdleWaveSeconds":0,"Stage":1,
    "Spawned":1,"Escaped":0,"StageTime":0,"HasWaveProgress":true,
    "LastSpawnTime":0,"HighestClearedStage":0,"AwardedGold":0,
    "Result":0,"Seconds":0,"Started":true,
    "Monsters":[{
      "Cell":80,"Health":11,"MaxHealth":11,"Kind":0,"Ghost":false,
      "PreviousCell":80,"FacingCell":81,"SpawnSecond":0,"AwaitingSpawnAttack":true,
      "StrikeSecond":-1,"Stun":0,"HitSecond":0,"HealthBeforeHit":0
    }]
  }
}
```

## 리플레이와 이력

`GET /user/replays?match=1`은 `revision`, `records`, `opponent`를 반환한다. 튜토리얼은 `records: []`, `opponent: null`, `league.tutorialMode`를 반환한다. 개인 연습 선조회에서는 `offerId`만 보내고 대전 선조회에서는 `offerId`와 `opponent` 입력 해시를 함께 보낸다. 대전은 [서버가 선택한 모드](../Client/docs/INGAME-BATTLE.md#현재-승패와-기록)의 기록 한 건이다. `opponent.nickname`과 `opponent.leagueRank`는 개인 기록이면 해당 프로필, 연습 상대면 `CPU`와 null이다. 매칭 조회는 다음 모드를 뽑지만 라이프와 `revision`은 그대로 유지한다.

`GET /user/replays?match=1&preview=1`은 참여 예정 단계 `league`와 `offerId`, `expiresUtc`를 추가한다. 최신 제안 한 건은 5분 또는 시즌 종료 중 이른 시각까지 유효하다. 선조회는 가입이나 라이프 차감 없이 진행하며 `enter`가 참여를 확정한다. 개인 연습은 라이프를 쓰지 않는다.

[S3 모드](README.md#s3-리플레이)는 다른 UID의 같은 퍼즐 최신 기록과 완주 당시의 닉네임·등급을 반환한다. 튜토리얼은 S3를 사용하지 않는다. 튜토리얼과 배치전은 로컬에서도 제안 만료와 입장 검사를 적용한다. S3 대전과 로컬 배치전·선조회 대전은 `enter`에 마지막 제안의 입력 해시를 보낸다. 마지막 매칭 후 5분 경과, 입장 전 서버 재시작 또는 불일치 시 422이며 재매칭해야 한다. 계정 저장이 성공한 뒤에만 S3에 게시한다. `finish`의 503은 게시만 실패하고 정산은 확정된 경우도 포함한다. 같은 요청 ID와 변경 번호로 재전송하면 중복 정산 없이 게시를 재시도하고, S3 장애가 계속돼도 기존 승인 영수증을 반환한다. [재접속 처리](PROGRESS.md)도 지원한다. Unity는 버킷 키를 직접 지정할 수 없다.

`GET /user/replays`는 첫 `open` 이후 퍼즐별 최신 기록을 최신순으로 최대 세 건 반환한다. 처음 연결할 때 호환되는 기기 기록을 이관했다면 서버에서 아직 완주한 적이 없어도 해당 기록이 보인다. 이관한 기록도 완주한 기록도 없으면 아래처럼 빈 배열을 받는다.

```json
{"revision":2,"records":[]}
```

`records[]`의 각 원소와 `finish`의 `replay`는 **JSON 문자열**이다. 바깥 응답을 읽은 뒤 각 문자열을 [ReplayData](STORAGE.md#리플레이)로 한 번 더 파싱한다. 아래는 문자열 이스케이프를 보여 주려고 내부 필드를 생략한 예시이며 완주 검증용 입력으로 쓸 수 없다.

```json
{"revision":4,"records":["{\"recordId\":\"sample-round\",\"frameCount\":3000,\"finalScore\":2400}"]}
```

`GET /user/history?offset=0&limit=100`은 오래된 순서로 0건을 건너뛰고 최대 100건을 읽는다. `offset`은 0 이상, `limit`은 1~1000이며 범위를 벗어나면 400이다. 생략하면 처음부터 끝까지 조회한다. 아래 배치 이력의 `score`와 `opponentScore`는 감점 후 최종 점수다. 경기 외 행동에는 null이며 단독 경기에서는 상대 점수만 null이다.

```json
{
  "revision":2,
  "events":[{
    "revision":2,"utc":1800000000,"kind":"place","gold":105,"stage":1,
    "goldChange":0,"paidGold":5,"freeDia":1,"paidDia":0,"unitKey":"Rabbit",
    "first":0,"second":86,"lives":5,"idleRewards":[],"puzzleGold":0,
    "recordId":null,"score":null,"opponentScore":null
  }]
}
```

## 실패와 재시도

[AccountStore](AccountStore.cs)는 오류별 고정 JSON 본문을 보장하지 않는다. HTTP 상태를 먼저 확인한다.

| 상태 | 의미와 처리 |
|---|---|
| 400 | 요청 형식·UID·요청 ID 확인. 빈 헤더·중복 헤더·본문 UID 불일치 또는 허용되지 않은 이관 자료도 거절 |
| 403 | 개발용 헤더를 보냈으나 서버의 `EnableDevUid`가 꺼져 있거나 루프백 요청이 아님 |
| 409 | 진행도 생성 전 분리 조회 또는 변경 번호 충돌, 같은 요청 ID로 명령 변경. 계정과 진행도 재확인 |
| 412 | 게임 데이터 버전 불일치. 데이터 갱신 후 재시작 |
| 422 | 현재 상태에서 불가능한 행동 또는 기록 검증 실패. 저장된 상태에서 재개 |
| 503 | 기본 프로필 오류, 진행 저장소·인증 목록·S3 접근 실패. 게스트의 첫 `open` 저장 후 인증 목록만 갱신하지 못한 경우도 포함한다. 원인을 해소한 뒤 같은 요청으로 재시도 |

응답을 잃으면 UID·요청 ID·원래 변경 번호와 동일한 입력을 다시 보낸다. [저장된 영수증](ProgressStorage.cs)은 당시 시각·잔액·보상을 유지한다. `latestRevision`은 현재 변경 번호다. `user.revision`보다 크면 [Unity](../Client/docs/SERVER.md)가 과거 결과를 적용하지 않고 상태를 다시 읽는다. `data`만 바뀌어도 승인 결과를 찾는다. 변경 없는 접속 확인과 거절은 ID를 점유하지 않는다. 구버전 저장본은 직전 요청만 기존 규칙으로 처리한다.
