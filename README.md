# PuzzleGame

| 폴더 | 내용 |
| --- | --- |
| [Client](Client/README.md) | Unity 게임, [사양서](Client/docs/SPEC.md), [구현 현황](Client/docs/IMPLEMENTATION.md), 테스트와 모바일 빌드 도구 |
| [Server](Server/README.md) | 서버 개발 공간과 클라이언트 연동 규격 안내 |
| [AI](AI/README.md) | AI 작업 규칙, 역할별 문서, 프로젝트 스킬과 문서 검사 도구 |

Unity Hub에서 `Client` 폴더를 연다. Git 작업은 이 저장소 전체에 적용된다.

## 로컬 검사

저장소 최상위 폴더에서 실행한다.

```sh
python3 -B AI/Codex/doctor.py
python3 -B -m unittest discover -s Client/Tools/Build
dotnet run --project Client/Tests/PuzzleCore
dotnet run --project Client/Tests/UserData
```

[모바일 빌드](Client/docs/MOBILE-BUILD.md)는 `Client` 폴더에서 실행한다.
