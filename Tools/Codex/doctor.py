"""회귀 테스트, 문서 검사, 조회량 비교를 한 번에 실행한다."""
import subprocess
import sys
from pathlib import Path


def main():
    folder = Path(__file__).resolve().parent
    failed = []
    for label, args in (("회귀 테스트", ["test_tools.py"]),
                        ("문서 검사", ["verify_docs.py"]),
                        ("조회량", ["measure.py", "--check"])):
        print(f"[{label}]", flush=True)
        try:
            result = subprocess.run([sys.executable, "-B", *args], cwd=folder, timeout=60,
                                    stdout=subprocess.PIPE, stderr=subprocess.STDOUT, encoding="utf-8")
        except (OSError, subprocess.TimeoutExpired) as exc:
            print(f"실행 실패 {exc}")
            failed.append(label)
            continue
        if len(result.stdout) > 2400:
            print(f"… 출력 일부 생략. 상세 확인은 python3 -B Tools/Codex/{' '.join(args)}")
        print(result.stdout[-2400:].strip())
        if result.returncode:
            failed.append(label)
    if failed:
        print("확인 필요 — " + ", ".join(failed))
    return int(bool(failed))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    sys.exit(main())
