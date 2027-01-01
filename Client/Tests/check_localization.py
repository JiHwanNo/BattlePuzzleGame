"""게임 화면에 번역되지 않은 문구나 누락된 정적 키가 다시 들어오는지 확인한다."""
from pathlib import Path
import re
import sys
from xml.etree import ElementTree


ASSETS = Path(__file__).resolve().parents[1] / "Assets"
TEXT = re.compile(r"^\s*m_[Tt]ext:\s*(.*)$")
OVERRIDE = re.compile(r"^\s*propertyPath: m_[Tt]ext$")
KEY_FIELD = re.compile(r"^\s*(?:- )?(?:Key|LabelKey|TitleKey|BodyKey|DetailKey|_\w+TipKey): ([a-z0-9_.]+)$")
LOOKUP = re.compile(r'\b(?:LocalizationManager\.Text|Text)\(\s*(?:TextLanguage\.\w+,\s*)?"([a-z_]+\.[a-z0-9_.]+)"(?=\s*[,);])')
# 조건식과 상수에 저장한 키도 검사한다. 접두사만 있는 "combat.trap_" 같은 조합식은 제외한다.
KEY_NAME = re.compile(r'"([a-z_]+\.[a-z0-9_.]*[a-z0-9])"')
LITERAL = re.compile(r'\.(?:text\s*\+?=\s*|SetText\(\s*)[$@]*"[^"]')


def check_assets(path, keys):
    """기본 TMP 값과 프리팹 인스턴스 재정의, 직렬화한 문구 키를 확인한다."""
    override = False
    for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        match = TEXT.match(line)
        if override:
            match = re.match(r"^\s*value:\s*(.*)$", line)
        override = bool(OVERRIDE.match(line))
        # TMP 입력란은 빈 커서의 위치를 정하기 위해 폭이 없는 공백을 저장한다.
        if match and match[1].strip() not in ("", '""', "''", r'"\u200B"', "\u200b"):
            yield number, "직접 저장한 화면 문구"
        field = KEY_FIELD.match(line)
        if field and field[1] not in keys:
            yield number, f"문구 키 누락 {field[1]}"


def check_script(path, keys):
    """화면에 직접 대입한 문자열과 완전한 이름으로 조회하는 키를 확인한다."""
    namespaces = {key.partition(".")[0] for key in keys}
    for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        if line.lstrip().startswith("//"):
            continue
        if LITERAL.search(line):
            yield number, "문구 표를 거치지 않은 텍스트 대입"
        names = set(LOOKUP.findall(line))
        names.update(key for key in KEY_NAME.findall(line) if key.partition(".")[0] in namespaces)
        for key in sorted(names):
            if key not in keys:
                yield number, f"문구 키 누락 {key}"


def check_startup(keys):
    """로딩에 필요한 영문 키와 세 씬의 직접 참조를 확인한다."""
    path = ASSETS / "04_Resources/StartupLocalization.xml"
    table = ElementTree.parse(path)
    embedded = {row.attrib["key"] for row in table.findall("Text")}
    required = {key for key in keys if key.startswith(("startup.", "loading.", "scene."))}
    required.update(("account.checking", "account.expired", "account.check_failed"))
    for script in (ASSETS / "02_Scripts").rglob("*.cs"):
        for line in script.read_text(encoding="utf-8-sig").splitlines():
            if "LocalizationManager.StartupText(" in line:
                required.update(KEY_NAME.findall(line))
    for key in sorted(required - embedded):
        yield f"내장 영문 키 누락 {key}"

    meta = path.with_suffix(".xml.meta").read_text(encoding="utf-8-sig")
    guid = re.search(r"^guid: ([0-9a-f]{32})$", meta, re.MULTILINE).group(1)
    for scene in ("TitleScene", "SharedScene", "LoadingScene"):
        content = (ASSETS / f"01_Scenes/{scene}.unity").read_text(encoding="utf-8-sig")
        if not any("_startupTexts:" in line and guid in line for line in content.splitlines()):
            yield f"{scene} 내장 영문 표 연결 누락"
    for group in (ASSETS / "AddressableAssetsData/AssetGroups").glob("*.asset"):
        if guid in group.read_text(encoding="utf-8-sig"):
            yield f"내장 영문 표가 어드레서블 그룹에 등록됨 {group.name}"


def main():
    table = ElementTree.parse(ASSETS / "04_Resources/Localization.xml")
    keys = {row.attrib["key"] for row in table.findall("Text")}
    files = errors = 0
    for problem in check_startup(keys):
        print(problem)
        errors += 1
    for folder, pattern, check in (
        ("01_Scenes", "*.unity", check_assets),
        ("Resources/Prefab", "*.prefab", check_assets),
        ("02_Scripts", "*.cs", check_script),
    ):
        for path in sorted((ASSETS / folder).rglob(pattern)):
            if path.name == "ToolScene.unity" or {"StageMapTool", "Editor"} & set(path.relative_to(ASSETS).parts):
                continue
            files += 1
            for number, problem in check(path, keys):
                print(f"{path.relative_to(ASSETS)}:{number} {problem}")
                errors += 1
    print(f"게임 화면 {files}개 파일, 문구 키 {len(keys)}개, 오류 {errors}건")
    return int(errors != 0)


if __name__ == "__main__":
    sys.exit(main())
