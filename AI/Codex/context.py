"""사양 절과 코드 매핑에서 검색어에 관련된 원문 위치를 찾는다."""
import argparse
import re
import sys
from functools import lru_cache
from pathlib import Path

sys.dont_write_bytecode = True
ROOT = Path(__file__).resolve().parents[2]
DOCS = ROOT / "Client/docs"
ALIASES = {"inventory": "인벤토리", "replay": "리플레이", "lobby": "로비",
           "puzzle": "퍼즐", "loading": "로딩", "swap": "스왑",
           "server": "서버", "identity": "서버 계정 확인", "유저 정보": "서버 계정 확인",
           "정기 접속 확인": "user/session", "접속 확인": "user/session", "정기 조회": "user/session"}
LINK = re.compile(r"\[([^\]]*)\]\(([^)]+)\)")


@lru_cache(maxsize=None)
def lines(name):
    path = DOCS / name
    if path.is_symlink() or path.parent != DOCS or path.suffix != ".md":
        raise ValueError("docs 바로 아래의 Markdown 문서만 지원합니다.")
    return path.read_text(encoding="utf-8-sig").splitlines()


def sections(name):
    """코드 블록을 제외하고 제목별로 다음 제목 전까지의 구간을 찾는다."""
    content = lines(name)
    start, title, fenced = 0, "", False
    for i, line in enumerate(content):
        if line.startswith("```"):
            fenced = not fenced
        if not fenced and re.match(r"^#{1,6} ", line):
            if title:
                yield start + 1, title, content[start:i]
            start, title = i, line.lstrip("# ").strip()
    if title:
        yield start + 1, title, content[start:]


@lru_cache(maxsize=1)
def spec_sections():
    # 최상위 사양서에서 실제 연결한 영역을 따라간다.
    names = dict.fromkeys(re.findall(r"\]\(([\w-]+\.md)(?=[#)])", "\n".join(lines("SPEC.md"))))
    sections_by_title = []
    for name in names:
        if name in ("README.md", "IMPLEMENTATION.md"):
            continue
        for start, title, block in sections(name):
            sections_by_title.append((title, "\n".join(block).casefold(),
                                      f"{name}:{start}-{start + len(block) - 1} {title}"))
    return sections_by_title


def spec_hits(terms):
    hits = [(not any(word in title.casefold() for word in terms), result)
            for title, block, result in spec_sections() if any(word in block for word in terms)]
    return [result for _, result in sorted(hits, key=lambda item: item[0])]


@lru_cache(maxsize=1)
def server_lines():
    return (ROOT / "Server/README.md").read_text(encoding="utf-8-sig").splitlines()


def server_rows():
    """서버 코드 지도의 파일과 심볼을 클라이언트와 같은 형식으로 반환한다."""
    name = "Server/README.md"
    active = False
    for number, row in enumerate(server_lines(), 1):
        if row.startswith("## "):
            active = row == "## 서버 코드 지도"
        elif active and row.startswith("|") and "](" in row:
            files = {f"Server/{target}" for _, target in LINK.findall(row) if target.endswith(".cs")}
            yield f"{name}:{number}", row, files


def mapping_rows():
    for name in ("MAP.md", "UI.md", "INGAME.md", "DATA.md", "SCENE.md", "SERVER.md"):
        for start, title, block in sections(name):
            if title not in ("작업별 빠른 경로", "콘텐츠와 C# 매핑"):
                continue
            for number, row in enumerate(block, start):
                if row.startswith("|") and "](" in row:
                    files = {Path(target).name for _, target in LINK.findall(row)
                             if target.endswith(".cs")}
                    yield f"{name}:{number}", row, files
    yield from server_rows()


def api_routes():
    """클라이언트 API 표의 경로와 호출 지점을 연결한다."""
    for number, row in enumerate(lines("SERVER.md"), 1):
        cells = [value.strip(" `") for value in row.strip("|").split("|")]
        if len(cells) != 5 or cells[0] not in {"GET", "POST", "PUT", "PATCH", "DELETE"}:
            continue
        verb, path, _, _, call = cells
        link = LINK.fullmatch(call)
        if link:
            call = link[1].strip("`")
            source = Path(link[2]).name
        else:
            source = call.split(".")[0] + ".cs"
        yield number, verb, path.lstrip("/"), call, source


