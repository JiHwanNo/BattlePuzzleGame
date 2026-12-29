"""모바일 C# 컴파일 검사, 앱 빌드 또는 Addressables 그룹 단독 빌드를 실행한다."""

import argparse
from contextlib import contextmanager
import getpass
import hashlib
import json
import os
from pathlib import Path
import plistlib
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile

ROOT = Path(__file__).resolve().parents[2]
PRODUCT = "PuzleBattleGame"
MODULES = {"Android": "AndroidPlayer", "iOS": "iOSSupport"}
# ServiceSettings.cs의 ServiceEnvironment 순서와 같다.
ENVIRONMENTS = ("dev", "alpha", "live")
# dev 서버·CDN 폴더를 쓰되 팩을 CDN에서 받는 앱이다. dev는 CDN 없이 팩을 앱에 넣는다.
DEV_CDN = "dev_cdn"
BUILD_ENVIRONMENTS = ENVIRONMENTS + (DEV_CDN,)
SETTINGS = "Assets/04_Resources/ServiceSettings.asset"
# dev_cdn·alpha·live에서는 CDN 팩으로만 배포하고 dev 앱에는 직접 넣는 Addressables 그룹이다.
CDN_ONLY_GROUPS = ("Font_Ko",)
SCHEMAS = "Assets/AddressableAssetsData/AssetGroups/Schemas"


def editor_version():
    version_file = ROOT / "ProjectSettings/ProjectVersion.txt"
    match = re.search(r"^m_EditorVersion: (\S+)$", version_file.read_text(), re.M)
    if not match:
        raise ValueError("ProjectVersion.txt에 에디터 버전이 없습니다.")
    return match[1]


def find_editor(platform, skip_native):
    version = editor_version()
    hub = Path("/Applications/Unity/Hub/Editor") / version
    default = hub / "Unity.app/Contents/MacOS/Unity"
    if sys.platform == "win32":
        default = Path(os.environ["ProgramFiles"]) / "Unity/Hub/Editor" / version / "Editor/Unity.exe"
    editor = Path(os.environ.get("UNITY_EDITOR", default))
    if not editor.is_file():
        raise FileNotFoundError(f"Unity {version} 실행 파일이 없습니다. {editor}")
    contents = editor.resolve().parents[1]
    roots = [contents.parent.parent, contents, editor.parent / "Data"]
    if not any((root / "PlaybackEngines" / MODULES[platform]).is_dir() for root in roots):
        raise FileNotFoundError(f"Unity {version}에 {platform} Build Support가 필요합니다.")
    if platform == "iOS" and not skip_native:
        subprocess.run(["xcrun", "--sdk", "iphoneos", "--show-sdk-path"], check=True)
    return editor


def select_environment(project, name):
    """프로젝트 사본의 서비스 설정에서 접속 환경과 dev의 CDN 사용 여부만 바꾼다. 저장소의 에셋은 건드리지 않는다."""
    asset = project / SETTINGS
    text = asset.read_text(encoding="utf-8")
    uses_cdn = name == DEV_CDN
    name = "dev" if uses_cdn else name
    changed, count = re.subn(r"^(  _environment: )\d+$", rf"\g<1>{ENVIRONMENTS.index(name)}", text, flags=re.M)
    if count != 1:
        raise ValueError(f"서비스 설정에서 _environment를 찾지 못했습니다. {SETTINGS}")
    changed, count = re.subn(r"^(  _devUsesCdn: )\d+$", rf"\g<1>{int(uses_cdn)}", changed, flags=re.M)
    if count != 1:
        raise ValueError(f"서비스 설정에서 _devUsesCdn을 찾지 못했습니다. {SETTINGS}")
    asset.write_text(changed, encoding="utf-8")
    section = re.search(rf"^  _{name}:\n((?:    .*\n)+)", changed, flags=re.M)
    if name != "dev" and (not section or not re.search(r"^    ServerBaseUrl: \S", section[1], flags=re.M)):
        print(f"경고  {name} 환경의 서버 주소가 비어 있어 이 빌드는 서버에 접속하지 못합니다.", flush=True)


