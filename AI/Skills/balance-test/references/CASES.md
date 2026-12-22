# 카드와 스테이지 밸런스 테스트 케이스

[스킬 사용법](../SKILL.md) · [현재 수치와 목표](../../../../Client/docs/BALANCE.md) · [고정 좌표와 26행 기준](../../../../Client/docs/LOBBY-TEST.md)

## 실행

저장소 루트에서 PowerShell 7과 .NET 10을 사용한다. 기본 명령은 이 표와 [추가 관찰 표](EXTENDED.md), [범위와 비교 기준](RANGES.md)를 포함해 `references` 폴더 바로 아래의 모든 Markdown 표를 측정한다. 결과는 `build/balance/`에 매번 별도 Markdown으로 남는다.

```powershell
./AI/Skills/balance-test/scripts/Run-Balance.ps1
./AI/Skills/balance-test/scripts/Run-Balance.ps1 -Case card
./AI/Skills/balance-test/scripts/Run-Balance.ps1 -Case loop-20
./AI/Skills/balance-test/scripts/Run-Balance.ps1 -Case 'order,limit,repeat-next-s25'
./AI/Skills/balance-test/scripts/Run-Balance.ps1 -Cases ./AI/Skills/balance-test/references/CASES.md
./AI/Skills/balance-test/scripts/Run-Balance.ps1 -Full
```

## 조건표

표 안의 행을 복사해 ID와 실험 조건을 바꾼다. 임시 사본은 기본 폴더 밖에 두고 `-Cases 파일경로` 또는 `-Cases 폴더경로`로 지정한다. 폴더 안의 ID는 파일 간에도 고유해야 한다. 각 파일에 표를 하나만 두고 앞뒤 HTML 주석과 머리글을 유지한다. 빈 행은 넣지 않는다.

