"""전장 스킨 시안 회차 관리와 확정한 묶음 한 개의 신규 등록. 저장소 루트에서 실행한다."""
import argparse
import hashlib
import json
from pathlib import Path
import re
import struct
import sys
import uuid
import zlib

ASSETS = Path("Client/Assets")
ART = ASSETS / "04_Resources"
BASE = ART / "LobbyFieldBrook.asset"
GROUPS = ASSETS / "AddressableAssetsData/AssetGroups"
GROUP = GROUPS / "BuildIn_Resource.asset"
PARTS = {"Background": "LobbyBrookMeadow", "Terrain": "LobbyTerrain", "Ground": "LobbyBrookGround"}
VIEWS = ("Lobby", "Bridge", "Gate")


def require(ok, message):
    if not ok:
        raise ValueError(message)


def save(path, data):
    with path.open("x", encoding="utf-8") as output:
        json.dump(data, output, ensure_ascii=False, indent=2)
        output.write("\n")


def read(path):
    return json.loads(path.read_text(encoding="utf-8"))


def valid_id(key):
    # Unity의 char.IsLetterOrDigit는 UTF-16 코드 단위별로 문자와 십진 숫자만 허용한다.
    require(isinstance(key, str) and key and key.casefold() != "brook" and
            all(ord(c) <= 0xffff and (c.isalpha() or c.isdecimal() or c in "-_") for c in key),
            "새 ID에는 문자, 숫자, 밑줄, 하이픈만 사용하세요. brook은 기본 스킨입니다.")


def init(key, count):
    valid_id(key)
    require(count >= 5, "서로 다른 시안이 5개 이상 필요합니다.")
    root = Path("build/Design")
    root.mkdir(parents=True, exist_ok=True)
    version = 1
    while (root / f"FieldSkin-{key}-v{version}").exists():
        version += 1
    folder = root / f"FieldSkin-{key}-v{version}"
    folder.mkdir()
    options = []
    for index in range(1, count + 1):
        (folder / "source" / f"{index:02}").mkdir(parents=True)
        options.append(dict(Title="", Notes="", Upper="#7ABAC2", Lower="#52A1B3"))
    save(folder / "round.json", dict(Id=key, Options=options))
    print(folder.resolve())


def png(path, shape):
    """PNG 조각의 체크섬과 크기를 검사한다. 원본 바이트는 변환하지 않는다."""
    data = path.read_bytes()
    require(data[:8] == b"\x89PNG\r\n\x1a\n" and data[12:16] == b"IHDR", f"PNG 형식 오류 {path}")
    width, height = struct.unpack_from(">II", data, 16)
    require(width and height and shape(width, height), f"크기 오류 {path} ({width}×{height})")
    pos = 8
    pixels = False
    while pos < len(data):
        size = struct.unpack_from(">I", data, pos)[0]
        end = pos + 8 + size
        tag = data[pos+4:pos+8]
        require(zlib.crc32(data[pos+4:end]) == struct.unpack_from(">I", data, end)[0], f"PNG 손상 {path}")
        pos = end + 4
        pixels |= tag == b"IDAT" and size > 0
        if tag == b"IEND":
            break
    require(pixels and tag == b"IEND" and pos == len(data), f"PNG 누락 {path}")
    return data


def digest(data):
    return hashlib.sha256(data).hexdigest()


def source(folder):
    spec = read(folder / "round.json")
    valid_id(spec["Id"])
    require(len(spec["Options"]) >= 5, "시안이 5개 이상 필요합니다.")
    unique = set()
    files = {}
    # 기본 임포터가 시안 원본을 축소하거나 비율을 변경하지 않는 범위만 허용한다.
    sizes = {"Background": lambda w, h: w*2 == h*3 and w <= 2048,
             "Terrain": lambda w, h: w == h*2 and w <= 2048 and w % 4 == 0,
             "Ground": lambda w, h: w == h and w <= 512}
    for number, option in enumerate(spec["Options"], 1):
        require(option["Title"].strip() and option["Notes"].strip(), f"{number}번 이름과 사양을 채우세요.")
        for tint in ("Upper", "Lower"):
            require(re.fullmatch("#[0-9a-fA-F]{6}", option[tint]), f"{number}번 {tint}에 #RRGGBB가 필요합니다.")
        for part in PARTS:
            path = folder / "source" / f"{number:02}" / f"{part}.png"
            key = str(path.relative_to(folder))
            files[key] = digest(png(path, sizes[part]))
            if part == "Background":
                require(files[key] not in unique, f"{number}번 배경이 다른 시안과 같습니다.")
                unique.add(files[key])
    return {"spec": spec, "files": files}


def reviewed(folder):
    snapshot = source(folder)
    require(snapshot == read(folder / "prepared.json"), "준비한 사양과 원본이 달라졌습니다. 새 회차로 비교하세요.")
    for number, _ in enumerate(snapshot["spec"]["Options"], 1):
        for view in VIEWS:
            path = folder / view / f"{number:02}.png"
            snapshot["files"][str(path.relative_to(folder))] = digest(png(path, lambda w, h: (w, h) == (800, 1422)))
    return snapshot


def substitute(text, pattern, value):
    require(len(re.findall(pattern, text, re.M)) == 1, f"기본 에셋 형식 확인 필요 {pattern}")
    return re.sub(pattern, lambda _: value, text, flags=re.M)