def include_cdn_groups(project):
    """프로젝트 사본에서 CDN 전용 그룹을 앱 빌드에 포함시킨다. dev 앱은 CDN 없이 이 그룹을 직접 읽는다."""
    for group in CDN_ONLY_GROUPS:
        asset = project / SCHEMAS / f"{group}_BundledAssetGroupSchema.asset"
        changed, count = re.subn(r"^(  m_IncludeInBuild: )\d+$", r"\g<1>1", asset.read_text(encoding="utf-8"), flags=re.M)
        if count != 1:
            raise ValueError(f"그룹 설정에서 m_IncludeInBuild를 찾지 못했습니다. {group}")
        asset.write_text(changed, encoding="utf-8")


def snapshot(project, environment):
    # 작업 트리의 변경 사항을 반영하되 사용자 설정, 캐시, 로컬 리플레이는 제외한다.
    files = subprocess.check_output(
        ["git", "ls-files", "-z", "--cached", "--others", "--exclude-standard",
         "--", "Assets", "Packages", "ProjectSettings"], cwd=ROOT)
    for name in os.fsdecode(files).split("\0"):
        if not name:
            continue
        source = ROOT / name
        if source.is_symlink() or not source.is_file():
            continue
        if source.name.startswith(".") or source.suffix.lower() in {
            ".jks", ".keystore", ".pem", ".cer", ".p12", ".pfx", ".p8", ".key", ".mobileprovision"
        }:
            continue
        dest = project / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(source, dest)
    editor = project / "Assets/Editor"
    editor.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(Path(__file__).with_name("MobileBuild.cs"), editor / "MobileBuild.cs")
    select_environment(project, environment)
    if environment == "dev":
        include_cdn_groups(project)


def source_hash(project):
    """두 플랫폼에서 파일 경로와 내용이 같은지 임포트 전에 비교할 수 있게 한다."""
    digest = hashlib.sha256()
    for path in sorted(project.rglob("*")):
        if path.is_file():
            digest.update(path.relative_to(project).as_posix().encode("utf-8"))
            digest.update(b"\0")
            file_digest = hashlib.sha256()
            with path.open("rb") as stream:
                while chunk := stream.read(1024 * 1024):
                    file_digest.update(chunk)
            digest.update(file_digest.digest())
    return digest.hexdigest()


def verify_content(sizes):
    """앱의 aa 폴더 한 곳에 초기 설정, 카탈로그, 해시와 로컬 번들이 모두 있는지 검사한다."""
    missing = [name for name in ("settings.json", "catalog.bin", "catalog.hash") if not sizes.get(name)]
    bundles = [size for name, size in sizes.items() if name.endswith(".bundle")]
    if missing or not bundles or not all(bundles):
        raise ValueError(f"앱의 Addressables 파일이 없거나 비었습니다. {missing or ['*.bundle']}")


def verify_apk(apk):
    with zipfile.ZipFile(apk) as archive:
        sizes = {item.filename: item.file_size for item in archive.infolist() if not item.is_dir()}
        for path in ("AndroidManifest.xml", "lib/arm64-v8a/libunity.so"):
            if not sizes.get(path):
                raise ValueError(f"APK 필수 파일이 없거나 비었습니다. {path}")
        verify_content({path.removeprefix("assets/aa/"): size for path, size in sizes.items()
                        if path.startswith("assets/aa/")})
        if archive.testzip() is not None:
            raise ValueError("APK 무결성 검사에 실패했습니다.")


def usb_keystore():
    """Windows 이동식 디스크의 프로젝트 전용 폴더에서 키스토어 하나를 찾는다."""
    if sys.platform != "win32":
        raise ValueError("USB 서명은 Windows에서 지원합니다.")
    import ctypes
    roots = (Path(f"{letter}:/") for letter in "ABCDEFGHIJKLMNOPQRSTUVWXYZ"
             if ctypes.windll.kernel32.GetDriveTypeW(f"{letter}:\\") == 2)
    return select_keystore(roots)


