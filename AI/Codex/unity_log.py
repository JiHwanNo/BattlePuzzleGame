"""민감 정보가 없는 Unity 실행 로그에서 진단 메시지와 첫 발생 위치를 집계한다."""
import argparse
import re
import sys
from collections import Counter, deque
from pathlib import Path

ERROR = re.compile(
    r"\b(?:error(?:\s+[A-Z]+\d+)?\s*:(?!\s*0\b)|fatal error\b|\w*Exception\s*:|"
    r"errors?:\s*[1-9]\d*\b|assertion failed\b|compilation failed\b|scripts have compiler errors|"
    r"build completed with a result of ['\"]failed|overall result:\s*failed|"
    r"failed:\s*[1-9]\d*\b)|^\s*\[error\]", re.I)
FAILURE = re.compile(
    r"\b(?:aborting batchmode due to failure|build failed|test run failed|"
    r"error building player|failed to load scene|crash!!!|failed to compile)\b|"
    r"^crash!!!|(?:실패|오류)(?:\s*[:：](?!\s*0(?:건|개|\b))|[.!]?$)", re.I)
STACK = re.compile(r"^UnityEngine\.Debug[.:]Log(Error|Exception|Assertion|Warning)\s*\(", re.I)
WARNING = re.compile(r"\bwarning(?:\s+[A-Z]+\d+)?\s*:(?!\s*0\b)|^\s*\[warning\]", re.I)
SUMMARY = re.compile(r"^\s*(?:Test Count:|Overall result:|Test run finished|Build completed with a result)", re.I)
PREFIX = re.compile(r"^\s*(?:\[?\d{2}:\d{2}:\d{2}(?:[.,]\d+)?\]?\s*)?")
PRIVATE = re.compile(r"authorization|password|secret|token|bearer|api[_-]?key|private key|cookie|://[^ ]*\?", re.I)


def display(line):
    if PRIVATE.search(line):
        return "[민감 정보 가능성이 있어 생략]"
    return line[:300] + ("…" if len(line) > 300 else "")


def summarize(stream, limit, context):
    counts = Counter()
    first = {}
    summaries = deque(maxlen=5)
    def record(message, position, level=None):
        if not level:
            if WARNING.search(message):
                level = "경고"
            elif ERROR.search(message) or FAILURE.search(message):
                level = "오류"
            else:
                return
        key = (level, display(message))
        counts[key] += 1
        first.setdefault(key, position)

    # 메시지 뒤에 붙는 Unity 스택에서 실제 심각도를 확인한 뒤 한 번만 집계한다.
    pending = None
    for number, raw in enumerate(stream, 1):
        line = PREFIX.sub("", raw.strip(), count=1)
        if SUMMARY.search(line):
            summaries.append((number, display(line)))
        if line.startswith(("UnityEngine.StackTraceUtility:", "UnityEngine.StackTraceUtility.")):
            continue
        stack = STACK.match(line)
        if stack:
            level = "경고" if stack[1].lower() == "warning" else "오류"
            message, position = pending or (line, number)
            record(message, position, level)
            pending = None
            continue
        if pending:
            record(*pending)
        pending = (line, number) if line else None
    if pending:
        record(*pending)

    print("감지한 진단 행 수 (종료 코드와 테스트 보고서 별도 확인)")
    selected = set()
    for severity in ("오류", "경고"):
        keys = [key for key in counts if key[0] == severity]
        print(f"{severity} {sum(counts[k] for k in keys)}행 / {len(keys)}종")
        for key in keys[:limit]:
            selected.add(first[key])
            print(f"  L{first[key]} ×{counts[key]} {key[1]}")
        if len(keys) > limit:
            print(f"  … {len(keys) - limit}종 더 있음 (--limit으로 확대)")
    for number, line in summaries:
        print(f"결과 원문 L{number} {line}")
    if context:
        stream.seek(0)
        nearby = {n + offset for n in selected for offset in range(-context, context + 1)}
        for number, raw in enumerate(stream, 1):
            if number in nearby:
                print(f"L{number} {display(raw.rstrip())}")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("log", type=Path, help="민감 정보를 제거한 .log 파일")
    parser.add_argument("--limit", type=int, default=5, help="종류별 최대 메시지 수")
    parser.add_argument("--context", type=int, default=0, help="첫 발생 전후에 함께 표시할 행 수")
    args = parser.parse_args()
    path = args.log
    if args.limit < 1 or not 0 <= args.context <= 50:
        parser.error("한도는 양수, 주변 행 수는 0~50이어야 합니다.")
    if path.suffix.lower() != ".log" or path.is_symlink() or not path.is_file():
        parser.error("일반 .log 파일만 지원합니다.")
    try:
        with path.open(encoding="utf-8-sig", errors="replace") as stream:
            summarize(stream, args.limit, args.context)
    except OSError as exc:
        parser.error(str(exc))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    main()
