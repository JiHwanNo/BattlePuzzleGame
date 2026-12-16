"""대표 작업별 초기 조회 바이트와 탐색 도구의 출력량을 비교한다."""
import argparse
import json
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
import context
import methods

HERE = Path(__file__).resolve().parent
ROOT = context.ROOT
ENTRY = ("AI/AGENTS.md", "Client/Assets/06_Markdown/MAP.md", "Client/docs/SPEC.md")
COMMON = ("Client/docs/MAP.md", "Client/docs/IMPLEMENTATION.md", "Client/docs/DEVELOPMENT.md")

# 행 번호가 바뀌어도 같은 절과 메서드를 비교한다.
CASES = {
    "identity": (
        {"GAME-FLOW": ["서버 계정 확인"], "IMPLEMENTATION": ["게임 플로우"],
         "SERVER": ["UserDataManager API", "IdentityLayer", "API 엔드포인트 목록"]},
        {"UserDataManager.cs": "VerifyIdentity LoadIdentity", "IdentityLayer.cs": "Request Fail SetData",
         "Main.cs": "RequireAccount"}),
    "inventory": (
        {"LOBBY-TABS": ["탭 구성", "공통 규칙", "인벤토리", "다음에 정할 것"],
         "UI": [], "IMPLEMENTATION": ["카드"]},
        {"LobbyNavigation.Inventory.cs": "BuildInventoryList FilterOwnedCards SelectTag ApplyInventoryFilter RefreshInventoryList",
         "LobbyUnit.cs": "GetTags"}),
    "swap": (
        {"INGAME-BATTLE": ["한 판의 진행", "퍼즐 조작과 득점", "현재 승패와 기록"],
         "INGAME": ["입력 안전성과 초기화", "3매치 (ThreeMatch)"], "IMPLEMENTATION": ["인게임"],
         "DEVELOPMENT": ["Model 레이어 로깅", "정렬 안정성", "결정론 (Model 레이어)"]},
        {"ThreeMatchPuzzleBoard.cs": "ProcessInput ProcessInputEnd ProcessSwapInput"}),
    "loading": (
        {"GAME-FLOW": ["로딩", "중단과 재접속"], "SCENE": ["씬 전환 (Main.MoveScene)"],
         "IMPLEMENTATION": ["게임 플로우"], "DEVELOPMENT": ["Pool/Addressable 생명주기"]},
        {"LoadingScreen.cs": "SetProgress UpdateLayout LateUpdate"}),
}


def section_size(doc, wanted):
    parts = {title: block for _, title, block in context.sections(doc + ".md")}
    missing = set(wanted) - parts.keys()
    if missing:
        raise ValueError(f"{doc} 절 없음 {sorted(missing)}. 바뀐 제목을 확인하세요.")
    return sum(len((line + "\n").encode()) for title in wanted for line in parts[title])


def output(tool, *args):
    run = subprocess.run([sys.executable, "-B", str(HERE / tool), *args],
                         capture_output=True, cwd=ROOT, timeout=15)
    if run.returncode:
        raise ValueError(f"{tool} 조회 실패. {run.stderr.decode(errors='replace')[-220:]}")
    return run.stdout


def measure(key):
    docs, requests = CASES[key]
    entry = ENTRY + (("Server/README.md",) if key == "identity" else ())
    files = {ROOT / name for name in (*COMMON, *entry)}
    files.update(context.DOCS / (doc + ".md") for doc in docs)
    files.update(methods.source_path(name) for name in requests)
    full = sum(p.stat().st_size for p in files)
    # MAP의 매핑 행은 context 출력에 포함되므로 중복 가산하지 않는다.
    selected = sum((ROOT / name).stat().st_size for name in entry)
    selected += section_size("MAP", ["작업 지도", "디버깅/최적화 시 필독"])
    coding = [title for _, title, _ in context.sections("DEVELOPMENT.md")]
    selected += section_size("DEVELOPMENT", coding[:coding.index("주의사항 (Known Pitfalls)")])
    selected += sum(section_size(doc, titles) for doc, titles in docs.items())
    result = output("context.py", key)
    if not all(name.encode() in result for name in requests):
        raise ValueError("기본 결과에 담당 파일 누락. --related와 원문 매핑을 확인하세요.")
    bodies = sum(len(output("methods.py", name, *names.split())) for name, names in requests.items())
    return {"full": full, "docs": selected, "context": len(result), "methods": bodies,
            "selected": selected + len(result) + bodies}


def diagnose(current, baseline, tolerance):
    if current["selected"] >= current["full"]:
        return "절감 없음. 중복된 문서와 본문 조회를 확인하세요."
    if not baseline:
        return ""
    changes = [key for key in ("selected", "docs", "context", "methods")
               if current[key] > baseline[key] * (1 + tolerance / 100)]
    if not changes:
        return ""
    hints = []
    if "context" in changes:
        hints.append("context.py --direct로 직접 일치 확인 후 연관 후보 점검")
    if "docs" in changes:
        hints.append("사양과 공통 규칙의 중복 확인")
    if "methods" in changes:
        hints.append("메서드 경계와 중복 본문 확인")
    return f"증가 {', '.join(changes)}. " + " / ".join(hints or ["항목별 증가량 확인"])


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("case", choices=["all", *CASES], nargs="?", default="all")
    parser.add_argument("--json", action="store_true")
    parser.add_argument("--check", action="store_true", help="저장된 기준과 비교")
    parser.add_argument("--tolerance", type=int, default=10, help="허용 증가율(%%)")
    args = parser.parse_args()
    if args.tolerance < 0:
        parser.error("허용 증가율은 0 이상이어야 합니다.")
    baseline = {}
    results = {}
    failed = False
    if args.check:
        try:
            baseline = json.loads((HERE / "baseline.json").read_text(encoding="utf-8"))
        except (OSError, ValueError) as exc:
            parser.error(f"기준 파일 확인 필요 {exc}")
    for key in CASES if args.case == "all" else [args.case]:
        try:
            row = measure(key)
            issue = diagnose(row, baseline[key] if args.check else None, args.tolerance)
        except (OSError, ValueError, KeyError, subprocess.TimeoutExpired) as exc:
            print(f"{key} 측정 실패 {exc}", file=sys.stderr)
            failed = True
            continue
        results[key] = row
        if not args.json:
            saving = 100 * (1 - row["selected"] / row["full"])
            print(f'{key} {row["full"]} → {row["selected"]} B ({saving:.1f}% 절감) '
                  f'문서 {row["docs"]} · 경로 {row["context"]} · 본문 {row["methods"]}')
        if issue:
            failed = True
            print(f"{key} {issue}", file=sys.stderr)
    if args.json:
        print(json.dumps(results, indent=2))
    return int(failed)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    sys.exit(main())