def clone_meta(path):
    text = path.read_text(encoding="utf-8")
    guid = uuid.uuid4().hex
    text = substitute(text, r"^guid: [a-f0-9]{32}$", "guid: " + guid)
    if "spriteID:" in text:
        text = substitute(text, r"^    spriteID: [a-f0-9]{32}$", "    spriteID: " + uuid.uuid4().hex)
    return guid, ("\n".join(line.rstrip() for line in text.splitlines()) + "\n").encode()


def unity_value(line):
    """Unity가 한글을 유니코드 이스케이프로 저장한 경우에도 같은 ID와 주소를 찾는다."""
    value = line.split(":", 1)[1].strip()
    if value.startswith('"'):
        value = json.loads(value)
    return value.strip("'").casefold()


def install(folder, number):
    snapshot = reviewed(folder)
    require(snapshot == read(folder / "reviewed.json"), "보여 준 시안이 변경되어 등록하지 않았습니다.")
    spec = snapshot["spec"]
    require(1 <= number <= len(spec["Options"]), "확정 번호를 확인하세요.")
    selected = spec["Options"][number - 1]
    key = spec["Id"]
    address = "LobbyFieldSkin/" + key
    name = "LobbyField_" + key
    asset = ART / (name + ".asset")
    for group in GROUPS.glob("*.asset"):
        for line in group.read_text(encoding="utf-8").splitlines():
            if line.strip().startswith("m_Address:"):
                require(unity_value(line) != address.casefold(), f"기존 주소 {address}")
    for other in ART.rglob("*.asset"):
        for line in other.read_text(encoding="utf-8").splitlines():
            if line.startswith("  _id:"):
                require(unity_value(line) != key.casefold(), f"기존 ID {other}")
    text = BASE.read_text(encoding="utf-8")
    text = substitute(text, "^  m_Name: LobbyFieldBrook$", "  m_Name: " + name)
    text = substitute(text, "^  _id: brook$", "  _id: " + json.dumps(key, ensure_ascii=False))
    outputs = {}
    for part, original in PARTS.items():
        path = folder / "source" / f"{number:02}" / f"{part}.png"
        image = path.read_bytes()
        require(digest(image) == snapshot["files"][str(path.relative_to(folder))], f"시안 변경 {path}")
        base = ART / "Images" / (original + ".png")
        if base.read_bytes() == image:
            continue
        target = ART / "Images" / f"{name}_{part}.png"
        outputs[target] = image
        guid, outputs[target.with_suffix(".png.meta")] = clone_meta(base.with_suffix(".png.meta"))
        field = "_" + part.lower()
        file_id = 21300000 if part == "Ground" else 2800000
        text = substitute(text, rf"^  {field}: .+$", f"  {field}: {{fileID: {file_id}, guid: {guid}, type: 3}}")
    for tint in ("Upper", "Lower"):
        color = selected[tint]
        rgb = ", ".join(f"{c}: {int(color[i:i+2], 16)/255:.8f}" for c, i in zip("rgb", (1, 3, 5)))
        text = substitute(text, f"^  _{tint.lower()}Tint: .+$", f"  _{tint.lower()}Tint: {{{rgb}, a: 1}}")
    outputs[asset] = text.encode()
    guid, outputs[asset.with_suffix(".asset.meta")] = clone_meta(BASE.with_suffix(".asset.meta"))
    original = GROUP.read_bytes()
    newline = b"\r\n" if b"\r\n" in original else b"\n"
    marker = b"  m_SerializeEntries:" + newline
    require(original.count(marker) == 1, "Addressables 그룹 형식 확인 필요")
    entry = newline.join(line.encode() for line in [
        f"  - m_GUID: {guid}", f"    m_Address: {address}", "    m_ReadOnly: 0",
        "    m_SerializedLabels: []", "    FlaggedDuringContentUpdateRestriction: 0", ""])
    for path in outputs:
        require(not path.exists() and not path.is_symlink(), f"기존 파일 보존 {path}")
    created = []
    scratch = GROUP.with_name(GROUP.name + "." + guid + "~")
    try:
        for path, data in outputs.items():
            with path.open("xb") as stream:
                created.append(path)
                stream.write(data)
        with scratch.open("xb") as stream:
            created.append(scratch)
            stream.write(original.replace(marker, marker + entry))
        require(GROUP.read_bytes() == original, "다른 작업에서 그룹을 변경했습니다.")
        scratch.replace(GROUP)
    except BaseException:
        for path in reversed(created):
            if path == scratch or path.read_bytes() == outputs[path]:
                path.unlink(missing_ok=True)
        raise
    print(f"{number:02} {selected['Title']} → {asset} ({address})")


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="action", required=True)
    start = commands.add_parser("init")
    start.add_argument("id")
    start.add_argument("--count", type=int, default=5)
    for action in ("prepare", "review", "install"):
        command = commands.add_parser(action)
        command.add_argument("folder", type=Path)
        if action == "install":
            command.add_argument("--confirmed", type=int, required=True)
    args = parser.parse_args()
    require(BASE.is_file() and GROUP.is_file(), "전장 스킨이 구현된 저장소 루트에서 실행하세요.")
    if args.action == "init":
        init(args.id, args.count)
    elif args.action == "prepare":
        save(args.folder / "prepared.json", source(args.folder))
    elif args.action == "review":
        save(args.folder / "reviewed.json", reviewed(args.folder))
        print((args.folder / "Lobby").resolve())
    else:
        install(args.folder, args.confirmed)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, OSError, KeyError, TypeError, struct.error) as error:
        sys.exit(f"등록 전 확인 필요 — {error}")
