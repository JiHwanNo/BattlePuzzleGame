# 로비 추가 관찰 60건

[밸런스 테스트 스킬](../SKILL.md) · [입력 규칙](CASES.md#입력과-판정) · [기본 배치](../../../../Client/docs/LOBBY-TEST.md)

시드 301~500으로 각 조건을 독립 실행한다. 기본표와 겹치지 않는 시드에서 경향을 확인하는 용도다. 성공 수가 0이나 200인 조건도 목표로 고정하지 않는다. 저장소 루트에서 전체를 실행하거나 아래 두 번째 명령처럼 그룹 하나를 선택한다.

```powershell
$runner = './AI/Skills/balance-test/scripts/Run-Balance.ps1'
$cases = './AI/Skills/balance-test/references/EXTENDED.md'
& $runner -Cases $cases
& $runner -Cases $cases -Case late
```

| 그룹 | 비교 목적 |
|---|---|
| path | 5·10·20단계에서 세 배치별로 이전 단계당 퍼즐 한 판의 수입 효과를 본다. |
| pack | 15골드짜리 팩을 한 장 더 살 수 있는 경계를 비교한다. 비용·보상 변경 후에는 보유 장수 차이가 한 장인지 확인한다. |
| mix | 토끼 사수 두 장에 이어 세 번째 유닛과 네 번째 카드 종류를 바꾼다. 트랩을 넣으면 유닛 수도 달라져 경로가 바뀔 수 있다. |
| compare | 1번 배치에서 토끼 사수 두 장과 통나무비버 한 장을 고정하고 네 번째 트랩만 바꾼다. |
| late | 20단계 이후 반복 편성에서 돌파와 시간 초과를 구분한다. 유닛 최대 63장인 자동 배치의 한계를 고려한다. |

<!-- balance-cases -->
| ID | 단계 | 시드 | 표본 | 퍼즐 | 추가 골드 | 배치 | 추가 카드 | 기준 성공 | 확인할 점 |
|---|---:|---:|---:|---:|---:|---|---|---:|---|
| path-5x1p0 | 5 | 301 | 200 | 0 | 0 | 1 | draw | - | 배치 1 고정, 방어만 |
| path-5x1p1 | 5 | 301 | 200 | 1 | 0 | 1 | draw | - | 배치 1 고정, 퍼즐 병행 |
| path-5x2p0 | 5 | 301 | 200 | 0 | 0 | 2 | draw | - | 배치 2 고정, 방어만 |
| path-5x2p1 | 5 | 301 | 200 | 1 | 0 | 2 | draw | - | 배치 2 고정, 퍼즐 병행 |
| path-5x3p0 | 5 | 301 | 200 | 0 | 0 | 3 | draw | - | 배치 3 고정, 방어만 |
| path-5x3p1 | 5 | 301 | 200 | 1 | 0 | 3 | draw | - | 배치 3 고정, 퍼즐 병행 |
| path-10x1p0 | 10 | 301 | 200 | 0 | 0 | 1 | draw | - | 배치 1 고정, 방어만 |
| path-10x1p1 | 10 | 301 | 200 | 1 | 0 | 1 | draw | - | 배치 1 고정, 퍼즐 병행 |
| path-10x2p0 | 10 | 301 | 200 | 0 | 0 | 2 | draw | - | 배치 2 고정, 방어만 |
| path-10x2p1 | 10 | 301 | 200 | 1 | 0 | 2 | draw | - | 배치 2 고정, 퍼즐 병행 |
| path-10x3p0 | 10 | 301 | 200 | 0 | 0 | 3 | draw | - | 배치 3 고정, 방어만 |
| path-10x3p1 | 10 | 301 | 200 | 1 | 0 | 3 | draw | - | 배치 3 고정, 퍼즐 병행 |
| path-20x1p0 | 20 | 301 | 200 | 0 | 0 | 1 | draw | - | 배치 1 고정, 방어만 |
| path-20x1p1 | 20 | 301 | 200 | 1 | 0 | 1 | draw | - | 배치 1 고정, 퍼즐 병행 |
| path-20x2p0 | 20 | 301 | 200 | 0 | 0 | 2 | draw | - | 배치 2 고정, 방어만 |
| path-20x2p1 | 20 | 301 | 200 | 1 | 0 | 2 | draw | - | 배치 2 고정, 퍼즐 병행 |
| path-20x3p0 | 20 | 301 | 200 | 0 | 0 | 3 | draw | - | 배치 3 고정, 방어만 |
| path-20x3p1 | 20 | 301 | 200 | 1 | 0 | 3 | draw | - | 배치 3 고정, 퍼즐 병행 |
| pack-5g8 | 5 | 301 | 200 | 0 | 8 | best | draw | - | 다음 팩 구매 직전 |
| pack-5g9 | 5 | 301 | 200 | 0 | 9 | best | draw | - | 다음 팩 구매 직후 |
| pack-10g4 | 10 | 301 | 200 | 0 | 4 | best | draw | - | 다음 팩 구매 직전 |
| pack-10g5 | 10 | 301 | 200 | 0 | 5 | best | draw | - | 다음 팩 구매 직후 |
| pack-20g9 | 20 | 301 | 200 | 0 | 9 | best | draw | - | 다음 팩 구매 직전 |
| pack-20g10 | 20 | 301 | 200 | 0 | 10 | best | draw | - | 다음 팩 구매 직후 |
| mix-5rabbitnone | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit | - | 네 번째마다 사수 획득 |
| mix-5rabbitfire | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,TrapFire | - | 네 번째마다 불 트랩 획득 |
| mix-5hedgenone | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/HedgeChestnut,Rabbit | - | 네 번째마다 사수 획득 |
| mix-5hedgefire | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/HedgeChestnut,TrapFire | - | 네 번째마다 불 트랩 획득 |
| mix-5beavernone | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,Rabbit | - | 네 번째마다 사수 획득 |
| mix-5beaverfire | 5 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapFire | - | 네 번째마다 불 트랩 획득 |
| mix-10rabbitnone | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,Rabbit | - | 네 번째마다 사수 획득 |
| mix-10rabbitfire | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Rabbit,TrapFire | - | 네 번째마다 불 트랩 획득 |
| mix-10hedgenone | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/HedgeChestnut,Rabbit | - | 네 번째마다 사수 획득 |
| mix-10hedgefire | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/HedgeChestnut,TrapFire | - | 네 번째마다 불 트랩 획득 |
| mix-10beavernone | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,Rabbit | - | 네 번째마다 사수 획득 |
| mix-10beaverfire | 10 | 301 | 200 | 0 | 0 | best | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapFire | - | 네 번째마다 불 트랩 획득 |
| late-21p0 | 21 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-21p1 | 21 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| late-24p0 | 24 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-24p1 | 24 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| late-25p0 | 25 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-25p1 | 25 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| late-26p0 | 26 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-26p1 | 26 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| late-29p0 | 29 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-29p1 | 29 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| late-30p0 | 30 | 301 | 200 | 0 | 0 | best | draw | - | 20단계 이후 반복 구간 방어만 |
| late-30p1 | 30 | 301 | 200 | 1 | 0 | best | draw | - | 20단계 이후 반복 구간 퍼즐 병행 |
| compare-5trap | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,Trap | - | 1번 배치에서 트랩만 교체 |
| compare-5trapfire | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapFire | - | 1번 배치에서 트랩만 교체 |
| compare-5trapice | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapIce | - | 1번 배치에서 트랩만 교체 |
| compare-5traplightning | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapLightning | - | 1번 배치에서 트랩만 교체 |
| compare-5trapwater | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapWater | - | 1번 배치에서 트랩만 교체 |
| compare-5trapmud | 5 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapMud | - | 1번 배치에서 트랩만 교체 |
| compare-10trap | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,Trap | - | 1번 배치에서 트랩만 교체 |
| compare-10trapfire | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapFire | - | 1번 배치에서 트랩만 교체 |
| compare-10trapice | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapIce | - | 1번 배치에서 트랩만 교체 |
| compare-10traplightning | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapLightning | - | 1번 배치에서 트랩만 교체 |
| compare-10trapwater | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapWater | - | 1번 배치에서 트랩만 교체 |
| compare-10trapmud | 10 | 301 | 200 | 0 | 0 | 1 | Rabbit,Rabbit,Prefab/LobbyRoster/BeaverLog,TrapMud | - | 1번 배치에서 트랩만 교체 |
<!-- /balance-cases -->
