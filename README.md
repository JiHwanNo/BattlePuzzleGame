# PuzzleGame

| 폴더 | 내용 |
| --- | --- |
| [Client](Client/README.md) | Unity 게임, [사양서](Client/docs/SPEC.md), [구현 현황](Client/docs/IMPLEMENTATION.md), 테스트와 모바일 빌드 도구 |
| [Server](Server/README.md) | ASP.NET Core 로컬 계정 서버와 HTTP 테스트 |
| [AdminTool](AdminTool/README.md) | 로컬 PostgreSQL과 게임 서버 실행, 계정 조회·삭제와 감사 이력 |
| 디자인 | [배틀 리그 기획과 점수 계산](Design/BattleLeague/README.md) · [게임 원화](Client/docs/ART-STYLE.md) |
| [AI](AI/README.md) | AI 작업 규칙, 역할별 문서, 프로젝트 스킬과 문서 검사 도구 |

Unity 플레이 전에 [서버 상태를 확인](Server/README.md#플레이-테스트)한다. 개발 DB와 관리자 도구는 저장소 루트에서 `.\AdminTool\Start.ps1`로 실행한다. 기본 파일 저장은 별도 창에서 DB 설정 없이 `dotnet run --project Server`를 실행한다. Unity Hub에서 `Client` 폴더를 연다. 기본 실행 프로필은 시작할 때 [키 USB가 있으면 S3, 없으면 로컬](Server/README.md#s3-리플레이)로 리플레이 모드를 정한다.

## 문서 읽는 순서

[전체 사양](Client/docs/SPEC.md)에서 플레이 흐름을 보고 [구현 현황](Client/docs/IMPLEMENTATION.md)과 [검토할 기획](Client/docs/TODO.md)을 대조한다. 코드 위치는 [작업 지도](Client/docs/MAP.md), Unity에서 확인할 배선과 편집기 절차는 [기술 자료](Client/Assets/06_Markdown/README.md), 서버 요청과 저장은 [서버 문서](Server/README.md)에서 찾는다.

## 로컬 검사

저장소 최상위 폴더에서 실행한다.

```sh
python3 -B AI/Codex/doctor.py
python3 -B -m unittest discover -s Client/Tools/Build
dotnet run --project Client/Tests/PuzzleCore
dotnet run --project Client/Tests/UserData
python3 -B Server/Tests/test_local.py
```

[모바일 빌드](Client/docs/MOBILE-BUILD.md)는 `Client` 폴더에서 실행한다.
