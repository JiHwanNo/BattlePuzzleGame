# 초기 서버 배포와 운영 비용

[서버 구현 현황](README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [HTTPS JSON 규격](JSON-API.md) · [저장 계획](STORAGE.md#서비스-데이터베이스)

**초기 출시는 서울 리전에서 Amazon ECS와 EC2 `t3.small` 한 대로 시작한다.** 월 운영비 목표는 5만~10만 원이다. 비용을 낮추기 위해 단일 서버의 배포 중단과 장애 복구 시간을 감수한다. 현재 단계는 설계이며 클라우드 배포와 동시 접속 성능 검증은 아직 진행하지 않았다.

## 서비스 구성

```text
Unity ── HTTPS / JSON ──▶ API 도메인
                            │
                 EC2 한 대 · 공인 IPv4 한 개
                 ┌──────────▼─────────────────────────────┐
                 │ Caddy · 호스트에서 HTTPS 처리           │
                 │          ↓ 127.0.0.1:7777              │
                 │ ECS 서비스 · ASP.NET Core 태스크 한 개  │
                 └──────────┬─────────────────┬───────────┘
                            ▼                 ▼
                   Supabase PostgreSQL     Amazon S3
                   계정·진행도·경기 결과    리플레이 JSON 원본
```

| 구성 요소 | 초기 설정과 역할 |
|---|---|
| Unity | [ServiceSettings.ServerBaseUrl](../Client/Assets/02_Scripts/Manager/ServiceSettings.cs)에 환경별 HTTPS 주소를 지정한다. [Main.Apply](../Client/Assets/02_Scripts/Manager/Main.cs)가 첫 요청 전에 적용한다. |
| 네트워크 | 서울 `ap-northeast-2`의 퍼블릭 서브넷 하나, 인터넷 게이트웨이, 고정 공인 IPv4 하나를 사용한다. API 도메인의 A 레코드는 이 주소를 가리킨다. 초기에는 ALB와 NAT Gateway를 두지 않는다. |
| EC2 | Linux x86-64, 2 vCPU, 메모리 2 GiB, gp3 30GB. 호스트가 Caddy와 ECS 에이전트, 게임 서버를 함께 실행한다. |
| Caddy | [자동 HTTPS](https://caddyserver.com/docs/automatic-https)와 [리버스 프록시](https://caddyserver.com/docs/quick-starts/reverse-proxy)를 사용한다. 외부에는 TCP 80·443만 열고 게임 API 호출에는 HTTPS를 사용한다. |
| Amazon ECS | EC2 실행 유형으로 서비스 하나를 운영한다. 목표 태스크 수는 1이다. Linux [host 네트워크 모드](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/networking-networkmode-host.html)로 [Program.Main](Program.cs)의 루프백 바인딩을 유지한다. 게임 서버는 일반 사용자 권한으로 실행하며 7777 포트를 외부에 공개하지 않는다. |
| Supabase | 서버가 PostgreSQL에 계정별 진행도와 거래를 저장한다. IPv4 환경에서는 [공유 연결 풀의 세션 모드](https://supabase.com/docs/guides/database/connecting-to-postgres)를 우선 검토한다. |
| S3 | 서버가 검증한 리플레이 원본을 비공개 버킷에 저장한다. 클라이언트는 게임 서버를 통해 자신의 경기와 허용된 상대 기록을 조회한다. |

### ECS에서 리플레이 읽기와 쓰기

1. 운영용 비공개 버킷을 개발 버킷과 분리한다. [리플레이 정책](README.md#s3-리플레이)의 두 버킷 ARN을 운영용으로 바꿔 게임 서버의 [태스크 IAM 역할](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/task-iam-roles.html)에 연결한다. `ecs-tasks.amazonaws.com`을 신뢰하도록 하고 태스크 정의의 `taskRoleArn`에 역할을 지정한다. 이미지 다운로드와 로그 전송용 `executionRoleArn`은 별도로 둔다.
2. EC2의 host 네트워크에서 ECS 에이전트의 `ECS_ENABLE_TASK_IAM_ROLE_NETWORK_HOST=true`를 확인한다. 컨테이너에 `ReplayS3__Bucket`과 `ReplayS3__Region=ap-northeast-2`를 설정한다. 로컬 실행 프로필·USB 설정·고정 키는 배포하지 않는다. [S3ReplayStore](S3ReplayStore.cs)는 AWS SDK가 받은 태스크의 임시 자격 증명을 사용한다.
3. 배포 후 두 테스트 계정으로 [경기 완료와 매칭](JSON-API.md#리플레이와-이력)을 확인한다. 한 계정이 완주하면 서버가 검증한 최신 기록을 업로드한다. 다른 계정으로 매칭할 때 서버가 목록을 조회하고 호환 기록을 내려받아 게임에 전달하는지 확인한다. [현재 저장 구조](STORAGE.md#리플레이)는 계정·모드별 최신 한 건을 유지한다.

## 월 운영비

2026년 12월 16일 확인한 서울 리전 온디맨드 단가, 월 730시간, 환율 1달러당 1,400원을 가정한다. 무료 크레딧과 약정 할인은 적용하지 않았다. 원화는 항목별 반올림 전 금액을 합산해 계산했다.

| 항목 | 계산 기준 | 월 비용 |
|---|---|---:|
| [ECS 관리](https://aws.amazon.com/ecs/pricing/) | 직접 운영하는 EC2 사용 | $0 |
| [EC2 t3.small](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonEC2/current/ap-northeast-2/index.csv) | $0.026 × 730시간 | $18.98 |
| [EBS gp3](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonEC2/current/ap-northeast-2/index.csv) | $0.0912 × 30GB | $2.74 |
| [공인 IPv4](https://aws.amazon.com/vpc/pricing/) | $0.005 × 730시간 × 1개 | $3.65 |
| [Supabase Pro](https://supabase.com/pricing) | 조직 하나, Micro 프로젝트 하나, 기본 컴퓨팅 크레딧 적용 | $25.00 |
| **초기 출시 기본비** | **약 7만 500원** | **$50.37** |

| 단계 | 운영 방식 | 월 기본비 예상 |
|---|---|---:|
| 개발 | 로컬 실행, 필요 시 Supabase Free 한도 내 사용 | 약 0원 |
| 외부 테스트 | EC2 한 대와 Supabase Free. 일주일간 비활성 시 프로젝트가 일시 중지될 수 있음 | 약 3만 5,500원 |
| 초기 출시 | 같은 EC2와 Supabase Pro | 약 7만 500원 |

외부 테스트와 출시는 순차 운영을 가정했다. 두 환경을 동시에 유지하면 추가 인스턴스와 DB 프로젝트 비용을 더한다.

### 사용량에 따라 달라지는 비용

- [서울 S3 Standard 단가](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonS3/current/ap-northeast-2/index.csv)로 월평균 10GB 보관, PUT 10만 건, GET 10만 건이면 저장 $0.25, 쓰기 $0.45, 읽기 $0.035다. 합계는 약 1,030원이다. 예시 사용량이며 실제 보관 기간은 미정이다.
- [T3 CPU 크레딧](https://aws.amazon.com/ec2/instance-types/t3/)은 장시간 리플레이 검증에 영향을 준다. 기본 성능은 vCPU당 20%다. Unlimited에서 지속적으로 초과하면 추가 비용이 생길 수 있다. Standard에서는 크레딧 소진 시 처리량이 제한된다.
- 인터넷 전송, 로그, 컨테이너 이미지 보관, 도메인·DNS, 스냅샷, DB 초과 사용량, 세금과 환율 변동은 기본비에서 제외했다.
- 월 10만 원은 운영 목표다. 실제 결제액이 자동으로 제한되지는 않는다. AWS와 Supabase 청구액을 합산해 월 예상액이 8만 원을 넘으면 로그·전송량·CPU·DB 순으로 증가 원인을 점검한다.

## 외부 테스트 전 준비

1. 배포 시 `EnableLocalAccount`와 `EnableDevUid`를 모두 끈다. [세션](AUTH.md)이 없는 게임 요청과 임의 UID를 거부하는지 확인한다. [Google·Apple 반환 주소와 비밀값](PROVIDERS.md), Data Protection 키의 영속 저장, 인증 경로별 요청 제한, HTTPS와 민감 로그 제외를 점검한다.
2. [행동 처리](ProgressActions.cs)의 변경 번호와 재전송 규칙을 보존한다. 계정별 변경 번호 확인, 재화 반영, 이력 저장은 한 DB 트랜잭션으로 처리한다. 서로 다른 계정의 요청은 독립적으로 처리한다.
3. [완주 검증](GameRules.cs) 뒤 정산과 게시 대기 정보를 함께 확정하고 [계정별·퍼즐별 최신 키](STORAGE.md#서비스-데이터베이스)로 S3에 원본을 교체한다. 재시도 시 이미 확정한 경기를 다시 정산하지 않는다. 정산 저장에 실패한 기록은 업로드하지 않는다. 탈퇴 정리를 위해 게시한 모든 버킷의 대상 경로에 `s3:DeleteObject` 권한과 이전 버전의 보관 기한이 필요하다.
4. [서버 프로젝트](PuzzleGame.Server.csproj)의 공용 엔진과 게임 규칙을 같은 이미지에 넣고 버전별로 보관한다. [게임 데이터 버전](JSON-API.md#서버-상태와-계정)과 퍼즐 규칙·맵이 해당 앱 빌드와 맞는지 확인한다.
5. 테스트 계정으로 로그인, 카드 배치, 완주, 응답 유실 후 재시도, 재접속, 상대 기록 재생을 확인한다. 서버 교체 후에도 계정별 잔액과 리플레이를 복구할 수 있어야 한다.

## 동시 접속 부하 검증

첫 시험 목표는 **동시 접속 100명**이다. 실제 수용 한도는 다음 부하를 배포 후보 환경에서 측정해 정한다. 같은 EC2 안에서 ECS 태스크를 늘려도 호스트의 CPU와 메모리 총량은 그대로다.

| 동시 접속 | 모두 접속을 유지할 때 초당 세션 조회 | 모두 연속 대전 중일 때 초당 finish |
|---:|---:|---:|
| 50명 | 약 1.7건 | 약 0.83건 |
| 100명 | 약 3.3건 | 약 1.67건 |
| 200명 | 약 6.7건 | 약 3.33건 |

각 열은 개별 시나리오다. 로비와 대전 인원은 나눠 계산한다. [방어 화면](../Client/Assets/02_Scripts/Lobby/LobbyDefenseView.cs)은 다음 행동에 전투 경과 초를 포함하고 미저장 전투 30초마다 저장한다. 또한 도전 종료·카드 파괴 시 추가 요청을 보낸다. [Main.Update](../Client/Assets/02_Scripts/Manager/Main.cs)는 약 30초마다 `GET /user/session`으로 조회한다. 로비 전투 저장은 별도 부하다. 대전은 60초마다 완주한다고 가정했다. 준비·결과 대기와 추가 조회는 계산에서 뺐다.

### 시험 절차와 판정안

1. 독립 계정 50명, 100명, 200명 순으로 늘린다. 각 단계에서 로비 방어, 대전, 두 흐름이 섞인 경우를 따로 측정한다. 계정 조회와 복귀 시 카드·진행도·기록 조회도 포함한다.
2. 세 퍼즐 모드의 실제 입력과 양쪽 방어 기록을 사용한다. 경기 종료가 분산된 경우와 100명이 10초 안에 완주하는 경우를 비교한다. 후자는 초당 평균 10건의 재검증이 필요하다.
3. 초기 합격 기준안은 요청 95%의 응답 시간이 일반 행동 300ms 이내, 완주 2초 이내이며 정상 요청의 서버 오류·시간 초과 비율은 0.1% 미만이다. 중복 지급과 기록 유실은 한 건이라도 발생하면 실패다.
4. 짧은 시험을 통과하면 목표 부하에서 24시간 동안 CPU 크레딧과 추가 과금, 메모리, DB 연결 대기, 응답 지연을 관찰한다. 통과한 최대 단계와 월 예상 비용을 함께 기록한다.

## 배포와 확장

- **배포** — 같은 호스트의 7777 포트를 동시에 두 태스크가 쓸 수 없다. [ECS 배포 설정](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/deployment-type-ecs.html)은 초기안으로 `minimumHealthyPercent=0`, `maximumPercent=100`을 사용한다. 점검 시간에 기존 태스크를 종료한 뒤 새 버전을 실행한다. 이때 일시 중단이 발생한다.
- **복구** — [GET /health](Program.cs)의 상태와 버전을 확인하고 테스트 계정의 조회 및 저장을 점검한다. 실패하면 이전 호환 버전으로 복귀한다. 호스트 장애 시에는 대체 EC2에 ECS와 Caddy를 복원하고 고정 주소를 다시 연결한다.
- **확장** — 응답 시간과 오류 기준을 반복해서 넘기면 게임 판정 CPU와 DB 대기를 분리해 측정한다. 인스턴스 사양 조정이나 저장 처리 개선 후 재검증한다. 배포 중단을 감당할 수 없으면 여러 가용 영역의 EC2와 ALB 구성을 별도 견적한다.
- **자동 확장** — 여러 서버에서 재시도와 정산이 일치하는지 검증한 뒤 [ECS 서비스 자동 확장](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/service-auto-scaling.html)과 EC2 용량 확장을 함께 검토한다. 초기에는 Fargate 전환과 자동 증설을 보류한다.
