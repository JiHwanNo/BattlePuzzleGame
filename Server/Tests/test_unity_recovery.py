"""같은 임시 서버에서 Unity 프로세스 두 번을 실행해 응답 유실과 다른 UID의 요청 격리를 확인한다."""
from http.client import HTTPConnection
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import subprocess
from threading import Thread
import unittest
import uuid

if __package__:
    from . import test_local
else:
    import test_local


@unittest.skipUnless(os.environ.get("PUZZLE_TEST_UNITY_PROJECT") and os.environ.get("PUZZLE_TEST_UNITY_EDITOR"),
                     "검사용 Unity 사본과 에디터가 필요합니다.")
class RecoveryTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def test_pack_restart(self):
        """첫 실행의 구매 응답을 버리고 다음 실행에서 다른 UID에 먼저 접속한다."""
        project = Path(os.environ["PUZZLE_TEST_UNITY_PROJECT"]).resolve(strict=True)
        client = test_local.SERVER.parent / "Client"
        self.assertFalse(project.samefile(client), "원본 대신 별도 Unity 사본을 사용하세요.")
        harness = "PendingActionPlayRegression.cs"
        self.assertEqual((project / "Assets" / harness).read_bytes(),
                         (client / "Tests/Editor" / harness).read_bytes())
        for name in ("ServerProgress.cs", "PendingActionStore.cs", "IdentityLayer.cs"):
            path = Path("Assets/02_Scripts/Manager/UserData") / name
            self.assertEqual((project / path).read_bytes(), (client / path).read_bytes())

        api = test_local.LocalApiTests()
        self.addCleanup(api.doCleanups)
        api.replay_environment = {"EnableDevUid": "true"}
        api.setUp()
        uid = "resume-" + uuid.uuid4().hex
        # 승인 이력에는 중복 요청이 없다. 실제로 보낸 본문과 순서는 별도 루프백 포트에서 관찰한다.
        actions = {}

        class Observer(BaseHTTPRequestHandler):
            def log_message(self, *args):
                pass

            def forward(self):
                body = self.rfile.read(int(self.headers.get("Content-Length", 0)))
                account = self.headers["X-Dev-UID"]
                if self.path == "/user/actions":
                    actions.setdefault(account, []).append(body)
                connection = HTTPConnection("127.0.0.1", api.port, timeout=8)
                try:
                    connection.request(self.command, self.path, body or None,
                                       {"X-Dev-UID": account, "Content-Type": "application/json"})
                    response = connection.getresponse()
                    data = response.read()
                    self.send_response(response.status)
                    self.send_header("Content-Type", "application/json")
                    self.send_header("Content-Length", str(len(data)))
                    self.end_headers()
                    self.wfile.write(data)
                finally:
                    connection.close()

            do_GET = do_POST = forward

        proxy = ThreadingHTTPServer(("127.0.0.1", 0), Observer)
        self.addCleanup(proxy.server_close)
        Thread(target=proxy.serve_forever, daemon=True).start()
        self.addCleanup(proxy.shutdown)
        env = dict(os.environ, PUZZLE_RECOVERY_UID=uid, PUZZLE_RECOVERY_SERVER=f"http://127.0.0.1:{proxy.server_port}",
                   PUZZLE_RECOVERY_VERSION=test_local.data_version())
        for phase in ("send", "recover"):
            env["PUZZLE_RECOVERY_PHASE"] = phase
            log = project.parent / f"{uid}-{phase}.log"
            args = [os.environ["PUZZLE_TEST_UNITY_EDITOR"], "-batchmode", "-nographics", "-projectPath",
                    str(project), "-logFile", str(log), "-executeMethod", "PendingActionPlayRegression.Run"]
            result = subprocess.run(args, env=env, timeout=420, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))
            self.assertEqual(result.returncode, 0, str(log))
            contents = log.read_text(encoding="utf-8", errors="replace")
            self.assertTrue("PendingActionPlayRegression OK " + phase in contents, str(log))
            self.assertNotRegex("\n".join(s for s in contents.splitlines() if "Exception:" in s),
                                r"\w+Exception:", str(log))
            expected = ["open", "packBuy"]
            if phase == "recover":
                expected.append("open")
            self.assertEqual([e["kind"] for e in api.get("history", uid)["events"]], expected)
        self.assertEqual([e["kind"] for e in api.get("history", uid + "-other")["events"]], expected)
        for suffix, kinds in {"": ["open", "packBuy", "packBuy", "open"], "-other": expected,
                              "-enter": ["open", "open"], "-retry": ["open", "open"],
                              "-open": ["open"] * 4}.items():
            sent = actions[uid + suffix]
            self.assertEqual([json.loads(body)["kind"] for body in sent], kinds)
            self.assertTrue(all(json.loads(body)["uid"] == uid + suffix for body in sent))
        self.assertEqual(actions[uid][1], actions[uid][2])
        self.assertEqual(actions[uid + "-open"][1], actions[uid + "-open"][2])
        self.assertNotEqual(actions[uid + "-open"][2], actions[uid + "-open"][3])


if __name__ == "__main__":
    unittest.main(verbosity=2)