def select_keystore(roots):
    stores = []
    for root in roots:
        folder = root / "BattlePuzzleGame_Key/Android"
        if folder.is_dir():
            stores.extend(p for p in folder.iterdir() if p.is_file() and p.suffix.lower() in {".jks", ".keystore"})
    if len(stores) != 1:
        raise ValueError("USB의 BattlePuzzleGame_Key/Android 폴더에 .keystore 또는 .jks 파일이 하나 필요합니다.")
    return stores[0]


def sign_apk(apk, unity, store, alias):
    """Unity 종료 후 Android SDK에만 표준 입력으로 비밀번호를 전달하고 최종 서명을 검증한다."""
    android = unity.parent / "Data/PlaybackEngines/AndroidPlayer"
    java = android / "OpenJDK/bin/java.exe"
    jars = list((android / "SDK/build-tools").glob("*/lib/apksigner.jar"))
    if not java.is_file() or not jars:
        raise FileNotFoundError("Unity Android Build Support의 OpenJDK와 SDK Build Tools가 필요합니다.")
    jar = max(jars, key=lambda p: tuple(map(int, re.findall(r"\d+", p.parents[1].name))))
    tool = [str(java), "-Dfile.encoding=UTF-8", "-jar", str(jar)]
    password = getpass.getpass("키스토어 비밀번호: ")
    if not password:
        raise ValueError("키스토어 비밀번호가 비어 있습니다.")
    key_password = getpass.getpass("키 비밀번호 (같으면 Enter): ") or password
    signed = apk.with_suffix(".signed.apk")
    subprocess.run([*tool, "sign", "--ks", str(store), "--ks-key-alias", alias,
                    "--ks-pass", "stdin", "--key-pass", "stdin", "--v4-signing-enabled", "false",
                    "--in", str(apk), "--out", str(signed)],
                   input=f"{password}\n{key_password}\n".encode("utf-8"), check=True)
    subprocess.run([*tool, "verify", "--verbose", str(signed)], check=True)
    signed.replace(apk)


def build_ios(export, output, args):
    project = export / "Unity-iPhone.xcodeproj"
    if not (project / "project.pbxproj").is_file():
        raise FileNotFoundError("Unity가 iOS Xcode 프로젝트를 만들지 못했습니다.")
    derived = export.parent / "DerivedData"
    print("Xcode에서 기기용 앱을 컴파일합니다.", flush=True)
    with (output / "xcode.log").open("wb") as log:
        subprocess.run([
            "xcodebuild", "-project", str(project), "-scheme", "Unity-iPhone",
            "-configuration", "Release", "-destination", "generic/platform=iOS",
            "-derivedDataPath", str(derived), "CODE_SIGNING_ALLOWED=NO",
            "CODE_SIGNING_REQUIRED=NO", "build"
        ], stdout=log, stderr=subprocess.STDOUT, check=True)
    products = derived / "Build/Products/Release-iphoneos"
    apps = list(products.glob("*.app"))
    if len(apps) != 1:
        raise ValueError("기기용 앱 한 개가 필요합니다.")
    app = apps[0]
    info = plistlib.loads((app / "Info.plist").read_bytes())
    executable = app / info["CFBundleExecutable"]
    if (info["CFBundleIdentifier"] != args.app_id or
            info["CFBundleVersion"] != str(args.number) or
            not executable.is_file() or not executable.stat().st_size):
        raise ValueError("iOS 앱 식별자, 빌드 번호 또는 실행 파일을 확인하세요.")
    roots = [p.parent for p in app.rglob("aa/settings.json")]
    if len(roots) != 1:
        raise ValueError("iOS 앱의 Addressables 설정을 한 곳에서 찾을 수 있어야 합니다.")
    root = roots[0]
    verify_content({p.relative_to(root).as_posix(): p.stat().st_size for p in root.rglob("*") if p.is_file()})
    # 임시 프로젝트의 Burst 디버그 자료와 macOS 파일 메타데이터를 결과물에서 제외한다.
    for debug in export.glob("*_DoNotShip"):
        debug.rename(export.parent / debug.name)
    for source, label in [(export, "Xcode"), (app, "unsigned")]:
        archive = output / f"{PRODUCT}-{label}.zip"
        subprocess.run(["ditto", "-c", "-k", "--norsrc", "--noextattr", "--noacl",
                        "--keepParent", str(source), str(archive)], check=True)
        with zipfile.ZipFile(archive) as result:
            if result.testzip() is not None or not result.namelist():
                raise ValueError(f"iOS 압축 파일 검사에 실패했습니다. {label}")