<!-- balance-cases -->
| ID | 단계 | 시드 | 표본 | 퍼즐 | 추가 골드 | 배치 | 추가 카드 | 기준 성공 | 확인할 점 |
|---|---:|---:|---:|---:|---:|---|---|---:|---|
| early-first | 1 | 1 | 200 | 0 | 0 | best | draw | 200 | 시작 카드로 첫 경로와 후속 경로를 막는가 |
| early-second | 2 | 1 | 200 | 0 | 0 | best | draw | 127 | 첫 클리어 후 여섯 장으로 통과하는가 |
| early-third | 3 | 1 | 200 | 0 | 0 | best | draw | 89 | 여덟 출현 경로가 열릴 때 난이도 |
| early-guard | 4 | 1 | 200 | 0 | 0 | best | draw | 94 | 첫 호위병의 영향 |
| early-fifth | 5 | 1 | 200 | 0 | 0 | best | draw | 80 | 두 초 간격 편성의 첫 고비 |
| income-base | 5 | 1 | 100 | 0 | 0 | best | draw | 46 | 스테이지 수입만 사용 |
| income-below | 5 | 1 | 100 | 0 | 8 | best | draw | 46 | 179골드로 12번째 팩 구매 직전 |
| income-pack | 5 | 1 | 100 | 0 | 9 | best | draw | 64 | 180골드로 12번째 팩 구매 |
| income-pair | 5 | 1 | 100 | 0 | 24 | best | draw | 82 | 195골드로 13번째 팩 구매 |
| income-puzzle | 5 | 1 | 100 | 1 | 0 | best | draw | 96 | 이전 단계마다 퍼즐 한 판 |
| gift-five | 5 | 1 | 200 | 0 | 30 | best | draw | 157 | 상점의 무료 선물 1회 포함 |
| gift-ten | 10 | 1 | 200 | 0 | 30 | best | draw | 142 | 상점의 무료 선물 1회 포함 |
| income-double | 5 | 1 | 100 | 2 | 0 | best | draw | 100 | 이전 단계마다 유료 입장 완주 두 판의 골드만 가산 |
| income-tester | 5 | 1 | 100 | 0 | 1000 | best | draw | 100 | 로컬 테스트 초기 골드의 왜곡 |
| route-1 | 10 | 1 | 100 | 0 | 0 | 1 | draw | 50 | 처음 아래로 유도 |
| route-2 | 10 | 1 | 100 | 0 | 0 | 2 | draw | 6 | 처음 중앙으로 유도 |
| route-3 | 10 | 1 | 100 | 0 | 0 | 3 | draw | 34 | 처음 위로 유도 |
| route-best | 10 | 1 | 100 | 0 | 0 | best | draw | 62 | 세 배치 중 첫 성공까지 시도 |
| card-draw | 5 | 1 | 100 | 0 | 0 | best | draw | 46 | 비교용 무작위 덱 |
| card-rabbit | 5 | 1 | 100 | 0 | 0 | best | Rabbit | 99 | 토끼 사수 집중 |
| card-turtle | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyTurtle | 92 | 새싹거북 집중 |
| card-bee | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/BeeBolt | 100 | 빠른 원거리와 전이 |
| card-owl | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/OwlMoon | 90 | 넓고 느린 원거리 |
| card-chick | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/ChickEgg | 0 | 좁고 빠른 근접 |
| card-rhino | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/RhinoMelon | 59 | 느린 근접과 밀치기 |
| card-mixed | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Prefab/LobbyTurtle | 100 | 원거리와 근접 교대 |
| card-support | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Prefab/LobbyRoster/FrogLily | 100 | 가속 지원 조합 |
| card-wall | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/ArmadilloAmber | 0 | 공격하지 않는 방벽 대조군 |
| card-fox | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/FoxSpark | 100 | 불꽃여우 집중 |
| card-cat | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/CatFrost | 100 | 서리고양이 집중 |
| card-squirrel | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/SquirrelAcorn | 100 | 도토리다람쥐 집중 |
| card-penguin | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/PenguinBubble | 100 | 방울펭귄 집중 |
| card-hedge | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/HedgeChestnut | 93 | 밤송이고슴도치 집중 |
| card-bear | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/BearHoney | 0 | 꿀단지곰 집중 |
| card-panda | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/PandaBamboo | 95 | 대나무판다 집중 |
| card-frog | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/FrogLily | 98 | 수련개구리 집중 |
| card-crab | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/CrabCoral | 13 | 산호게 집중 |
| card-snail | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/SnailBerry | 100 | 딸기달팽이 집중 |
| card-sheep | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/SheepCloud | 100 | 구름양 집중 |
| card-beaver | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/BeaverLog | 0 | 통나무비버 집중 |
| card-walrus | 5 | 1 | 100 | 0 | 0 | best | Prefab/LobbyRoster/WalrusIce | 100 | 얼음바다코끼리 집중 |
| trap-base | 5 | 1 | 100 | 0 | 0 | best | Rabbit | 99 | 트랩을 추가하지 않은 대조군 |
| trap-beaver | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapFire | 2 | 재충전 지원과 불 트랩 |
| trap-water | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit,TrapWater,TrapFire | 1 | 물·불 순서로 획득 |
| trap-fire | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit,TrapFire,TrapWater | 1 | 불·물 순서로 획득 |
| trap-slow | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit,TrapIce,TrapMud | 7 | 감속과 진흙 |
| trap-bolt | 5 | 1 | 100 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit,Trap,TrapLightning | 2 | 마비와 번개 |
| loop-10 | 10 | 1 | 200 | 0 | 0 | best | draw | 109 | 반복 편성 전후의 성공과 시간 초과 |
| loop-11 | 11 | 1 | 200 | 0 | 0 | best | draw | 200 | 반복 편성 전후의 성공과 시간 초과 |
| loop-15 | 15 | 1 | 200 | 0 | 0 | best | draw | 198 | 반복 편성 전후의 성공과 시간 초과 |
| loop-16 | 16 | 1 | 200 | 0 | 0 | best | draw | 200 | 반복 편성 전후의 성공과 시간 초과 |
| loop-19 | 19 | 1 | 200 | 0 | 0 | best | draw | 200 | 반복 편성 전후의 성공과 시간 초과 |
| loop-20 | 20 | 1 | 200 | 0 | 0 | best | draw | 101 | 반복 편성 전후의 성공과 시간 초과 |
| hold-3d | 3 | 201 | 100 | 0 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 방어만 |
| hold-3p | 3 | 201 | 100 | 1 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 퍼즐 병행 |
| hold-5d | 5 | 201 | 100 | 0 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 방어만 |
| hold-5p | 5 | 201 | 100 | 1 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 퍼즐 병행 |
| hold-10d | 10 | 201 | 100 | 0 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 방어만 |
| hold-10p | 10 | 201 | 100 | 1 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 퍼즐 병행 |
| hold-20d | 20 | 201 | 100 | 0 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 방어만 |
| hold-20p | 20 | 201 | 100 | 1 | 0 | best | draw | - | 기존 200개와 겹치지 않는 시드에서 퍼즐 병행 |
<!-- /balance-cases -->

## 입력과 판정

