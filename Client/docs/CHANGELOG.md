# PuzleBattleGame 변경 이력 (Changelog)

[현재 구현 현황](IMPLEMENTATION.md) · [코드 지도](MAP.md) · [Unity 과거 변경 기록](../Assets/06_Markdown/CHANGELOG.md)

## 2026-12-22 — 작업본과 문서 정리

- [완주 골드](LOBBY-DEFENSE.md#5-자리-비움과-복귀)를 첫 판과 무료 재도전으로 나눠 설정한다. 무입력 완주도 기존 지급액을 유지한다. 시즌 정산은 계정에 저장한 해당 시즌의 규칙을 사용한다.

- [배틀 방어선](INGAME-BATTLE.md#방어선-연동안)의 봉쇄 공격, 등불유령과 파괴 후 경로 갱신을 [리플레이 데이터](DATA.md#replaydata-json-구조)에 연결했다.
- [로컬 리그 규칙](LEAGUE.md#로컬-테스트-규칙), 시즌별 정산과 [경기별 다시 보기 기획](LOBBY-TABS.md#시즌-대전-이력)을 구분했다.
- [기획 검토 목록](TODO.md)과 [초기 카드 후보](LOBBY-CARD-CANDIDATES.md)를 분리했다. Unity 내부 안내는 [공통 문서](README.md)와 연결하고 맵 편집기의 저장·불러오기·테스트 배선을 대조했다.

## 2026-12-17 ~ 12-21 — 플레이 피드백과 제작 도구

- [플레이 테스트](PLAYTEST.md) 이후 카드 상세의 체력과 회복약 선택, 성장·합성 확인, 팩 개봉과 자동 방어를 보완했다. [라이프](ITEMS-AND-CURRENCIES.md#무엇을-얻고-어디에-쓰는가)는 초과 보상량을 보존한다.
- [로컬 매칭](INGAME-BATTLE.md#현재-승패와-기록)에 세 모드 순환과 연습 상대를 적용했다. 퍼즐의 연쇄 연출과 블록·보드 스킨 선택을 갱신했다.
- [리그 화면 시안](../../Design/BattleLeague/README.md)과 [퍼즐 연출 시안](../../Design/BattleEffects/README.md)을 보관하고 [Blender 검사와 프레임 미리보기](BLENDER-CHARACTERS.md)를 추가했다.

---

## 2026-12-16 — 문구를 로컬 키로 분리하고 한국어 폰트를 콘텐츠 팩으로 이동

- **문구 표.** [문구 표](../Assets/04_Resources/Localization.xml)에 로컬 키별 영어·한국어 문구를 등록하고 `LocalizationManager.Text`로 읽는다. 로딩, 로비, 인벤토리·강화·합성, 준비 팝업, 인게임 결과와 상대 리플레이 문구를 모두 옮겼고 카드 XML의 카드·등급 이름과 거리 분류도 로컬 키로 바꿨다. 로그와 맵 에디터 문구는 한글로 둔다.
- **폰트.** 앱에는 영문 `font_En`만 남기고 한·중·일 폰트와 원본 폰트를 `Resources` 밖으로 옮겼다. 씬·프리팹·TMP 설정의 한글 폰트 직접 참조도 `font_En`으로 바꿨다. 한글 문장 안의 영문과 숫자는 이제 모든 화면에서 Fredoka로 표시된다.
- **플레이 변화.** 한국어 폰트는 어드레서블 그룹 `Font_Ko`의 콘텐츠 팩으로만 배포하고, 로딩에서 CDN의 팩을 받아 설치한다. 로딩 화면 문구는 언어 설정과 관계없이 영어로 나온다. 팩이 없으면 받을 때까지 로딩에서 기다리고 실패하면 다시 시도를 안내한다. 폰트 팩은 서비스 설정의 환경별 CDN 폴더에서 받는다. 빌드 환경은 `dev`(CDN 없이 팩을 앱에 포함, 기기에 설치된 팩은 읽지 않음)와 `dev_cdn`·`alpha`·`live`(CDN에서 수신)로 나눈다.
- **상세.** [언어와 폰트](LOCALIZATION.md)

## 2026-12-16 — 유닛·스테이지·대전 밸런스 재설계

유닛 19종이 모두 공격하게 된 뒤 적 체력이 그대로여서 로비와 대전의 방어가 지나치게 쉬웠다. 기준과 검증 결과는 [밸런스 기준서](BALANCE.md)에 있다.

- **스테이지 데이터.** 코드와 `LobbyMain` 인스펙터에 있던 적 체력·봉쇄 피해·유령 간격·처치 골드·단계 편성을 [로비 스테이지 규칙 XML](../Assets/04_Resources/GameData/LobbyStageRules.xml)로 옮기고 [LobbyStageRules](../Assets/02_Scripts/Manager/LobbyStageRules.cs)가 검증해 `GameDataManager`에서 읽는다.
- **플레이 변화.** 편성표가 3단계에서 10단계로 늘고 적 체력이 단계에 비례해 오른다. 10단계 뒤에는 6~10단계 편성을 되풀이한다. 제한 시간은 웨이브당 60초 여유로 늘렸고 처치 골드는 5에서 3으로 줄였다. 근접 유닛이 맞을 때의 반사 피해는 껐다.
- **유닛.** 한 장의 값어치가 비슷하도록 공격력을 다시 잡았다. 십자는 5×5로 넓히고 가장 짧은 공격 간격은 0.8초로 올렸다. 토끼 사수는 공격 6 · 방어 1 · 체력 12가 됐다.
- **대전.** 정찰병 체력을 12에서 40으로, 생존 한 마리당 감점을 300점에서 30점으로 바꿨다. 이전 정찰병 수치로 남긴 완주 기록은 현재 규칙과 맞지 않는 기록으로 처리된다.
- **방치형 보상 수령.** 보상 단위를 시간에서 처치한 웨이브 수로 바꿨다. 접속 중 처치와 자리를 비운 시간(배치의 웨이브당 처치 시간 기준)이 웨이브로 쌓이고, 메인 화면 왼쪽 아이콘의 팝업에서 `수령`을 눌러야 재화를 받는다. 서버에 `claim` 행동을 추가했다.
- **방치형 보상.** 서버의 별도 보상표를 없애고 [로비 스테이지 규칙 XML](../Assets/04_Resources/GameData/LobbyStageRules.xml)의 단계별 `idlePerHour`로 옮겼다. 서버가 같은 XML로 정산하며, 정산 단위는 `최고 단계 × 분`에서 비운 한 시간으로 바뀌었다. 초깃값은 골드 대신 황금 별의 모래다.
- **게임 데이터 동기화와 이중 확인.** 게임 데이터 XML 4종을 [GameData 폴더](../Assets/04_Resources/GameData)와 같은 이름의 Addressables 그룹으로 분리했다. CDN 폴더와 서버 주소는 타이틀 씬이 참조하는 [서비스 설정 에셋](../Assets/04_Resources/ServiceSettings.asset)에 Dev·Alpha·Live 환경별로 두며, 클라이언트는 타이틀에서 CDN의 `GameData` 팩을 받아 동기화하고, 서버는 같은 XML로 판정하면서 요청마다 데이터 버전을 대조해 다르면 HTTP 412로 거절한다. 클라이언트는 서버가 알린 방치형 보상을 자기 데이터로 다시 확인한다. 빌드 도구와 CD는 `--env`와 `environment` 입력으로 환경을 골라 빌드한다.
- **검증.** 실제 보드 코드를 Unity 없이 돌린 자동 배치로 20단계까지 확인했다. 에디터에서는 시작 카드 세 장으로 1단계를 클리어하는 것만 확인했다. 봉쇄 전략은 확인하지 않았고, 방치형 보상은 골드 수입에 넣지 않았다.

## 2026-12-16 — 유닛 19종의 기본 공격을 카드 데이터로 연결

- **공격 셀과 간격.** [카드 XML](../Assets/04_Resources/GameData/LobbyUnitCatalog.xml)에 종류별 공격 셀 모양과 네 방향 도달 칸 수, 틱 단위 공격 간격, [사양 초깃값](LOBBY-CARD-CANDIDATES.md#초기-능력치와-특성)의 능력치를 넣었다. 길만 막던 14종 중 13종도 열린 길의 적을 공격하고, 호박아르마딜로는 공격 없이 남는다.
- **같은 판정.** 로비와 배틀이 [AttackArea](../Assets/02_Scripts/PuzzleCore/Module/AttackArea.cs)로 표적 칸을 판정한다. 방어선 스냅샷은 버전 3에서 셀 모양을 기록하며, 버전 2 이하 기록은 사거리 마름모로 읽어 결과가 달라지지 않으므로 방어 규칙 버전은 1을 유지한다. 서버는 스냅샷 버전 3을 읽는 같은 엔진으로 올려야 한다.
- **남은 작업.** 카드별 고유 특성, 근접 전용 타격 연출, 출시 명단 19종 확정.

## 2026-12-16 — 방어 판정을 서버가 재계산할 수 있는 공용 엔진으로 분리

두 보드, 피벗과 양쪽 전장의 틱 진행을 Unity 없이 도는 [BattleSimulation](../Assets/02_Scripts/Battle/BattleSimulation.cs)과 [ReplayRunner](../Assets/02_Scripts/PuzzleCore/Module/ReplayRunner.cs)로 옮겼다. 게임 화면과 상대 미리보기는 이 엔진의 결과를 읽어 그리기만 한다. 완주 기록에는 방어 규칙 버전, 상대 기록의 내용 해시와 전장별 소환·처치·생존 수, 진행 검증값을 남기며 `BattleSimulation.Verify`가 조작된 기록을 사유별로 거부한다. [검증 절차](SERVER.md#대전-기록-검증) · [기록 필드](DATA.md#replaydata-json-구조)

- **플레이 변화.** 정찰병의 체력 12와 이동 간격 50틱은 인스펙터와 상대 기록 대신 [대전 점수 규칙 XML](../Assets/04_Resources/GameData/BattleScoreRules.xml)의 `Scout` 값을 `GameDataManager`에서 읽는다. 대전의 트랩은 로비의 재충전 진행과 관계없이 충전된 상태로 시작한다.
- **난수와 복귀 보상.** 새 경기의 `PuzzleRandom`은 `System.Random` 대신 정수 연산만 쓰는 난수열(버전 1)을 사용하고 기록에 `randomVersion`을 남긴다. 버전이 없는 기록은 당시 난수열로 재생한다. 복귀 골드 계산식은 [ReturnReward](../Assets/02_Scripts/PuzzleCore/Module/ReturnReward.cs)로 옮겨 서버가 같은 식을 쓴다.
- **퍼즐과 방어 재생 분리.** 전장은 보드 대신 틱별 소환 수만 받는다. 기록에 전장별 소환 기록(`playerFieldSummons`, `opponentFieldSummons`)을 남기고, [BattleDefenseReplay.cs](../Assets/02_Scripts/Battle/BattleDefenseReplay.cs)가 방어선과 이 기록만으로 전장을 재생한다. `Verify`도 퍼즐 재생 뒤 방어 재생을 따로 돌린다.
- **서버 대조 강화.** `Verify`는 새 제출의 득점·콤보·난수열 버전이 최신인지, 피벗 설정과 퍼즐 종류가 서버 Rule과 같은지, 방어선이 있어야 하는 계정의 기록에 방어선이 있는지 확인한다. 상대 기록만 재현되지 않으면 `OpponentReplayFailed`로 구분하고, 화면 없는 재계산은 연출 목록을 틱마다 비운다.
- **검증.** [회귀 테스트](../Tests/PuzzleCore/DefenseRegression.cs)에서 실시간 방식 진행과 기록 재계산의 결과 일치, 생존 수·검증값·카드 능력치·상대 기록·입력 조작의 검출, 카드 나열 순서 무관, 다른 언어로 계산한 난수열 기준값과 복귀 정산의 분할 합계를 확인했다. Unity 에디터 플레이와 구형 기록과의 대전은 확인하지 않았다.

## 2026-12-16 — 배틀 최종 점수에 생존 정찰병 감점 반영

양쪽 방어선이 있는 90초 대전은 `퍼즐 점수 − 생존 정찰병 수 × 300`(하한 0점)으로 승패를 정한다. 최종 점수가 같으면 적게 남긴 쪽, 다음으로 퍼즐 점수가 높은 쪽이 이긴다. 결과 화면은 양쪽의 최종 점수와 퍼즐 점수·남은 정찰병 수·감점을 표시한다. 감점 수치는 [대전 점수 규칙 XML](../Assets/04_Resources/GameData/BattleScoreRules.xml)에 두고 첫 로비 로딩에서 `GameDataManager`에 적용한다. 감점은 종료 판정에만 쓰여 기존 완주 기록을 그대로 상대로 쓸 수 있다. [점수 규칙](INGAME-BATTLE.md#피벗과-점수) · [BattleScore](../Assets/02_Scripts/PuzzleCore/Module/BattleScore.cs)

## 2026-12-05 — 타이틀에서 첫 로비까지

| 화면 | 이번 작업으로 적용한 동작 |
|---|---|
| 타이틀 | 기존 배경과 중앙의 `NEVER LAND` 텍스트만 사용한다. 검정 배경이 1초 동안 짙은 초록색(`#1A5C2D`)으로 밝아지면서 로고가 나타나고, 완성된 화면을 1초 유지한다. 이때 공용 씬은 실행 플랫폼·앱 버전·빌드 종류를 확인한다. [타이틀 커밋](https://github.com/JiHwanNo/PuzzleGame_Client/commit/07e0b712acf388fd7bda7674df5cb0c9e652c8b1) |
| 로딩 일러스트 | 빌드에 포함한 캐릭터 원화 5종에서 로딩마다 한 장을 고른다. 같은 세션에서는 직전 원화를 제외한다. 장면당 3072×3072 원본 한 장을 사용하며, 접거나 회전해도 그림은 유지된다. 세로에서는 좌우를 같은 폭으로 자르고, 가로에서는 캐릭터 머리 위 여백을 살려 위아래를 자른다. [원화 폴더](../Assets/Resources/Texture/Loading) · [로딩 커밋](https://github.com/JiHwanNo/PuzzleGame_Client/commit/8d8ff0c2ebaeca5063508d835a184a04b379e142) |
| 첫 로비 진입 | 하단 안전 영역에 게이지를 두고 바로 아래에 현재 작업을 표시한다. 이전 화면 정리 → Addressables 카탈로그 확인 → 소비 비용표 → 카드 정보 → 로비 씬 로드·활성화 순서로 진행한다. 데이터 준비에 실패하면 같은 그림과 진행 위치에서 재시도할 수 있다. 같은 세션에서 로비로 돌아올 때는 준비한 데이터 표를 재사용한다. [씬 전환 구현](SCENE.md#씬-전환-mainmovescene) |

**검증 결과.** Windows의 Unity 6000.3.28f1에서 게임 시간 배율이 1일 때와 0일 때 모두 타이틀 첫 프레임이 검정이었고, 초록 로고 화면으로 넘어갈 때 밝은 청록색 점멸이 관찰되지 않았다. 로딩은 2448×1848의 펼친 화면과 1080×2640의 긴 세로 화면을 포함한 해상도 8개에서 같은 텍스처를 유지했다. 무작위 선택 12회에서 연속 중복이 없었다. 로비·퍼즐 진입 모두 게이지 100%와 완료 문구를 확인했고, 카드 데이터 오류를 주입해 재시도 버튼 입력을 확인했다. 모바일 빌드의 첫 프레임과 실기기의 접힘·노치 대응은 후속 검증 대상이다.

**후속 연동.** 현재 타이틀은 로컬 빌드 정보를 확인하고, 로딩은 빌드에 포함된 데이터로 첫 로비를 준비한다. 기존 계정 조회는 로비 상단 바에서 시작한다. 서버·CDN 도입 시 타이틀에서 접속 주소·점검·최소 지원 버전을 확인하고, 로딩에서 계정 정보·유저 설정을 적용하고 로비 필수 이미지를 받도록 사양에 남겼다. [타이틀 환경 설정 사양](GAME-FLOW.md#스플래시) · [계정·콘텐츠 로딩 사양](GAME-FLOW.md#로딩)

## 2026-11-27 — UI 파티클 기본 설정 공유

설치된 ParticleEffectForUGUI 4.14.2의 [기본 설정 에셋](../Assets/ProjectSettings/UIParticleProjectSettings.asset)과 사전 로드 참조를 함께 저장했다. 새 체크아웃에서도 Unity가 같은 GUID로 설정을 찾아 사용한다. 격리된 Unity 6000.3.20f1 프로젝트에서 재임포트해 설정 에셋과 사전 로드 항목이 각각 하나인지 확인했다.

## 2026-11-27 — 로비 전장에서 캐릭터 자동 전투 표시

배치 확정 뒤에는 격자가 숲 공터로 바뀌고 아군이 배치한 흙 발판에서 대기한다. 정찰·병사·호위는 걸어가는 캐릭터로 표시한다. 지나가는 적을 향한 사수의 공격 자세, 투사체, 착탄, 체력 감소와 처치가 모델의 교전 기록에 맞춰 이어진다. [전장 사양](LOBBY-DEFENSE.md#배치-캐릭터와-등불유령) · [자동 공격 화면](art/lobby-field/2026-11-27-combat.jpg)

Unity 6000.3.20f1에서 배치 확정, 적의 보행, 발사 자세와 방향, 화살·마법탄, 체력 감소, 처치·골드 지급, 저장본 복귀를 확인했다. 실제 로비 씬을 1배속으로 녹화하고 720×1280, 24fps의 441프레임을 디코딩했다.

## 2026-11-27 — 로비 전장 축소와 방어 카드 배치 모드

- 전장을 100열에서 20열로 줄였다. 10행 200칸과 입·출구를 한눈에 볼 수 있다. 빈 전장의 최단 경로는 19걸음이다.
- 플레이 오른쪽 카드 아이콘이 배치 모드를 연다. 카드와 셀을 고른 뒤 확정하거나 취소하면 기본 화면으로 돌아간다. 인벤토리에서 고른 카드로 바로 배치할 수도 있다.
- 푸른 숲 배경에 잔디 셀과 흙 셀을 구분했다. 전장 아래 공터에 캐릭터를 크게 표시하고, 배치된 셀을 누르면 해당 캐릭터를 볼 수 있다.
- 기존 저장본에서 새 전장 밖과 출구에 놓인 카드는 인벤토리로 돌리고, 나머지 배치와 스테이지·골드·진행 중인 적을 이어받는다. [세부 사양](LOBBY-DEFENSE.md#3-보드와-배치-규칙)

Unity 6000.3.20f1 플레이 모드에서 마지막 셀 선택, 취소와 확정, 인벤토리 진입, 일반 화면의 캐릭터 선택, 전투 후 무료 이동, 흙·잔디 전환과 스테이지 결과 버튼을 검증했다. 100열 저장본의 카드·적 좌표 변환과 재로딩 시 중복 변환 방지도 확인했다. [기본 로비 화면](art/lobby-field/2026-11-27-field.jpg) · [배치 미리보기 화면](art/lobby-field/2026-11-27-placement.jpg)

검증 로그에는 이전 실행과 같은 공용 씬의 누락 스크립트 경고와 Unity Editor 검색 인덱스 예외가 기록됐다. 로비 조작 검증은 끝까지 통과했다.

## 2026-04-13 — 버그 수정 및 안전성 강화

### Null 안전성
- **LinkPuzzleBoard.Input()**: 링크 경로 마지막 셀 null 체크 + `Log()` 에러 출력
- **StageInjection.MakeGameSpec()**: JSON 파싱 결과 null 검증 (실패 시 `false` 반환)
- **PuzzleGameController.SaveReplay()**: `GetGameSpec()` null 체크
- **ThreeMatchPuzzleBoard.ProcessSwapInput()**: 스왑 대상 블럭 null 시 `Log()` 출력
- **AssetManager.LoadAsset\<T\>()**: 빈 주소 시 `LogError` 출력
- **ReplayStorage.Load()**: 파싱 결과/입력 기록/주소 누락 검증

### 최적화
- **FetchActions()**: 리스트 복사 → 참조 스왑으로 GC 제거 (3개 보드 전체)
- **AssetManager.ReleaseAll()**: LINQ → `_releaseBuffer` 재사용 루프
- **HasEmptyCell()**: `.Any()` → 수동 foreach
- **LinkPuzzleBoard**: `.Last()` → `[Count - 1]` 인덱스 접근
- **ExecuteBatchMovement**: Dictionary → `_batchActions`/`_batchViews` 병렬 리스트
- `using System.Linq` 제거 (LinkPuzzleBoard, ThreeMatchPuzzleBoard, AssetManager)

### 생명주기
- **PuzzleBoardView.OnDestroy()**: `StopAllCoroutines()` 추가

---

## 이전 이력 (요약)

- **인프라**: SharedScene 영구 상주, 씬 전환 파이프라인, 매니저 싱글톤 시스템
- **에셋**: AssetManager (Addressables 래핑, 캐싱, MarkPersistent/ReleaseAll), PoolManager
- **도메인 UI**: DomainManager 팝업/탭 스택, PopupBase/TabBase 생명주기
- **퍼즐 Model**: IPuzzleBoard 3종 (ThreeMatch/Link/TapMatch), 블럭 팩토리, 콤보/피버, 자동 셔플
- **퍼즐 View**: BatchMovement 처리 순서 보장, 애니메이션 (0.075s), LineRenderer 링크 경로
- **리플레이**: InputRecord/InputEndRecord 프레임 기록, ReplayController 축소 배치 재생
- **최적화**: LINQ 전면 제거, FloodFill/FindMatches 버퍼 재사용, ContactFilter2D 캐싱, LineRenderer 변경 감지
- **버그 수정**: ExecuteBatchMovement 블럭 미씽, GetPointerPosition null 크래시, ReplayStorage 모바일 경로, Main.cs 이벤트 릭, StageInjection 반환값 등
