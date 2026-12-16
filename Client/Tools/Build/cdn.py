"""Addressables 그룹을 콘텐츠 팩으로 빌드해 S3에 그대로 올릴 수 있는 폴더 구조로 저장소 상위의 cdn 폴더에 모은다."""

import argparse
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile
import zipfile

import mobile

CDN = mobile.ROOT.parent / "cdn"


def publish(source, pack, platform, environments, root):
    """빌드 결과 <source>의 목록 정보와 ZIP을 환경별 <root>/<환경>/<플랫폼>/<팩>/에 옮겨 담고 만든 폴더를 반환한다."""
    files = [source / "build.json", source / f"{platform}-{pack}.zip"]
    if any(not file.is_file() or not file.stat().st_size for file in files):
        raise ValueError(f"팩 빌드 결과가 없습니다. {source}")
    folders = []
    for environment in environments:
        folder = root / environment / platform / pack
        # 이전 판의 파일이 섞이지 않도록 팩 폴더를 통째로 바꾼다.
        if folder.exists():
            shutil.rmtree(folder)
        folder.mkdir(parents=True)
        for file in files:
            shutil.copyfile(file, folder / file.name)
        folders.append(folder)
    return folders


def parse_args(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("pack", nargs="?", default="GameData", help="빌드할 Addressables 그룹 이름 (기본 GameData)")
    parser.add_argument("--env", nargs="+", choices=mobile.ENVIRONMENTS, default=["dev"], help="팩을 둘 CDN 환경 폴더 (여러 개 가능)")
    parser.add_argument("--platform", nargs="+", choices=list(mobile.MODULES), default=list(mobile.MODULES))
    parser.add_argument("--number", type=int, default=1, help="build.json에 적을 빌드 번호")
    return parser.parse_args(argv)


def main():
    args = parse_args(sys.argv[1:])
    for platform in args.platform:
        # 팩 내용은 환경과 무관하므로 플랫폼마다 한 번만 빌드해 고른 환경 폴더에 같은 파일을 둔다.
        build_args = mobile.parse_args([platform, "--pack", args.pack, "--env", args.env[0], "--number", str(args.number)])
        with tempfile.TemporaryDirectory(prefix="puzzle-cdn-") as work:
            output = Path(work)
            mobile.build(build_args, output)
            for folder in publish(output, args.pack, platform, args.env, CDN):
                print(f"CDN 폴더 준비  {folder}", flush=True)
    print(f"{CDN} 아래를 S3 버킷 루트에 같은 경로로 올린다.")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        sys.exit(f"CDN 팩 준비 실패  {error}")
