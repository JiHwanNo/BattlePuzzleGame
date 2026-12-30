"""프로젝트 C# 파일에서 메서드 후보와 선택한 본문을 표시한다."""
import argparse
import re
import sys
from pathlib import Path

SCRIPTS = Path(__file__).resolve().parents[2] / "Client/Assets/02_Scripts"
# 접근 제한자가 있는 선언을 대상으로 한다. 초기화식과 호출문은 제외한다.
DECLARATION = re.compile(
    r"^(?P<indent>[ \t]*)(?:public|private|internal|protected)\s+"
    r"(?:(?:static|virtual|abstract|override|async|sealed|new|extern|partial|unsafe|readonly)\s+)*"
    r"(?:(?:[\w.<>?,\[\]() ]+?|\([\w.<>?,\[\] ]+\))\s+)?(?P<name>(?!(?:static|readonly|new|override|virtual)\b)\w+)(?:<[\w., <>?\[\]]+>)?\s*\("
)


# XML 설명이 있는 지역 함수와 인터페이스 선언은 접근 제한자가 생략될 수 있다.
DOCUMENTED = re.compile(r"^(?P<indent>[ \t]*)(?:static )?[\w.<>?,\[\] ]+?\s+"
                        r"(?P<name>\w+)(?:<[\w., <>?\[\]]+>)?\s*\(")
TYPE = re.compile(r"^([ \t]*)(?:(?:public|private|protected|internal|sealed|abstract|static|partial|readonly)\s+)*"
                  r"(?:class|struct|interface)\s+(\w+)")


def source_path(argument):
    """루트 상대 경로, 스크립트 상대 경로 또는 유일한 파일명을 처리한다."""
    path = Path(argument)
    if path.is_absolute() or ".." in path.parts or path.suffix != ".cs":
        raise ValueError("프로젝트의 C# 상대 경로를 지정하세요.")
    if path.parts[:3] == ("Client", "Assets", "02_Scripts"):
        path = path.relative_to("Client/Assets/02_Scripts")
    elif path.parts[:2] == ("Assets", "02_Scripts"):
        path = path.relative_to("Assets/02_Scripts")
    if len(path.parts) == 1:
        found = [p for p in SCRIPTS.rglob("*.cs") if p.name == path.name]
        if len(found) != 1:
            raise ValueError("파일이 없거나 중복됩니다. 스크립트 상대 경로를 확인하세요.")
        path = found[0]
    target = SCRIPTS / path
    if target.resolve() != target or not target.is_file():
        raise ValueError("일반 C# 파일만 지원합니다.")
    return target


def declarations(lines):
    in_comment = False
    for i, line in enumerate(lines):
        stripped = line.strip()
        if in_comment or stripped.startswith("/*"):
            in_comment = "*/" not in stripped
            continue
        if "=" in line.partition("(")[0]:
            continue
        match = DECLARATION.match(line)
        if not match and i and lines[i - 1].lstrip().startswith("///"):
            match = DOCUMENTED.match(line)
        if match:
            yield i, match["name"], match["indent"]


def selected_methods(lines, names, contains=""):
    """같은 파일의 동명 메서드는 타입명으로 구분한다. 한 타입 안의 오버로드는 모두 유지한다."""
    requested = set(names)
    missing = requested.copy()
    types = []
    cursor = 0
    hits = []
    for i, name, indent in declarations(lines):
        if contains.casefold() not in name.casefold():
            continue
        if requested:
            while cursor < i:
                match = TYPE.match(lines[cursor])
                cursor += 1
                if match:
                    while types and len(types[-1][0]) >= len(match[1]):
                        types.pop()
                    types.append(match.groups())
            while types and len(types[-1][0]) >= len(indent):
                types.pop()
            keys = {name}
            if types:
                keys.add(f"{types[-1][1]}.{name}")
            if not requested.intersection(keys):
                continue
            missing.difference_update(keys)
        hits.append((i, name, indent))
    if not hits or missing:
        raise ValueError("선언을 찾지 못했습니다. rg로 확인하세요. " + ", ".join(sorted(missing)))
    return hits


def end_line(lines, start, indent):
    """프로젝트의 Allman 들여쓰기로 본문 경계를 찾는다. 모호한 경우 중단한다."""
    block = False
    expression = False
    for i in range(start, len(lines)):
        line = lines[i].rstrip()
        if block:
            if line == indent + "}":
                return i + 1
            continue
        if i > start and DECLARATION.match(line):
            break
        if line == indent + "{":
            block = True
        elif "=>" in line:
            expression = True
        if not block and line.split("//", 1)[0].rstrip().endswith(";"):
            return i + 1
        if not block and not expression and "{" in line:
            break
    raise ValueError(f"{start + 1}행의 본문 경계가 불명확합니다. 원문을 확인하세요.")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("file")
    parser.add_argument("names", nargs="*", help="메서드명 또는 타입.메서드명. 생략하면 선언 위치만 출력")
    parser.add_argument("--filter", default="", help="이름 일부로 후보 좁히기")
    args = parser.parse_args()
    try:
        path = source_path(args.file)
        lines = path.read_text(encoding="utf-8-sig").splitlines()
        hits = selected_methods(lines, args.names, args.filter)
        for i, name, indent in hits:
            if not args.names:
                print(f"{i + 1} {name}")
                continue
            end = end_line(lines, i, indent)
            while i > 0 and lines[i - 1].lstrip().startswith("///"):
                i -= 1
            print(f"--- {path.name}:{i + 1}-{end}")
            print("\n".join(lines[i:end]))
    except (OSError, ValueError) as exc:
        parser.error(str(exc))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    main()