def local_routes():
    """서버 동작 표에서 로컬로 제공하는 경로와 구현 파일을 찾는다."""
    for number, line in enumerate(server_lines(), 1):
        route = re.match(r"^\| `([A-Z]+ /[^`]+)` \| ", line)
        if route:
            files = [f"Server/{target}" for _, target in LINK.findall(line) if target.endswith(".cs")]
            yield route[1], f"Server/README.md:{number} " + " · ".join(files)


@lru_cache(maxsize=1)
def technical_documents():
    # 작업 지도에서 링크한 Unity 기술 문서에서도 관련 절의 위치만 반환한다.
    base = DOCS.parent / "Assets/06_Markdown"
    targets = LINK.findall("\n".join(lines("MAP.md")) + "\n" +
                           (base / "MAP.md").read_text(encoding="utf-8-sig"))
    documents = {}
    for _, target in targets:
        name = target.split("#")[0].removeprefix("../Assets/06_Markdown/")
        path = base / name
        if not re.fullmatch(r"[\w-]+/[\w-]+\.md", name) or name in documents:
            continue
        if path.resolve() != path or not path.is_file():
            continue
        documents[name] = path.read_text(encoding="utf-8-sig").splitlines()
    return documents


def technical_hits(matches):
    for name, content in technical_documents().items():
        heading = ""
        for number, line in enumerate(content, 1):
            if line.startswith("#"):
                heading = line.lstrip("# ")
            if matches(line):
                yield f"Assets/06_Markdown/{name}:{number} {heading}"
                break


def render(groups, limit):
    output = []
    for title, results in groups:
        if not results:
            continue
        count = min(3, limit) if title.startswith("연관 후보") else limit
        output.extend([f"[{title}]", *results[:count]])
        if len(results) > count:
            output.append(f"… {len(results) - count}건 더 있음 (--limit으로 확대)")
    return "\n".join(output)


def compact(groups, limit, budget):
    """한도를 넘으면 후보 수를 줄이되 각 분류의 첫 결과와 생략 표시를 보존한다."""
    text = render(groups, limit)
    if not budget or len((text + "\n").encode()) <= budget:
        return text
    note = "[출력 축소 · --budget 0으로 해제]\n"
    reduced = [group for group in groups if not group[0].startswith("연관 후보")]
    count = min(limit, max(len(rows) for _, rows in reduced))
    while True:
        text = note + render(reduced, count)
        if count <= 1 or len((text + "\n").encode()) <= budget:
            return text
        count -= 1


def fallback(key):
    # 문서에 없는 심볼은 선언 위치만 찾는다. 파일 본문을 통째로 출력하지 않는다.
    import methods

    if not re.fullmatch(r"[a-z_]\w{2,}", key):
        return []
    hits = []
    for path in sorted(methods.SCRIPTS.rglob("*.cs")):
        if path.resolve() != path:
            continue
        content = path.read_text(encoding="utf-8-sig")
        if key not in content.casefold():
            continue
        for i, name, _ in methods.declarations(content.splitlines()):
            if name.casefold() == key:
                hits.append(f"{path.relative_to(methods.SCRIPTS)}:{i + 1} {name}")
    return hits


def mapping_summary(location, row, key, matches, full):
    """기본 출력에는 진입 파일과 대표 심볼을 남기고 검색어와 일치하는 항목을 우선한다."""
    prefix = "Server/" if location.startswith("Server/") else ""
    if full:
        plain = LINK.sub(lambda m: prefix + m[2].removeprefix("../Assets/02_Scripts/"), row)
        return plain.strip("| ").replace("`", "")
    label = row.split("|")[1].strip()
    label = LINK.sub(lambda m: m[1], label)
    if len(label) > 32:
        label = label[:31] + "…"
    files = [prefix + target.removeprefix("../Assets/02_Scripts/") for _, target in LINK.findall(row)]
    symbols = re.findall(r"`([\w.]+)(?:\(\))?`", row.strip("| ").split("|")[-1])

    def shortlist(items, count):
        ordered = sorted(dict.fromkeys(items), key=lambda value: (value.casefold() != key, not matches(value)))
        return ", ".join(ordered[:count]) + (" …" if len(ordered) > count else "")

    hits = [symbol for symbol in symbols if matches(symbol)]
    methods = shortlist(hits or symbols, 4)
    if hits and len(hits) < len(symbols) and not methods.endswith("…"):
        methods += " …"
    return " | ".join(part for part in (label, shortlist(files, 3), methods) if part)


