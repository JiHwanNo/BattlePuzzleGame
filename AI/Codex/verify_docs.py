"""프로젝트 Markdown 진입 링크, 줄 수, C# 파일과 매핑된 심볼을 검사한다."""
import argparse
import re
import sys
from functools import lru_cache
from pathlib import Path
from urllib.parse import unquote

sys.dont_write_bytecode = True
import context
import methods

ROOT = context.ROOT
SPEC_NAMES = {"SPEC.md", "LEAGUE.md"} | set(re.findall(
    r"\]\(([\w-]+\.md)(?=[#)])", "\n".join(context.lines("SPEC.md")))) - {"README.md", "IMPLEMENTATION.md"}


def documents():
    yield from ROOT.glob("*.md")
    yield from (ROOT / "Client").glob("*.md")
    for folder in ("Client/docs", "Client/Assets/06_Markdown", "AI", "Server", "AdminTool", "Design"):
        yield from (ROOT / folder).rglob("*.md")


def prose(lines):
    fenced = False
    for number, line in enumerate(lines, 1):
        if line.lstrip().startswith(("```", "~~~")):
            fenced = not fenced
        elif not fenced:
            yield number, line


def anchors(lines):
    names = set()
    for _, line in prose(lines):
        if re.match(r"^#{1,6} ", line):
            base = re.sub(r"[^\w -]", "", line.lstrip("# ").strip().lower()).replace(" ", "-")
            name, i = base, 0
            while name in names:
                i += 1
                name = f"{base}-{i}"
            names.add(name)
    return names


@lru_cache(maxsize=None)
def resolve_target(base, name):
    """한 번의 검사 안에서 같은 상대 경로의 파일 시스템 조회를 공유한다."""
    return (base / name).resolve()


def check_links(path, lines, headings):
    for number, line in prose(lines):
        for _, target in context.LINK.findall(re.sub(r"`[^`]*`", "", line)):
            if re.match(r"\w+:", target):
                continue
            name, _, anchor = target.partition("#")
            dest = resolve_target(path.parent, unquote(name)) if name else path
            if not dest.is_relative_to(ROOT) or not dest.exists():
                yield f"{path.relative_to(ROOT)}:{number} 링크 대상 없음 {target}"
            elif anchor and dest.suffix == ".md" and unquote(anchor) not in headings.get(dest, set()):
                yield f"{path.relative_to(ROOT)}:{number} 앵커 없음 {target}"


def symbols(lines):
    """메서드 선언과 타입·필드·프로퍼티 이름을 수집한다. 호출만 있는 행은 제외한다."""
    result = {name for _, name, _ in methods.declarations(lines)}
    for line in lines:
        if re.match(r"^\s*(public|private|protected|internal|class|struct|enum|interface)\s", line):
            head = re.split(r"[=({;:]", line, maxsplit=1)[0]
            result.update(re.findall(r"\b\w+\b", head))
    return result


def check_mapping(rows, sources):
    covered = set()
    for loc, row, _ in rows:
        if loc.startswith("MAP.md:"):
            continue
        base = ROOT / "Server" if loc.startswith("Server/") else context.DOCS
        paths = {resolve_target(base, target) for _, target in context.LINK.findall(row)
                 if target.endswith(".cs")}
        if not paths:
            yield f"{loc} C# 파일 링크 없음"
            continue
        covered.update(paths)
        names = set().union(*(sources.get(p, set()) for p in paths))
        column = row.strip("| ").split("|")[-1]
        assets = {Path(target).stem for _, target in context.LINK.findall(row)
                  if target.endswith(".shader")}
        for ref in re.findall(r"`([\w.]+)(?:\(\))?`", column):
            if ref not in assets and not set(ref.split(".")) <= names:
                yield f"{loc} 선언 확인 필요 {ref}"
    for path in sorted(sources.keys() - covered):
        yield f"매핑 누락 {path.relative_to(ROOT)}"


def mapped_sources():
    """Unity 게임 스크립트와 로컬 서버·관리자 도구의 수기 작성 소스만 검사한다."""
    paths = [*methods.SCRIPTS.rglob("*.cs"), *(ROOT / "Server").glob("*.cs"), *(ROOT / "AdminTool").glob("*.cs")]
    return {p: symbols(p.read_text(encoding="utf-8-sig").splitlines())
            for p in paths if p.is_file() and p.resolve() == p}


def audit():
    resolve_target.cache_clear()
    files = {p: p.read_text(encoding="utf-8-sig").splitlines() for p in documents()
             if p.is_file() and p.resolve() == p}
    headings = {p: anchors(lines) for p, lines in files.items()}
    problems = []
    for path, lines in files.items():
        limit = 199 if path.parent == context.DOCS and path.name in SPEC_NAMES else 200
        if len(lines) > limit:
            problems.append(f"{path.relative_to(ROOT)} {len(lines)}행 (상한 {limit})")
        problems.extend(check_links(path, lines, headings))
    sources = mapped_sources()
    problems.extend(check_mapping(context.mapping_rows(), sources))
    return len(files), len(sources), problems


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--limit", type=int, default=10)
    args = parser.parse_args()
    if args.limit < 1:
        parser.error("양수 한도가 필요합니다.")
    docs, sources, problems = audit()
    print(f"Markdown {docs}개 · C# {sources}개 · 확인 필요 {len(problems)}건")
    for problem in problems[:args.limit]:
        print(problem)
    if len(problems) > args.limit:
        print(f"… {len(problems) - args.limit}건 더 있음 (--limit으로 확대)")
    return int(bool(problems))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    sys.exit(main())
