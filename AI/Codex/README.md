# Codex 탐색 도구

[프로젝트 작업 지도](../../Client/docs/MAP.md) · [공통 규칙](../AGENTS.md) · [개발 규칙](../../Client/docs/DEVELOPMENT.md)

Python 3.9 이상 표준 라이브러리로 실행한다. 예시는 저장소 루트에서 실행한다. 도구는 파일, Git 상태, Unity 설정을 변경하지 않으며 네트워크를 사용하지 않는다. Windows에서 Git이 링크를 일반 파일로 체크아웃하면 회귀 검사는 링크 대상의 존재와 Git 인덱스의 링크 형식·경로, 파일 내용을 함께 대조한다. 실제 링크가 필요한 도구의 자동 탐색은 별도로 확인한다.

## 1. 기능에서 원문 위치 찾기

```sh
python3 AI/Codex/context.py inventory loading "정기 접속 확인" --direct
python3 AI/Codex/context.py "GET /user/identity" --direct
python3 AI/Codex/context.py 스왑
python3 AI/Codex/context.py ExecuteBatchMovement --related --limit 8
```

- [최상위 사양서](../../Client/docs/SPEC.md)가 연결한 영역 문서에서 일치하는 절을 찾는다. 제목 일치를 우선하며 범위는 다음 제목 직전까지다. 하위 절과 공통 규칙·미정 항목도 확인한다.
- [구현 현황](../../Client/docs/IMPLEMENTATION.md), 작업 지도의 빠른 경로, UI·INGAME·DATA·SCENE·SERVER 문서의 매핑 표를 읽는다. 여러 검색어를 함께 주면 한 실행 안에서 문서와 매핑을 재사용한다. 일부 검색어가 실패해도 다른 결과를 출력하고 종료 코드 2를 반환한다. 서버 경로는 저장소 루트, 클라이언트 문서는 `Client/docs/`, C#은 `Client/Assets/02_Scripts/` 기준이다.
- 대소문자 구분 없이 문자열을 찾는다. 영문 별칭은 inventory, lobby, replay, puzzle, loading, swap, server, identity다. 결과는 분류별 기본 5건이며 생략 수가 표시된다. 기본 매핑은 검색어와 일치하는 파일과 심볼을 우선해 파일 3개, 심볼 4개까지 표시한다. 생략한 항목은 …로 표시하며 `--budget 0`으로 표의 모든 항목을 볼 수 있다. 같은 파일과 연결된 행은 후보 3개까지 요약한다. `--related`로 상세를, `--direct`로 직접 결과만 본다.
- [API 표](../../Client/docs/SERVER.md#api-엔드포인트-목록)와 [서버 동작 표](../../Server/README.md#서버-동작)의 메서드·경로·쿼리 문자열을 대조한다. 서버 표에는 경로별로 한 행씩 둔다. 호출 타입명과 파일명이 다르면 클라이언트 표의 호출부에 실제 C# 파일을 링크한다. `identity`는 계정 확인, `정기 접속 확인`은 `GET /user/session`을 찾는다.
- 검색어별 기본 출력 목표는 4,096바이트다. 초과 시 연관 요약과 분류별 건수를 줄이고 축소 사실을 표시한다. 각 분류의 첫 결과는 목표를 초과해도 유지한다. `--budget 0 --limit 20`으로 확대한다.
- 작업 지도와 Unity 지도가 연결한 기술 문서에서도 절 위치를 찾는다. 문서 일치가 없는 영문 메서드명은 프로젝트 C# 선언에서 다시 찾는다.
- 검색 결과는 후보 목록이다. 예를 들어 태그 오류라면 인벤토리 절과 공통 규칙, 관련 매핑을 읽고 `FilterOwnedCards`에서 `LobbyNavigation.FillTags`까지 따라간다. 사양에 심볼이 없으면 기능명으로 재검색한다.

## 2. 메서드 위치와 본문 확인

```sh
python3 AI/Codex/methods.py LobbyNavigation.Inventory.cs --filter tag
python3 AI/Codex/methods.py Lobby/LobbyNavigation.Inventory.cs SelectTag FilterOwnedCards
python3 AI/Codex/methods.py PuzzleBoardView.cs ExecuteBatchMovement
python3 AI/Codex/methods.py IdentityLayer.cs SessionCheck.Request
rg -n 'SelectTag\(|FillTags\(' Client/Assets/02_Scripts
```

파일명만 주면 선언 위치를, 메서드명도 주면 모든 오버로드와 XML 주석을 출력한다. 한 파일에 동명 메서드가 있으면 `타입.메서드`로 좁힌다. 파일명이 중복되면 스크립트 상대 경로를 쓴다.

접근 제한자가 있는 선언과 XML 설명 바로 아래의 지역 함수 등을 정규식으로 찾고 Allman 들여쓰기와 식 본문을 따른다. 복잡한 선언·전처리기·문자열·주석에서 누락 또는 오탐이 가능하다. 호출부와 참조 데이터를 확인하고 결과가 불명확하면 `rg`와 원문으로 확장한다.

## 3. Unity 로그 진단

```sh
python3 AI/Codex/unity_log.py Client/Logs/verification.log
python3 AI/Codex/unity_log.py Client/Logs/verification.log --limit 3 --context 4
```

민감 정보를 제거한 UTF-8 실행 로그만 입력한다. 경로는 예시다. 배치 중단, 테스트 실패, 한국어 실패 문구와 Unity 디버그 스택을 감지한다. Unity 스택의 명시적 오류·경고 수준을 우선하고 앞선 메시지와 한 번만 센다. 오류·경고 패턴별 첫 행, 중복 횟수, 최근 결과 문구를 출력한다. `--context`는 표시된 진단의 첫 발생 전후 0~50행을 보여 준다. 한 행은 최대 300자로 줄인다. 민감해 보이는 행을 일부 숨기지만 자동 마스킹에 의존하지 않는다.

진단 행 수는 실제 실패 건수와 다를 수 있다. 요약 도구의 종료 코드는 도구 실행 결과만 나타낸다. Unity 종료 코드와 테스트 보고서로 성공 여부를 판정하고 실패 시 필요한 원본 구간과 스택을 확인한다.

## 4. 터미널에서 문제 진단과 개선 확인

```sh
python3 -B AI/Codex/doctor.py
python3 -B AI/Codex/test_tools.py
python3 -B AI/Codex/verify_docs.py --limit 10
python3 -B AI/Codex/measure.py --check
python3 -B AI/Codex/measure.py inventory --json
python3 -B AI/Codex/measure.py identity --check
```

첫 명령은 회귀 테스트·문서 검사·조회량 비교를 차례로 실행한다. 한 검사가 실패해도 다음 검사를 수행하며 하나라도 실패하면 종료 코드 1을 반환한다. 평상시에는 필요한 개별 도구만 실행한다.

| 신호 | 확인 및 재시도 |
|---|---|
| 검색 결과가 없거나 본문이 어긋남 | 기능명과 심볼로 각각 검색하고 `rg`로 호출부와 선언을 확인한다. 누락된 매핑 또는 선언 패턴을 검토한다. |
| 출력 축소가 반복됨 | `--direct`와 구체적인 검색어를 사용한다. 생략된 관련 규칙은 원문으로 확인한다. |
| 로그 요약과 종료 결과 불일치 | 테스트 결과와 민감 정보를 제거한 로그를 대조한다. 재현용 합성 로그로 감지 패턴을 검증한다. |
| 조회량 기준 초과 | 문서·경로 검색·메서드 본문 중 어느 항목이 늘었는지 확인한다. 필요한 규칙과 검증은 유지한다. |

Codex가 도구 개선을 맡은 경우 실패 사례를 최소화해 [회귀 테스트](test_tools.py)에 추가하고 수정 전후를 같은 명령으로 비교한다. 터미널에 상주하거나 프로젝트 파일을 자동 수정하지 않는다.

### 문서 검사 범위

[검사기](verify_docs.py)는 루트와 Client 바로 아래, Client/docs·Client/Assets/06_Markdown·AI·Server·AdminTool·Design 하위의 Markdown을 읽는다. 사양서 199행, 그 외 200행을 상한으로 로컬 인라인 링크와 제목 앵커를 확인한다. [클라이언트 매핑](../../Client/docs/MAP.md#작업별-빠른-경로)과 [서버 코드 지도](../../Server/README.md#서버-코드-지도)의 C# 경로와 마지막 열 심볼을 실제 선언과 비교한다. 외부 사이트·참조형 링크·오버로드는 별도로 확인한다.

### 측정 기준

[측정기](measure.py)는 인벤토리·스왑·로딩·서버 계정 확인 각각에서 같은 파일을 전부 조회한 크기와 필요한 문서 절 및 실제 탐색 명령의 표준 출력 크기를 UTF-8 바이트로 비교한다. 도구의 출력은 터미널 기본 인코딩과 관계없이 UTF-8과 LF 개행을 사용한다. 측정 대상은 코드의 `CASES`에 있다. 루트의 `AGENTS.md` 링크와 원본은 한 번만 센다. 계정 확인에는 `Server/README.md`도 포함한다. 전체 실행 세션, 캐시, 추가 탐색, 추론 및 청구 토큰은 포함하지 않는다.

`--check`는 [기준값](baseline.json) 대비 선택 조회 합계 또는 개별 항목이 10%를 초과해 증가하거나 절감이 사라지면 원인을 표시하고 실패한다. 10%는 이 프로젝트의 초기 진단값이며 `--tolerance`로 일시 비교할 수 있다. 측정 대상이 의도적으로 바뀌면 `--json`과 기존 값을 검토한 뒤 합의한 경우에만 기준을 갱신한다.
