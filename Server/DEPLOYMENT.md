# 초기 서버 배포와 운영 비용

[서버 구현 현황](README.md) · [계정 확인 사양](../Client/docs/GAME-FLOW.md#서버-계정-확인) · [HTTPS JSON 규격](JSON-API.md) · [저장 계획](STORAGE.md#서비스-데이터베이스)

**글로벌 출시 후보는 한 리전에서 게임 API와 PostgreSQL 쓰기를 처리하고 정적 콘텐츠를 CDN으로 배포하는 구성이다.** 서울 가격은 비교 기준이다. 실제 리전과 DB 제공자는 확정하지 않았다. 월 운영비 목표는 5만~10만 원이다. 클라우드 배포와 지역별 부하 검증은 아직 진행하지 않았다.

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
                   PostgreSQL              Amazon S3
                   진행·영수증·이력        리플레이 JSON 원본
```

| 구성 요소 | 초기 설정과 역할 |
|---|---|
| Unity | [ServiceSettings.ServerBaseUrl](../Client/Assets/02_Scripts/Manager/ServiceSettings.cs)에 환경별 HTTPS 주소를 지정한다. [Main.Apply](../Client/Assets/02_Scripts/Manager/Main.cs)가 첫 요청 전에 적용한다. |
| 네트워크 | 서울 `ap-northeast-2`의 퍼블릭 서브넷 하나, 인터넷 게이트웨이, 고정 공인 IPv4 하나를 사용한다. API 도메인의 A 레코드는 이 주소를 가리킨다. 초기에는 ALB와 NAT Gateway를 두지 않는다. |
| EC2 | Linux x86-64, 2 vCPU, 메모리 2 GiB, gp3 30GB. 호스트가 Caddy와 ECS 에이전트, 게임 서버를 함께 실행한다. |
| Caddy | [자동 HTTPS](https://caddyserver.com/docs/automatic-https)와 [리버스 프록시](https://caddyserver.com/docs/quick-starts/reverse-proxy)를 사용한다. 외부에는 TCP 80·443만 열고 게임 API 호출에는 HTTPS를 사용한다. |
| Amazon ECS | EC2 실행 유형으로 서비스 하나를 운영한다. 목표 태스크 수는 1이다. Linux [host 네트워크 모드](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/networking-networkmode-host.html)로 [Program.Main](Program.cs)의 루프백 바인딩을 유지한다. 게임 서버는 일반 사용자 권한으로 실행하며 7777 포트를 외부에 공개하지 않는다. |
| PostgreSQL | [진행 저장](POSTGRES.md) 후보는 게임 API와 같은 리전의 비공개 RDS 또는 Supabase다. Supabase를 IPv4에서 연결할 때는 [공유 연결 풀의 세션 모드](https://supabase.com/docs/guides/database/connecting-to-postgres)를 검토한다. DB에 계정과 진행을 함께 보관하고 Apple 자격 보호 키는 별도로 백업한다. |
| S3 | 서버가 검증한 리플레이 원본을 비공개 버킷에 저장한다. 클라이언트는 게임 서버를 통해 자신의 경기와 허용된 상대 기록을 조회한다. |

### ECS에서 리플레이 읽기와 쓰기

1. 운영용 비공개 버킷을 개발 버킷과 분리한다. [리플레이 정책](README.md#s3-리플레이)의 두 버킷 ARN을 운영용으로 바꿔 게임 서버의 [태스크 IAM 역할](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/task-iam-roles.html)에 연결한다. `ecs-tasks.amazonaws.com`을 신뢰하도록 하고 태스크 정의의 `taskRoleArn`에 역할을 지정한다. 이미지 다운로드와 로그 전송용 `executionRoleArn`은 별도로 둔다.
2. EC2의 host 네트워크에서 ECS 에이전트의 `ECS_ENABLE_TASK_IAM_ROLE_NETWORK_HOST=true`를 확인한다. 컨테이너에 `ReplayS3__Bucket`과 `ReplayS3__Region=ap-northeast-2`를 설정한다. 로컬 실행 프로필·USB 설정·고정 키는 배포하지 않는다. [S3ReplayStore](S3ReplayStore.cs)는 AWS SDK가 받은 태스크의 임시 자격 증명을 사용한다.
3. 배포 후 두 테스트 계정으로 [경기 완료와 매칭](JSON-API.md#리플레이와-이력)을 확인한다. 한 계정이 완주하면 서버가 검증한 최신 기록을 업로드한다. 다른 계정으로 매칭할 때 서버가 목록을 조회하고 호환 기록을 내려받아 게임에 전달하는지 확인한다. [현재 저장 구조](STORAGE.md#리플레이)는 계정·모드별 최신 한 건을 유지한다.

## 글로벌 출시 검토

- [비동기 대전](PROGRESS.md)은 매 입력을 서버에 보내지 않는다. Unity가 퍼즐을 진행하고 서버는 입장과 완주를 확인한다. 배포 첫 단계에서는 모든 지역의 계정·재화·대전 결과를 한 곳에서 확정한다. 월드 리그도 같은 UID와 시즌을 사용한다.
- 콘텐츠 팩과 버전별 정적 리소스는 [CloudFront](https://docs.aws.amazon.com/AmazonCloudFront/latest/DeveloperGuide/Introduction.html)로 배포한다. 인증·계정·구매 응답은 캐시하지 않는다. 비공개 리플레이도 게임 API에서 권한을 검사한다.
- 한국·일본 중심이면 서울, 동남아 중심이면 싱가포르, 북미 중심이면 미국 리전을 후보로 삼는다. 주요 국가의 실제 통신망에서 타이틀부터 로비까지, 상점 승인, 대전 입장, 결과 정산의 중앙값·95백분위수·오류율을 각각 측정한다. 예상 유저 비중과 가장 느린 주요 국가의 결과를 함께 본다.
- 예를 들어 왕복 200ms인 지역에서 `identity → open → snapshot` 세 요청만 순차 호출해도 네트워크 대기만 약 600ms다. 실제 측정값에는 인증·연결·판정·전송 시간도 포함한다. 지연이 크면 요청 통합과 응답 크기 축소부터 검토한다.
- [RDS Multi-AZ](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/Concepts.MultiAZSingleStandby.html)는 한 리전의 DB 장애에 대비한다. 게임 서버 한 대, 메모리의 접근 세션과 매칭 제안은 계속 단일 장애 지점이다. 추가 서버를 띄우기 전에 세션·매칭 상태 공유와 동시 로그인 차단을 검증한다.
- 해외 읽기 부하가 크면 순위·종료 시즌처럼 약간의 지연을 허용하는 데이터부터 캐시하거나 [읽기 복제본](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/USER_ReadRepl.html)을 검토한다. 비동기 복제 지연이 있으므로 계정 복구와 구매 직후 잔액은 원본에서 읽는다. 리전 장애 대비는 백업 복원 시간과 허용 가능한 데이터 손실을 정한 뒤 별도 설계한다.

## 월 운영비

2027년 1월 1일 확인한 서울 리전 온디맨드 단가, 월 730시간, 환율 1달러당 1,400원을 가정한다. 무료 크레딧과 약정 할인은 적용하지 않았다. 원화는 항목별 반올림 전 금액을 합산해 계산했다.

| 항목 | 계산 기준 | 월 비용 |
|---|---|---:|
| [ECS 관리](https://aws.amazon.com/ecs/pricing/) | 직접 운영하는 EC2 사용 | $0 |
| [EC2 t3.small](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonEC2/current/ap-northeast-2/index.csv) | $0.026 × 730시간 | $18.98 |
| [EBS gp3](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonEC2/current/ap-northeast-2/index.csv) | $0.0912 × 30GB | $2.74 |
| [공인 IPv4](https://aws.amazon.com/vpc/pricing/) | $0.005 × 730시간 × 1개 | $3.65 |
| **게임 서버 기본비** | **DB 선택 전 약 3만 5,500원** | **$25.37** |

### DB 선택에 따른 비교

[서울 RDS 가격표](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonRDS/current/ap-northeast-2/index.csv) 기준 PostgreSQL Single-AZ는 gp3 20GB × $0.131, Multi-AZ는 20GB × $0.262다. 백업 초과분, CPU 크레딧과 네트워크는 제외했다. [Supabase 가격표](https://supabase.com/pricing)는 유료 조직 하나와 Micro 프로젝트 하나에 컴퓨팅 크레딧을 적용했다.

| DB 구성 | DB 월 기본비 | 게임 서버 포함 |
|---|---|---:|
| 개발 PC의 PostgreSQL | $0 | 로컬 실행 시 $0 |
| EC2에 DB 함께 설치 | 추가 인스턴스 $0 | $25.37부터. 2GiB 메모리 경합, 별도 백업·패치·복구 부담 |
| Supabase Free | $0 | $25.37. DB 500MB, 비활성 1주 뒤 일시 중지 가능 |
| RDS db.t4g.micro Single-AZ | $0.025 × 730 + $2.62 = $20.87 | $46.24, 약 6만 4,700원 |
| Supabase Pro Micro | $25.00 | $50.37, 약 7만 500원. 디스크 8GB와 일일 백업 7일 포함 |
| RDS db.t4g.small Single-AZ | $0.051 × 730 + $2.62 = $39.85 | $65.22, 약 9만 1,300원 |
| RDS db.t4g.micro Multi-AZ | $0.051 × 730 + $5.24 = $42.47 | $67.84, 약 9만 5,000원 |

이미 인증과 API를 게임 서버가 담당하므로 관리형 DB는 같은 VPC의 RDS를 우선 비교한다. [자동 백업과 시점 복원](https://docs.aws.amazon.com/AmazonRDS/latest/UserGuide/USER_WorkingWithAutomatedBackups.html)의 보존 기간을 설정하고 실제 복원 시간을 측정한다. Supabase는 관리 화면과 기본 백업으로 운영 준비를 줄이고 싶을 때 검토한다. 가격만으로 수용 인원을 판단하지 않는다. 테스트와 운영 환경을 함께 유지하면 비용도 각각 계산한다.

### 사용량에 따라 달라지는 비용

- [서울 S3 Standard 단가](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AmazonS3/current/ap-northeast-2/index.csv)로 월평균 10GB 보관, PUT 10만 건, GET 10만 건이면 저장 $0.25, 쓰기 $0.45, 읽기 $0.035다. 합계는 약 1,030원이다. 예시 사용량이며 실제 보관 기간은 미정이다.
- [T3 CPU 크레딧](https://aws.amazon.com/ec2/instance-types/t3/)은 장시간 리플레이 검증에 영향을 준다. 기본 성능은 vCPU당 20%다. Unlimited에서 지속적으로 초과하면 추가 비용이 생길 수 있다. Standard에서는 크레딧 소진 시 처리량이 제한된다.
- 국가별 인터넷 전송과 CDN 요청·전송, 로그, 컨테이너 이미지 보관, 도메인·DNS, 스냅샷, DB 초과 사용량, 세금과 환율 변동은 기본비에서 제외했다.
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

## 로드 밸런서 도입 기준

초기 알파는 `API 도메인 → EC2 한 대의 Caddy → 127.0.0.1:7777`로 시작하기로 했다. [로드맵 6단계](ROADMAP.md#6-운영-서버-배포와-외부-테스트)에서 배포와 부하 시험을 진행한다. 점검 중단을 허용하고 한 대로 부하 기준을 통과하면 ALB를 생략한다. EC2 한 대 앞에 ALB만 추가해도 호스트 장애 때 요청을 넘길 다른 서버가 없다.

글로벌 출시에서 한 호스트의 장애나 교체 중에도 서비스를 유지하려면 [Application Load Balancer](https://docs.aws.amazon.com/elasticloadbalancing/latest/application/application-load-balancers.html)를 두 가용 영역에 걸쳐 구성하고 각 영역에 게임 서버를 둔다. 해외 지연은 [별도로 측정한다](#글로벌-출시-검토).

1. [세션과 동시 로그인 차단](GameSessions.cs), [브라우저 인증 대기](SocialLogin.cs), [매칭 제안](AccountStore.cs)을 서버끼리 공유한다. 요청이 다른 서버에 도착해도 같은 UID, 승인 이력, 대전 상대가 유지되는지 검사한다.
2. 현재 서버는 루프백에서만 듣는다. ALB가 접근할 대상 포트를 호스트의 프록시에 마련하고 대상 보안 그룹에서 ALB 보안 그룹만 허용한다. 7777을 인터넷에 열지 않는다.
3. [기존 상태 확인](Program.cs)은 프로세스 응답을 확인한다. 실제 트래픽을 받을 준비가 됐는지 확인하는 경로를 추가하고, 한 대를 제외한 상태에서도 목표 부하를 처리하는지 시험한다. DB 장애 대비는 별도다.

서울 월 730시간 기준 [ALB 단가](https://pricing.us-east-1.amazonaws.com/offers/v1.0/aws/AWSELB/current/ap-northeast-2/index.csv)는 시간당 $0.0225와 [사용량 요금](https://aws.amazon.com/elasticloadbalancing/pricing/) LCU 시간당 $0.008이다. 인터넷용 ALB에 [공인 IPv4](https://aws.amazon.com/vpc/pricing/) 두 개를 가정하면 ALB 자체 월 기본비는 약 $23.73(3만 3,200원)이다. 기존 공인 IP를 유지하는 같은 사양의 EC2 두 대와 RDS Micro Single-AZ를 합치면 약 $95.33(13만 3,500원)이다. LCU·트래픽·세금 등은 별도이며 사설 서브넷을 선택하면 외부 통신 비용을 다시 계산한다.

## 배포와 확장

- **배포** — 같은 호스트의 7777 포트를 동시에 두 태스크가 쓸 수 없다. [ECS 배포 설정](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/deployment-type-ecs.html)은 초기안으로 `minimumHealthyPercent=0`, `maximumPercent=100`을 사용한다. 점검 시간에 기존 태스크를 종료한 뒤 새 버전을 실행한다. 이때 일시 중단이 발생한다.
- **복구** — [GET /health](Program.cs)의 상태와 버전을 확인하고 테스트 계정의 조회 및 저장을 점검한다. 실패하면 이전 호환 버전으로 복귀한다. 호스트 장애 시에는 대체 EC2에 ECS와 Caddy를 복원하고 고정 주소를 다시 연결한다.
- **확장** — 응답 시간과 오류 기준을 반복해서 넘기면 게임 판정 CPU와 DB 대기를 분리해 측정한다. 인스턴스 사양 조정이나 저장 처리 개선 후 재검증한다. 배포 중단을 감당할 수 없으면 여러 가용 영역의 EC2와 ALB 구성을 별도 견적한다.
- **자동 확장** — 여러 서버에서 재시도와 정산이 일치하는지 검증한 뒤 [ECS 서비스 자동 확장](https://docs.aws.amazon.com/AmazonECS/latest/developerguide/service-auto-scaling.html)과 EC2 용량 확장을 함께 검토한다. 초기에는 Fargate 전환과 자동 증설을 보류한다.