def lookup(key, rows, args):
    terms = {key, ALIASES.get(key, key)}
    api = []
    local = dict(local_routes())
    for number, verb, path, call, source in api_routes():
        route = f"{verb} /{path}"
        queries = {path.casefold(), "/" + path.casefold(), route.casefold(),
                   path.rsplit("/", 1)[-1].casefold(), call.casefold(), call.removesuffix("()").casefold()}
        if call.startswith("IdentityLayer."):
            queries.update((ALIASES["identity"], "계정 확인", "유저 정보"))
        if key not in queries and ALIASES.get(key) not in queries:
            continue
        location = local.pop(route, "클라이언트 규격만 있음")
        api.append(f"SERVER.md:{number} {route} · {call} · {location}")
        terms.add(source.casefold())
        if call.startswith("IdentityLayer."):
            terms.add(ALIASES["identity"])
        if call.startswith("SessionCheck."):
            terms.update(("정기 접속 확인", "정기 조회", "sessioncheck"))

    for route, location in local.items():
        path = route.split(" ", 1)[1].casefold()
        if key in (route.casefold(), path, path.lstrip("/")):
            api.append(f"{route} · {location}")

    def matches(line):
        value = line.casefold()
        return any(term in value for term in terms)

    # 사양에는 스왑을 ‘교환’으로 표현하는 절도 있다.
    specs = spec_hits(terms | {"3매치"} if key in ("swap", "스왑") else terms)
    direct = [entry for entry in rows if matches(entry[1])]
    sources = set().union(*(entry[2] for entry in direct))
    related = [] if args.direct else [entry for entry in rows if entry[2] & sources and not matches(entry[1])]
    status = [f"IMPLEMENTATION.md:{i} {line.split('|')[1].strip()}"
              for i, line in enumerate(lines("IMPLEMENTATION.md"), 1)
              if line.startswith("|") and matches(line)]
    technical = list(technical_hits(matches))
    if api or key in {"server", "서버", "서버 api"}:
        technical.insert(0, "Server/README.md · 서버 구현 현황")
    if not (specs or direct or status or technical):
        hits = fallback(key)
        if hits:
            return compact([("문서 일치 없음 · C# 선언으로 재검색", hits)], args.limit, args.budget)
        return None
    output = [("사양 후보", specs), ("구현 현황", status), ("기술 문서", technical), ("API", api)]
    groups = [("직접 일치", direct)]
    if args.related:
        groups.append(("같은 C# 파일", related))
    elif not args.direct and related:
        # 파일 공유만으로 연관된 후보는 한 단계만 따라가고 설명만 압축한다.
        hints = [f"{loc} {row.split('|')[1].strip()[:48]}" for loc, row, _ in related]
        output.append(("연관 후보 (--related로 상세)", hints))
    for label, entries in groups:
        results = []
        for location, row, _ in entries:
            summary = mapping_summary(location, row, key, matches, args.related or not args.budget)
            results.append(f"{location} {summary}")
        output.append((label, results))
    return compact(output, args.limit, args.budget)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("query", nargs="+", help="기능명, 파일명 또는 심볼. 여러 검색어는 각각 따옴표로 묶는다.")
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--related", action="store_true", help="같은 파일의 다른 매핑을 펼쳐서 출력")
    mode.add_argument("--direct", action="store_true", help="연관 후보 생략")
    parser.add_argument("--limit", type=int, default=5, help="분류별 최대 행 수")
    parser.add_argument("--budget", type=int, default=4096, help="검색어별 출력 목표 바이트(0은 제한 해제)")
    args = parser.parse_args()
    if args.budget < 0:
        parser.error("출력 목표는 0 이상이어야 합니다.")
    if args.limit < 1 or not all(query.strip() for query in args.query):
        parser.error("검색어와 양수 한도가 필요합니다.")
    rows = list(mapping_rows())
    failed = False
    for query in args.query:
        result = lookup(query.strip().casefold(), rows, args)
        if not result:
            print(f"일치 항목 없음 — {query}. 더 짧은 기능명 또는 rg로 확인하세요.", file=sys.stderr)
            failed = True
            continue
        if len(args.query) > 1:
            print(f"=== {query} ===")
        print(result)
    return 2 if failed else 0


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    sys.exit(main())
