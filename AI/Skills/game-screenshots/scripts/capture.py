"""격리된 Unity 사본과 로컬 서버에서 UI 순회 스크립트를 실행한다."""
import argparse
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import tempfile
import time
import urllib.request
import uuid

HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[3]
CLIENT = ROOT / "Client"


@contextmanager
def temporary_project():
    build = (ROOT / "build").resolve()
    build.mkdir(exist_ok=True)
    # Unity 패키지에 260자를 넘는 파일명이 있다. 정리할 때만 Windows 확장 경로를 쓴다.
    prefix = "\\\\?\\"
    with tempfile.TemporaryDirectory(prefix="UiTour-", dir=prefix + str(build)) as folder:
        project = Path(folder.removeprefix(prefix)).resolve()
        if project.parent != build or not project.name.startswith("UiTour-"):
            raise ValueError(project)
        yield project


def prepare(work):
    project = work / "Client"
    for name in ("Assets", "ProjectSettings", "Packages"):
        shutil.copytree(CLIENT / name, project / name)
    # 현재 프로젝트에서 확인한 동일한 Git 패키지를 오프라인에서도 쓸 수 있게 한다.
    packages = project / "Packages"
    lock = json.loads((packages / "packages-lock.json").read_text("utf-8-sig"))
    for name, meta in lock["dependencies"].items():
        if meta["source"] == "git":
            cache = CLIENT / "Library/PackageCache" / (name + "@" + meta["hash"][:12])
            if cache.is_dir() and not (packages / name).exists():
                shutil.copytree(cache, packages / name)
    settings = project / "ProjectSettings/ProjectSettings.asset"
    content = settings.read_text("utf-8-sig")
    settings.write_text(re.sub(r"(?m)^  productName: .*", "  productName: UIReview", content),
                        encoding="utf-8")
    subprocess.run(["dotnet", "build", "Server", "--artifacts-path", work / "artifacts",
                    "-p:NuGetAudit=false"], cwd=ROOT, check=True, timeout=180)


def account(work):
    state = work / uuid.uuid4().hex
    data = state / "Data"
    data.mkdir(parents=True)
    uid = "ui-" + uuid.uuid4().hex
    profile = dict(uid=uid, nickname="숲속탐험가", freeGold=5000, paidGold=0, freeDia=500, paidDia=0)
    (data / "player.json").write_text(json.dumps(profile, ensure_ascii=False), encoding="utf-8")
    return state, uid


def connect(server, url, uid):
    local = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    for _ in range(60):
        if server.poll() is not None:
            raise RuntimeError("서버 시작 실패")
        try:
            with local.open(url + "/user/identity", timeout=2) as response:
                if response.status != 200 or json.load(response).get("uid") != uid:
                    raise RuntimeError("테스트 계정 불일치")
                return
        except OSError:
            time.sleep(.35)
    raise TimeoutError("계정 조회 시간 초과")


def run(work, editor, output):
    state, uid = account(work)
    with socket.socket() as sock:
        sock.bind(("127.0.0.1", 0))
        port = sock.getsockname()[1]
    url = f"http://127.0.0.1:{port}"
    config = Path("Assets/04_Resources/ServiceSettings.asset")
    settings = (CLIENT / config).read_text("utf-8-sig")
    if not all(x in settings for x in ("_environment: 0", "_devUsesCdn: 0",
                                       "ServerBaseUrl: http://localhost:7777")):
        raise RuntimeError("개발 환경의 접속 설정을 먼저 확인하세요")
    project = work / "Client"
    settings = re.sub(r"(?m)^  _testUid:.*$", "  _testUid: ''", settings)
    settings = re.sub(r"(?m)^  _devGuestLogin:.*$", "  _devGuestLogin: 0", settings)
    (project / config).write_text(settings.replace("http://localhost:7777", url), encoding="utf-8")
    # 배치 에디터의 가상 모니터 대신 실제 캡처 대상의 픽셀 크기로 경기 배치를 계산한다.
    hud = Path("Assets/02_Scripts/Battle/BattleHudLayout.cs")
    original = (CLIENT / hud).read_text("utf-8-sig")
    call = "UILayout.TryUpdate(ref _layout, scale)"
    if original.count(call) != 1:
        raise RuntimeError("배틀 화면 크기 계산 확인 필요")
    adapted = original.replace(call, "UILayout.TryUpdate(ref _layout, _camera.pixelRect.size, "
                                "_camera.pixelRect, _camera.pixelRect.size / scale)")
    (project / hud).write_text(adapted, encoding="utf-8-sig")
    # 오버레이가 카메라 캔버스로 바뀌어도 득점·콤보가 같은 화면 좌표에 남아야 한다.
    effects = Path("Assets/02_Scripts/Battle/JellyPopView.cs")
    code = (CLIENT / effects).read_text("utf-8-sig")
    for call in ("rectTransform, screen, null, out _origin", "WorldToScreenPoint(null, _score",
                 "rectTransform, target, null, out _target"):
        if code.count(call) != 1:
            raise RuntimeError("득점 효과의 캔버스 좌표 변환 확인 필요")
        code = code.replace(call, call.replace("null", "_camera"))
    (project / effects).write_text(code, encoding="utf-8-sig")
    for script in HERE.glob("*.cs"):
        shutil.copy2(script, project / "Assets")
    output.mkdir(parents=True, exist_ok=False)
    (work / "capture.txt").write_text(f"{url}\n{output.resolve()}", encoding="utf-8")
    dll = next((work / "artifacts/bin/PuzzleGame.Server").glob("*/PuzzleGame.Server.dll"))
    env = {k: v for k, v in os.environ.items()
           if not k.lower().startswith(("replays3", "aws_", "aspnetcore_", "dotnet_contentroot"))}
    with (output / "server.log").open("wb") as log:
        server = subprocess.Popen(["dotnet", dll, "--LocalPort", str(port), "--contentRoot", state,
                                   "--EnableLocalAccount", "true"],
                                  cwd=state, env=env, stdout=log, stderr=subprocess.STDOUT)
        try:
            connect(server, url, uid)
            print("Local account ready.", output, flush=True)
            subprocess.run([editor, "-batchmode", "-projectPath", project, "-executeMethod",
                            "UiTour.Run", "-logFile", output / "unity.log", "-force-d3d11",
                            "-screen-width", "800", "-screen-height", "1422"],
                           cwd=work, timeout=900, check=True)
            if not (output / "complete.txt").is_file():
                raise RuntimeError("순회 미완료. unity.log 확인")
        finally:
            server.terminate()
            server.wait(timeout=15)


def unity():
    version = (CLIENT / "ProjectSettings/ProjectVersion.txt").read_text().splitlines()[0].split()[-1]
    return Path(os.environ["ProgramFiles"]) / "Unity/Hub/Editor" / version / "Editor/Unity.exe"


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("output", type=Path, help="새 원본 및 로그 폴더")
    parser.add_argument("--editor", type=Path, default=unity())
    args = parser.parse_args()
    with temporary_project() as temp:
        prepare(temp)
        run(temp, args.editor, args.output.resolve())