2026-12-22 작업본의 게임 데이터 `6de9ca927d87`에서 두 번 측정해 성공 수가 일치한 51건을 변경 전후 비교 기준으로 두었다. 기준은 당시 결과이며 권장 난이도는 [밸런스 목표](../../../../Client/docs/BALANCE.md#로비-스테이지)에서 확인한다. 별도 시드 8건은 관찰용으로 둔다.

- ID는 영문 소문자 그룹과 영문 소문자·숫자 이름을 하이픈 하나로 잇는다. `all`은 전체 선택용으로 예약한다. 단계는 1~100, 시작 시드는 1~2,147,473,647, 표본은 1~10,000이다. 시드 201과 표본 100이면 201~300이다. [단계 범위](RANGES.md)는 관찰 전용으로 `2..20`처럼 쓴다.
- 이전 단계를 각각 한 번 성공했다고 가정한다. 이전 단계별 처치·첫 보상에 `퍼즐 × 첫 입장 완주 골드`를 단계마다 더하고 추가 골드를 전체에서 한 번 더한다. 퍼즐 0~100, 추가 골드 0~1,000,000이다. 라이프·자동 방어·재도전 수입·강화·합성은 포함하지 않는다.
- `draw`는 실제 로비 뽑기를 사용한다. [카드 ID](../../../../Client/Assets/04_Resources/GameData/LobbyUnitCatalog.xml)를 쉼표로 나열하면 시작 세 장을 유지하고 추가 뽑기의 **종류만** 순환 교체한다. 난수와 보너스는 유지한다. 추가 뽑기로 수열을 한 번도 완성할 수 없으면 입력 오류다. 마지막 반복은 일부만 뽑을 수 있다. 트랩 획득 순서만 비교할 때는 수량이 같은 [order 실험](RANGES.md)을 사용한다.
- 1단계는 표의 고정 조건만 지원한다. 이후 1·2·3은 첫 통로가 아래·중앙·위인 배치다. `best`는 순서대로 시도하고 첫 성공에서 멈춘다. [배치 코드](../../../../Client/Tests/PuzzleCore/LobbyBalance.cs)는 유닛을 최대 63장 배치한다. 보유 수와 실제 배치 수를 구별한다.
- 기준 성공은 성공 **시드 수**다. `-`는 관찰만 한다. 출력의 차이는 측정 성공 수에서 기준을 뺀 값이다. 기준 차이가 나면 시드, 표본, 덱, 비용, XML과 배치 로직을 확인한다. 비교가 끝나기 전 기준을 바꾸지 않는다.
- 성공률은 시드별 한 번만 세고, 돌파·시간 초과는 모든 실패 시도를 센다. 시간은 성공한 시드의 첫 성공 시점에서 계산한 웨이브당 초의 중앙값이다. 성공이 없으면 `-`다. 실제 첫 시도 성공률과 다르다.
- `early`와 `loop`는 [단계 표](../../../../Client/docs/LOBBY-TEST.md)의 주요 구간이다. `hold`는 별도 시드로 같은 경향인지 살핀다. `income`은 구매한 장수, `route`는 우회에 따른 시간 초과, `card`는 같은 단계와 예산에서 특성과 배치가 함께 만든 차이를 본다.

## 실제 플레이로 확인할 항목

| 상황 | 고정할 조건 | 바꿀 조건 | 기록할 결과 |
|---|---|---|---|
| 첫 실패 후 재도전 | 1단계 같은 시작 세 장 | 마비 (9,5) → (10,7) | 첫 돌파 행과 실패 안내를 보고 옮길 수 있는지 |
| 물·불 연계 | 2단계 [여섯 장의 배치](../../../../Client/docs/LOBBY-TEST.md) | 물과 불 위치만 교환 | 여섯 번째 적의 젖음·처치와 트랩 발동 순서 |
| 봉쇄와 우회 | 같은 카드와 스테이지 | 10열 중앙 통로 한 칸 개방·폐쇄 | 최초 파괴 초, 통로 복구, 재배치 비용 |
| 19→20단계 | 같은 덱과 추가 구매 없음 | 아래쪽 우회와 중앙 통로 | 적 돌파와 시간 초과 구분, 남은 적 수 |
| 배틀 영향 | 같은 양측 입력·방어선과 시드 | 카드 수치 한 항목 | 소환 수가 같은지 확인한 뒤 처치·생존·최종 점수 비교 |

실제 플레이 결과는 자동 실행 결과와 분리한다. 각 비교의 버전, 조건, 관찰값, 예상과 다른 점, 미실행 사유를 남긴다.
