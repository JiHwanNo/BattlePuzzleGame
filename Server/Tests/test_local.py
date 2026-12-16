"""임시 계정과 별도 포트로 로컬 HTTP 서버를 검사한다."""
import http.client
import json
from pathlib import Path
import socket
import subprocess
import tempfile
import time
import unittest


SERVER = Path(__file__).resolve().parents[1]
DLL = SERVER / "bin/Debug/net10.0/PuzzleGame.Server.dll"


class LocalApiTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        subprocess.run(["dotnet", "build", "PuzzleGame.Server.csproj", "--nologo",
                        "-p:NuGetAudit=false"], cwd=SERVER, check=True)
        work = tempfile.TemporaryDirectory()
        cls.addClassCleanup(work.cleanup)
        root = Path(work.name)
        cls.profile = root / "Data/player.json"
        cls.profile.parent.mkdir()
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            cls.port = listener.getsockname()[1]
        cls.process = subprocess.Popen(
            ["dotnet", str(DLL), "--LocalPort", str(cls.port)], cwd=root,
            stdout=subprocess.DEVNULL)
        cls.addClassCleanup(cls.stop_server)
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            if cls.process.poll() is not None:
                raise RuntimeError("테스트 서버가 시작 중 종료됐습니다.")
            try:
                if cls.request("/health")[0] == 200:
                    return
            except OSError:
                pass
            time.sleep(0.1)
        raise TimeoutError("서버 시작 시간 초과")

    @classmethod
    def stop_server(cls):
        if cls.process.poll() is None:
            cls.process.terminate()
            cls.process.wait(timeout=10)

    @classmethod
    def request(cls, path="/user/identity", method="GET"):
        connection = http.client.HTTPConnection("127.0.0.1", cls.port, timeout=3)
        try:
            connection.request(method, path)
            response = connection.getresponse()
            return response.status, response.headers, response.read()
        finally:
            connection.close()

    def setUp(self):
        self.player = dict(uid="test-001", nickname="테스터", freeCoin=123,
                           paidCoin=4, freeDia=56, paidDia=7)
        self.write(self.player)

    def write(self, player):
        self.profile.write_text(json.dumps(player), encoding="utf-8")

    def test_default_profile(self):
        sample = (SERVER / "Data/player.json").read_bytes()
        self.profile.write_bytes(sample)
        status, _, body = self.request()
        self.assertEqual(status, 200)
        profile = json.loads(body)
        self.assertEqual(set(profile), set(self.player))
        self.assertEqual(profile, json.loads(sample))

    def test_response_and_refresh(self):
        for nickname in ("테스터", "변경한 이름"):
            self.player["nickname"] = nickname
            self.write(self.player)
            status, headers, body = self.request()
            self.assertEqual(status, 200)
            self.assertEqual(headers.get_content_type(), "application/json")
            self.assertEqual(headers["Cache-Control"], "no-store")
            self.assertEqual(json.loads(body), self.player)

    def test_invalid_data_and_recovery(self):
        self.assertEqual(self.request()[0], 200)
        for bad in (dict(self.player, uid=" "), dict(self.player, freeDia=-1),
                    dict(self.player, freeCoin=2**31), {"uid": "test"}, None):
            self.write(bad)
            self.assertEqual(self.request()[0], 503)
        self.profile.write_text("{", encoding="utf-8")
        self.assertEqual(self.request()[0], 503)
        self.profile.rename(self.profile.with_suffix(".missing"))
        self.assertEqual(self.request()[0], 503)
        self.write(self.player)
        self.assertEqual(self.request()[0], 200)

    def test_read_only(self):
        self.assertEqual(self.request(method="POST")[0], 405)
        self.assertEqual(self.request("/Data/player.json")[0], 404)
        self.assertEqual(self.request("/auth/login", "POST")[0], 404)


if __name__ == "__main__":
    unittest.main(verbosity=2)
