"""촬영본을 점검하고 새 폴더에 원본, 요약 이미지와 오프라인 갤러리를 만든다."""
import argparse
from collections import defaultdict
from datetime import datetime
from html import escape
import hashlib
import os
from pathlib import Path
import shutil
from urllib.parse import quote

from PIL import Image, ImageDraw, ImageFilter, ImageFont, ImageStat

HERE = Path(__file__).resolve().parent
HIGHLIGHTS = ["방어 전투", "일반 상점", "보유 카드", "카드 상세", "보드와 조합 미리보기",
              "시즌 메인", "링크 플레이", "배치전 진행 중", "배치전 결과", "소리와 화면 전환"]


def validate(folder):
    paths = sorted(folder.glob("*.png"), key=lambda path: int(path.stem.split("_", 1)[0]))
    if not paths or len(paths) != int((folder / "complete.txt").read_text()):
        raise ValueError("촬영 장수 불일치")
    seen = {}
    for index, path in enumerate(paths, 1):
        num, group, title = path.stem.split("_", 2)
        if int(num) != index or not group or not title:
            raise ValueError(path.name)
        with Image.open(path) as shot:
            shot.load()
            if shot.format != "PNG" or shot.size != (800, 1422):
                raise ValueError(path.name)
            gray = shot.convert("L")
            low, high = gray.getextrema()
            digest = hashlib.sha256(shot.tobytes()).digest()
            if digest in seen or low == high:
                raise ValueError(f"단색 또는 중복 화면 {path.name} {seen.get(digest, '')}")
            seen[digest] = path.name
            if title.endswith((" 플레이", " 진행 중")):
                # 배경만 보였던 프레임은 하단 경계 강도가 7.5 안팎이었다.
                edges = gray.resize((160, 284)).filter(ImageFilter.FIND_EDGES)
                if ImageStat.Stat(edges.crop((5, 152, 155, 277))).mean[0] < 10:
                    raise ValueError(f"보드 표시 확인 필요 {path.name}")
    return paths


def font(size, bold=False):
    face = "malgunbd.ttf" if bold else "malgun.ttf"
    return ImageFont.truetype(str(Path(os.environ["WINDIR"]) / "Fonts" / face), size)


def overview(paths, out, date):
    by_title = {path.stem.split("_", 2)[2]: path for path in paths}
    picks = [by_title[name] for name in HIGHLIGHTS if name in by_title]
    cols = 5
    sheet = Image.new("RGB", (1680, 124 + ((len(picks) + cols - 1) // cols) * 612), "#f1f4f1")
    draw = ImageDraw.Draw(sheet)
    draw.text((42, 28), "NEVER LAND   /   UI 둘러보기", "#123831", font=font(38, True))
    draw.text((1636, 43), f"{date}     ·     전체 {len(paths)}장     ·     800 × 1422",
              "#42635c", font=font(23), anchor="ra")
    for i, path in enumerate(picks):
        num, group, title = path.stem.split("_", 2)
        x, y = 42 + i % cols * 324, 112 + i // cols * 612
        with Image.open(path) as original:
            sheet.paste(original.resize((300, 533), Image.Resampling.LANCZOS), (x, y))
        draw.text((x, y + 546), num, "#0a7c68", font=font(21, True))
        draw.text((x + 45, y + 546), title, "#162e29", font=font(21, True))
    sheet.save(out / "01 주요 화면.png")


def gallery(source, out):
    paths = validate(source)
    date = datetime.fromtimestamp(paths[0].stat().st_mtime).strftime("%Y. %m. %d.")
    out.mkdir(exist_ok=False, parents=True)
    groups = defaultdict(list)
    for path in paths:
        num, group, title = path.stem.split("_", 2)
        groups[group].append((num, title, path))
    sections, links, ordered = [], [], []
    for i, (group, items) in enumerate(groups.items(), 1):
        folder = out / "원본" / f"{i:02} {group}"
        folder.mkdir(parents=True)
        links.append(f'<a href="#s{i}">{escape(group)} <small>{len(items)}</small></a>')
        sections.append(f'<section id="s{i}"><h2>{escape(group)} <small>{len(items)}</small></h2><div class="grid">')
        for _, title, path in items:
            num = f"{len(ordered) + 1:02}"
            dest = folder / f"{num}_{group}_{title}.png"
            ordered.append(dest)
            shutil.copyfile(path, dest)
            if dest.read_bytes() != path.read_bytes():
                raise IOError(dest)
            url = quote(dest.relative_to(out).as_posix())
            sections.append(f'<a class="shot" href="{url}" data-label="{escape(group)} · {escape(title)}">'
                            f'<img loading="lazy" src="{url}" width="800" height="1422" alt="{escape(title)}">'
                            f'<b>{num}</b> {escape(title)}</a>')
        sections.append("</div></section>")
    template = (HERE / "gallery.html").read_text("utf-8")
    page = (template.replace("@date@", date).replace("@count@", str(len(paths)))
            .replace("@links@", "".join(links)).replace("@sections@", "\n".join(sections)))
    (out / "00 전체 보기.html").write_text(page, encoding="utf-8")
    overview(ordered, out, date)
    print(out.resolve(), len(paths))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("source", type=Path)
    parser.add_argument("output", type=Path)
    args = parser.parse_args()
    gallery(args.source, args.output)