def archive_pack(target, output, args):
    """선택한 그룹의 독립 카탈로그와 번들만 설치 경로에 맞추어 묶는다."""
    catalog = target / "catalog.bin"
    catalog_hash = target / "catalog.hash"
    bundles = sorted(target.glob("*.bundle"))
    files = [catalog, catalog_hash, *bundles]
    if not bundles or any(not f.is_file() or not f.stat().st_size for f in files):
        raise ValueError("팩에 카탈로그, 해시 또는 번들이 없습니다.")
    root = Path("ContentPacks") / args.platform / args.pack
    archive = output / f"{args.platform}-{args.pack}.zip"
    with zipfile.ZipFile(archive, "x", compression=zipfile.ZIP_DEFLATED) as result:
        for file in files:
            result.write(file, root / file.name)
    with zipfile.ZipFile(archive) as result:
        if result.testzip() is not None:
            raise ValueError("팩 무결성 검사에 실패했습니다.")
    return catalog_hash.read_text(encoding="utf-8-sig").strip()


def report_compile_errors(log):
    """원본 로그 대신 중복을 제거한 C# 오류 위치와 진단 번호만 표시한다."""
    if not log.is_file():
        return
    pattern = re.compile(r"^((?:Assets|Packages|Library/PackageCache)/[^\r\n:]+\.cs\(\d+,\d+\): )?error (CS\d+):")
    seen = set()
    with log.open(encoding="utf-8", errors="replace") as lines:
        for line in lines:
            match = pattern.match(line.strip())
            if match and match[0] not in seen:
                seen.add(match[0])
                print(match[0].rstrip(":"), file=sys.stderr)


@contextmanager
def build_directory():
    """Windows의 긴 패키지 캐시 경로까지 정리하고 Unity에는 일반 경로를 전달한다."""
    root = Path(tempfile.gettempdir()).resolve()
    parent = str(root)
    if os.name == "nt" and not parent.startswith("\\\\?\\"):
        if parent.startswith("\\\\"):
            parent = "\\\\?\\UNC\\" + parent[2:]
        else:
            parent = "\\\\?\\" + parent
    with tempfile.TemporaryDirectory(prefix="puzzle-mobile-", dir=parent) as folder:
        yield root / Path(folder).name


def build(args, output):
    unity = find_editor(args.platform, args.compile_only or bool(args.pack))
    store = usb_keystore() if args.usb_sign else None
    if store and not sys.stdin.isatty():
        raise ValueError("USB 서명은 비밀번호를 입력할 수 있는 터미널에서 실행하세요.")
    with build_directory() as folder:
        project = folder / "Project"
        snapshot(project, args.env)
        android = args.platform == "Android"
        if args.compile_only:
            method = "MobileBuild.Compile"
            target = project / "Library/MobileScripts"
        else:
            if args.pack:
                method = "MobileBuild.Pack"
                target = folder / "ContentPacks" / args.pack
                target.mkdir(parents=True)
            else:
                method = "MobileBuild.Run"
                target = folder / (f"{PRODUCT}.apk" if android else "Xcode")
            fingerprint = source_hash(project)
            print(f"Unity 입력 SHA-256  {fingerprint}", flush=True)
        log = output / "unity.log"
        print(f"Unity {editor_version()} / {args.platform} / {args.env} / {log}", flush=True)
        command = [
            str(unity), "-batchmode", "-nographics", "-quit", "-projectPath", str(project),
            "-buildTarget", args.platform, "-executeMethod", method,
            "-logFile", str(log)
        ]
        environment = dict(
            os.environ, MOBILE_TARGET=args.platform, MOBILE_APP_ID=args.app_id,
            MOBILE_BUILD_NUMBER=str(args.number), MOBILE_OUTPUT=str(target),
            MOBILE_EDITOR_VERSION=editor_version(), MOBILE_PACK=args.pack or "")
        try:
            subprocess.run(command, check=True, cwd=project, env=environment)
        except subprocess.CalledProcessError:
            report_compile_errors(log)
            raise
        if args.compile_only:
            if not (target / "Assembly-CSharp.dll").is_file():
                raise ValueError("플레이어 C# 컴파일 결과가 없습니다.")
            return
        metadata = {"platform": args.platform, "environment": args.env, "appId": args.app_id, "buildNumber": args.number,
                    "unityVersion": editor_version(), "sourceSha256": fingerprint}
        if args.pack:
            metadata["pack"] = args.pack
            metadata["catalogHash"] = archive_pack(target, output, args)
        elif android:
            if store:
                sign_apk(target, unity, store, args.usb_sign)
            metadata["signing"] = "usb" if store else "debug"
            verify_apk(target)
            shutil.move(target, output / target.name)
        else:
            build_ios(target, output, args)
        (output / "build.json").write_text(json.dumps(metadata, indent=2) + "\n", encoding="utf-8")


def parse_args(argv):
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("platform", choices=MODULES)
    mode = parser.add_mutually_exclusive_group()
    mode.add_argument("--compile-only", action="store_true", help="에디터와 플레이어 C# 컴파일만 확인")
    mode.add_argument("--pack", help="앱 없이 빌드할 Addressables 그룹 이름")
    mode.add_argument("--usb-sign", metavar="ALIAS", help="Windows USB 키스토어에서 지정한 별칭으로 Android APK 서명")
    parser.add_argument("--env", choices=BUILD_ENVIRONMENTS, default="dev",
                        help="앱이 접속할 서비스 환경. dev는 CDN 없이 팩을 앱에 넣고, dev_cdn은 dev 주소로 CDN에서 팩을 받는다")
    parser.add_argument("--number", type=int, default=1, help="두 플랫폼의 정수 빌드 번호")
    parser.add_argument("--app-id", default="com.puzlebattle.game")
    parser.add_argument("--output", type=Path, help="새로 만들 결과 폴더")
    args = parser.parse_args(argv)
    if args.usb_sign is not None and (args.platform != "Android" or not args.usb_sign.strip()):
        parser.error("--usb-sign은 Android APK 빌드에만 사용하며 키 별칭이 필요합니다.")
    if args.pack is not None and not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9_-]{0,79}", args.pack):
        parser.error("팩 이름에는 영문자, 숫자, 밑줄, 하이픈만 사용할 수 있습니다.")
    if not 1 <= args.number <= 2100000000:
        parser.error("빌드 번호는 1~2100000000 범위여야 합니다.")
    if not re.fullmatch(r"[A-Za-z][A-Za-z0-9]*(?:\.[A-Za-z][A-Za-z0-9]*)+", args.app_id):
        parser.error("앱 식별자는 점으로 구분하고 각 부분은 영문자로 시작해야 합니다.")
    return args


def main():
    args = parse_args(sys.argv[1:])
    if args.output:
        output = args.output.resolve()
        output.mkdir(parents=True, exist_ok=False)
    else:
        # cdn 폴더와 나란히 저장소 루트의 build 폴더에 실행별 결과 폴더를 만든다.
        builds = ROOT.parent / "build"
        builds.mkdir(exist_ok=True)
        output = Path(tempfile.mkdtemp(prefix=f"{args.platform}-{args.env}-{args.number}-", dir=builds))
    print(f"결과 및 로그 폴더 {output}", flush=True)
    build(args, output)
    action = "C# 컴파일 확인" if args.compile_only else "빌드"
    print(f"{args.platform} {action} 완료  {output}")


if __name__ == "__main__":
    try:
        main()
    except (OSError, ValueError, subprocess.CalledProcessError, zipfile.BadZipFile) as error:
        sys.exit(f"빌드 실패  {error}")
