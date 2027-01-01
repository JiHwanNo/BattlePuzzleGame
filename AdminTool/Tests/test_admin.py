"""관리자 전용 HTTP 인터페이스를 폐기 가능한 PUZZLE_TEST_POSTGRES에서만 검증한다."""
import http.client
import json
import os
from pathlib import Path
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import unittest
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Server" / "Tests"))
import test_local


@unittest.skipUnless(os.name == "nt", "Windows 실행 명령 검사")
class CommandTests(unittest.TestCase):
    def test_command_options(self):
        # 실행 옵션만 검사한다. 실제 포트와 브라우저는 열지 않는다.
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            script = root / "admin.cmd"
            shutil.copyfile(Path(__file__).resolve().parents[2] / "admin.cmd", script)
            (root / "AdminTool").mkdir()
            (root / "AdminTool" / "Start.ps1").write_text("Write-Output $args[0]", encoding="ascii")
            for args, expected in [((), "Manage"), (("preview",), "Open"), (("stop",), "StopPreview"),
                                   (("preveiw",), None), (("preview", "extra"), None),
                                   (("",), None), (("preview", ""), None)]:
                with self.subTest(args=args):
                    result = subprocess.run(["cmd.exe", "/d", "/c", "admin.cmd", *args], cwd=root,
                                            stdin=subprocess.DEVNULL, capture_output=True, timeout=12)
                    self.assertEqual(result.returncode, 0 if expected else 2)
                    if expected:
                        self.assertEqual(result.stdout.strip(), expected.encode())
                    else:
                        self.assertNotIn(b"Manage", result.stdout)


@unittest.skipUnless(os.environ.get("PUZZLE_TEST_POSTGRES"), "관리자 검사용 DB를 지정하세요.")
class AdminTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def setUp(self):
        self.api = test_local.LocalApiTests()
        self.addCleanup(self.api.doCleanups)
        self.key = secrets.token_urlsafe(32)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            self.port = sock.getsockname()[1]
        self.api.replay_environment = dict(
            ProgressStore="Postgres", ConnectionStrings__Progress=os.environ["PUZZLE_TEST_POSTGRES"],
            Admin__Key=self.key, Admin__Port=str(self.port), Admin__Actor="integration", Admin__Environment="Test",
            EnableDevUid="true")
        if self._testMethodName in ("test_launcher", "test_preview"):
            self.api.replay_environment["Admin__EnableLauncher"] = "true"
        self.api.setUp()
        self.uid = "admin-test-" + uuid.uuid4().hex

    def management(self, path, status=200, data=None, auth=True, **headers):
        connection = http.client.HTTPConnection("127.0.0.1", self.port, timeout=5)
        try:
            if auth:
                headers["Authorization"] = "Bearer " + self.key
            if data is not None:
                headers["Content-Type"] = "application/json"
            connection.request("GET" if data is None else "POST", path,
                               None if data is None else json.dumps(data), headers=headers)
            response = connection.getresponse()
            self.assertEqual(response.status, status, path)
            self.assertEqual(response.getheader("Cache-Control"), "no-store")
            body = response.read()
            self.assertNotIn(self.key.encode(), body)
            if status in (200, 202) and path.startswith("/admin/"):
                return json.loads(body)
            return body
        finally:
            connection.close()

    def row(self, uid):
        result = self.management("/admin/accounts?query=" + uid)
        self.assertEqual(result["environment"], "Test")
        self.assertEqual(result["total"], 1)
        return result["items"][0]

    def deletion(self, row):
        return dict(uid=row["uid"], confirmUid=row["uid"], reason="discard test profile",
                    version=row["version"], revision=row["revision"])

    def test_isolation(self):
        for path in ("/", "/admin.js", "/history.js", "/admin.css"):
            self.assertGreater(len(self.management(path, auth=False)), 100)
        self.assertEqual(self.api.request("/admin/accounts")[0], 404)
        self.assertEqual(self.api.request("/admin/delete", "POST", {})[0], 404)
        self.management("/health", 404)
        self.management("/admin/accounts", 401, auth=False)
        self.management("/admin/accounts", 401, auth=False, Authorization="Bearer invalid")
        self.management("/admin/accounts", 403, Host="other.example")
        self.management("/admin/delete", 403, {}, Origin="https://outside.example")
        self.management("/admin/delete", 401, {}, auth=False)
        self.management("/admin/accounts?limit=2000", 400)
        self.assertEqual(self.management("/admin/accounts?query=%25")["items"], [])
        path = "/admin/accounts/" + self.uid
        self.assertEqual(self.api.request(path)[0], 404)
        self.management(path, 401, auth=False)
        self.management(path, 404)
        self.management(path + "/other", 400)
        for suffix in ("/history", "/receipts/" + uuid.uuid4().hex):
            self.assertEqual(self.api.request(path + suffix)[0], 404)
            self.management(path + suffix, 401, auth=False)
            self.management(path + suffix, 404)
        for suffix in ("/history?limit=51", "/history?beforeRevision=0", "/history?throughRevision=-1",
                       "/history?kind=open%27", "/receipts/invalid", "/receipts/", "/history/more"):
            self.management(path + suffix, 400)

    def test_action_pages(self):
        self.api.player.update(freeGold=2**64-5, paidGold=4, freeDia=2**64-8, paidDia=7)
        self.api.write(self.api.player)
        self.api.action("open", dev_uid=self.uid)
        self.addCleanup(self.discard, self.uid)
        path = "/admin/accounts/" + self.uid + "/history"
        self.api.action("heartbeat", dev_uid=self.uid)
        request = dict(first=1, revision=2, requestId=uuid.uuid4().hex)
        paid = self.api.action("packBuy", dev_uid=self.uid, **request)["user"]
        first = self.management(path + "?limit=2")
        self.assertTrue(first["hasMore"])
        purchase, saved = first["items"]
        self.assertEqual((purchase["revision"], purchase["kind"]), (3, "packBuy"))
        self.assertEqual(purchase["packCount"], 1)
        self.assertEqual(purchase["goldChange"], str(paid["freeGold"] - (2**64-5)))
        self.assertEqual(purchase["gold"], str(paid["freeGold"] + paid["paidGold"]))
        self.assertEqual(purchase["dia"], str(2**64-1))
        self.assertEqual((saved["revision"], saved["kind"], saved["goldChange"]), (2, None, None))
        self.assertEqual(saved["gold"], str(2**64-1))
        self.assertEqual(self.management(path + "?kind=receiptOnly")["items"], [saved])
        self.api.action("packPick", dev_uid=self.uid, first=1)
        self.api.action("packBuy", dev_uid=self.uid, **request)
        before = self.row(self.uid)
        last = self.management(path + "?limit=2&beforeRevision=2")
        self.assertFalse(last["hasMore"])
        self.assertEqual([item["revision"] for item in last["items"]], [1])
        self.assertEqual(self.management(path + "?limit=2&throughRevision=3")["items"], first["items"])
        self.assertEqual(self.management(path + "?kind=packBuy,packSkip")["items"], [purchase])
        self.assertEqual(len(self.management(path + "?kind=packPick")["items"][0]["cards"]), 1)
        self.assertEqual(self.management(path + "?kind=finish")["items"], [])
        lookup = "/admin/accounts/" + self.uid + "/receipts/"
        receipt = self.management(lookup + request["requestId"])
        self.assertEqual(receipt, self.management(lookup + str(uuid.UUID(request["requestId"]))))
        self.assertEqual(receipt["latestRevision"], 4)
        self.assertEqual(receipt["item"], purchase)
        previous = self.management(lookup + saved["requestId"])
        self.assertEqual(previous["latestRevision"], 4)
        self.assertEqual(previous["item"], saved)
        self.assertEqual(set(purchase), {"revision", "kind", "requestId", "utc", "goldChange", "gold", "freeGold",
                                         "paidGold", "dia", "lives", "pendingPuzzleGold", "puzzleGold", "rewards",
                                         "season", "cards", "packCount"})
        self.assertEqual(self.row(self.uid), before)

    def discard(self, uid):
        self.management("/admin/delete", 202, self.deletion(self.row(uid)))

    def test_receipt_scope(self):
        other = self.uid + "-b"
        key = uuid.uuid4().hex
        for uid in (self.uid, other):
            self.api.action("open", dev_uid=uid)
            self.addCleanup(self.discard, uid)
        self.api.action("heartbeat", dev_uid=self.uid, requestId=key)
        path = "/admin/accounts/" + other + "/receipts/" + key
        self.management(path, 404)
        self.api.action("packBuy", dev_uid=other, first=1, requestId=key)
        self.assertEqual(self.management(path)["item"]["kind"], "packBuy")
        self.assertIsNone(self.management(path.replace(other, self.uid))["item"]["kind"])

    def test_summary(self):
        self.api.player.update(freeGold=0, paidGold=0, freeDia=2**64-10, paidDia=9)
        self.api.write(self.api.player)
        self.api.action("open", dev_uid=self.uid)
        path = "/admin/accounts/" + self.uid
        try:
            self.check_summary(path)
        finally:
            self.management("/admin/delete", 202, self.deletion(self.row(self.uid)))
        self.management(path, 404)

    def check_summary(self, path):
        self.management(path[:-1], 404)
        before = self.row(self.uid)
        compact = self.management("/admin/accounts?compact=1&query=" + self.uid)
        self.assertEqual(compact["items"], [{key: before[key] for key in ("uid", "nickname", "deleting", "active")}])
        result = self.management(path)
        self.assertEqual(set(result), {"uid", "nickname", "kind", "version", "revision", "active",
                                      "deleting", "apple", "google", "serverUtc", "progress"})
        for field in set(result) & set(before):
            self.assertEqual(result[field], before[field])
        progress = result["progress"]
        self.assertEqual(progress, dict(gold="0", freeGold="0", paidGold="0", dia=str(2**64-1),
                                        freeDia=str(2**64-10), paidDia="9", lives="5", capacity=5,
                                        nextLifeAtUtc=0, pendingPuzzleGold="0", stage=before["stage"],
                                        lastKind="open", lastSeen=before["lastSeen"]))
        self.assertGreaterEqual(result["serverUtc"], progress["lastSeen"])
        self.assertEqual(self.management(path)["progress"], progress)
        self.assertEqual(self.row(self.uid), before)
        self.assertEqual(len(self.api.get("history", self.uid)["events"]), 1)

    def test_summary_recharge(self):
        self.api.player["uid"] = self.uid
        self.api.write(self.api.player)
        now = self.api.get("identity")["serverUtc"]
        self.api.action("open", legacyFullAt=now + 2400)
        row = self.row(self.uid)
        try:
            progress = self.management("/admin/accounts/" + self.uid)["progress"]
            identity = self.api.get("identity")
            self.assertEqual(progress["lives"], str(identity["lives"]))
            self.assertEqual(progress["nextLifeAtUtc"], identity["nextLifeAtUtc"])
            self.assertEqual(progress["nextLifeAtUtc"], now + 600)
        finally:
            self.management("/admin/delete", 202, self.deletion(row))

    def test_delete_guest(self):
        status, _, data = self.api.request("/auth/guest", "POST", {})
        self.assertEqual(status, 200)
        guest = json.loads(data)
        uid = guest["uid"]
        row = self.row(uid)
        self.assertEqual(row["kind"], "guest")
        self.assertEqual(row["revision"], 0)
        self.assertIsNone(self.management("/admin/accounts/" + uid)["progress"])
        self.assertEqual(self.management("/admin/accounts/" + uid + "/history")["items"], [])
        incomplete = self.deletion(row)
        del incomplete["revision"]
        self.management("/admin/delete", 400, incomplete)
        self.assertEqual(set(row), {"uid", "nickname", "kind", "version", "revision", "active", "deleting",
                                    "lastSeen", "stage", "gold", "dia", "apple", "google"})
        headers = {"Authorization": "Bearer " + guest["accessToken"]}
        command = dict(uid=uid, requestId=uuid.uuid4().hex, kind="open", data=test_local.data_version(), revision=0)
        self.assertEqual(self.api.request("/user/actions", "POST", command, headers=headers)[0], 200)
        self.management("/admin/delete", 409, self.deletion(row))
        body = self.deletion(self.row(uid))
        self.management("/admin/delete", 400, dict(body, confirmUid=self.uid))
        self.management("/admin/delete", 400, dict(body, reason="  "))
        self.management("/admin/delete", 400, dict(body, reason="🧪"))
        self.assertEqual(self.row(uid)["version"], body["version"])
        self.management("/admin/delete", 409, dict(body, version=body["version"]+1))
        self.assertEqual(self.api.request(headers=headers)[0], 200)
        self.assertTrue(self.management("/admin/delete", 202, body)["ok"])
        self.assertEqual(self.api.request(headers=headers)[0], 401)
        self.assertEqual(self.management("/admin/accounts?query=" + uid)["total"], 0)
        self.management("/admin/delete", 404, body)
        audit = self.management("/admin/audit")["items"]
        self.assertEqual(audit[0]["actor"], "integration")
        self.assertEqual(audit[0]["reason"], body["reason"])
        self.assertNotIn(uid, json.dumps(audit))
        self.api.stop_server()
        self.api.start_server()
        self.assertEqual(self.api.request("/auth/refresh", "POST", {"refreshToken": guest["refreshToken"]})[0], 401)
        self.assertEqual(self.management("/admin/accounts?query=" + uid)["total"], 0)

    def test_reset_dev(self):
        request_id = uuid.uuid4().hex
        self.api.player.update(freeGold=2**64-5, paidGold=4)
        self.api.write(self.api.player)
        self.api.action("open", dev_uid=self.uid, requestId=request_id)
        row = self.row(self.uid)
        self.assertEqual(row["gold"], str(2**64-1))
        progress = self.management("/admin/accounts/" + self.uid)["progress"]
        self.assertEqual((progress["gold"], progress["freeGold"], progress["paidGold"]),
                         (str(2**64-1), str(2**64-5), "4"))
        self.assertEqual(row["kind"], "dev")
        body = self.deletion(row)
        self.management("/admin/delete", 202, body)
        lookup = "/admin/accounts/" + self.uid + "/receipts/" + request_id
        old_lookup = lookup + "?version=" + str(row["version"])
        self.management(old_lookup, 409)
        self.assertEqual(self.api.get("identity", self.uid)["revision"], 0)
        self.api.action("open", dev_uid=self.uid, requestId=request_id)
        self.management(old_lookup, 409)
        self.assertEqual(self.management(lookup)["item"]["revision"], 1)
        self.management("/admin/delete", 409, body)
        self.assertNotEqual(self.row(self.uid)["version"], row["version"])
        self.management("/admin/accounts/" + self.uid + "/history?version=" + str(row["version"]), 409)
        self.assertEqual(len(self.api.get("history", self.uid)["events"]), 1)
        self.discard(self.uid)

    def launcher_session(self, process):
        deadline = time.monotonic() + 12
        while time.monotonic() < deadline and process.poll() is None:
            try:
                pipe = open(r"\\.\pipe\BattlePuzzle.Admin." + str(self.port), "r+b", buffering=0)
                break
            except OSError:
                time.sleep(.1)
        else:
            self.fail("관리자 실행 명령 대기 실패")
        with pipe:
            pipe.write(b"\x01")
            code = pipe.read(32).hex().upper()
        self.assertEqual(len(code), 64)
        once = dict(auth=False, Authorization="Bearer " + code)
        self.management("/admin/accounts", 401, **once)
        result = self.management("/admin/launch", data={}, **once)
        self.management("/admin/launch", 401, {}, **once)
        session = dict(auth=False, Authorization="Bearer " + result["token"])
        self.management("/admin/launch", 401, {}, **session)
        return session

    @unittest.skipUnless(os.name == "nt", "Windows 관리자 바로 실행 검사")
    def test_launcher(self):
        self.api.action("open", dev_uid=self.uid)
        path = "/admin/accounts/" + self.uid
        self.assertNotIn(b"data-preview", self.management("/", auth=False))
        session = self.launcher_session(self.api.process)
        account = self.management(path, **session)
        self.assertIs(account["active"], False)
        body = self.deletion(account)
        self.management("/admin/delete", 400, dict(body, confirmUid="wrong"), **session)
        self.management("/admin/logout", 204, {}, **session)
        self.management(path, 401, **session)
        self.management("/admin/delete", 401, body, **session)
        self.assertEqual(self.management(path)["version"], account["version"])
        second = self.launcher_session(self.api.process)
        self.management("/admin/delete", 202, body, **second)
        self.assertEqual(self.api.request("/health")[0], 200)

    @unittest.skipUnless(os.name == "nt", "Windows 실행 명령 검사")
    def test_preview(self):
        self.api.action("open", dev_uid=self.uid)
        self.addCleanup(self.discard, self.uid)
        normal = self.port
        manager = self.launcher_session(self.api.process)
        self.addCleanup(setattr, self, "port", normal)
        with socket.socket() as sock:
            sock.bind(("127.0.0.1", 0))
            self.port = sock.getsockname()[1]
        settings = dict(self.api.replay_environment, Admin__Port=str(self.port))
        del settings["Admin__Key"]
        settings["ConnectionStrings__Progress"] += ";Options=-c default_transaction_read_only=on"
        env = test_local.server_environment(self.api.root, **settings)
        process = subprocess.Popen(["dotnet", str(test_local.DLL), "--admin-preview"],
                                   cwd=self.api.root, env=env, stdout=subprocess.DEVNULL)
        try:
            session = self.launcher_session(process)
            self.assertIn(b"data-preview", self.management("/", auth=False))
            self.management("/admin/accounts", 401)
            self.management("/admin/accounts", 401, **manager)
            path = "/admin/accounts/" + self.uid
            account = self.management(path, **session)
            self.assertIsNone(account["active"])
            self.assertEqual(self.management(path + "/history", **session)["items"][0]["kind"], "open")
            self.management("/admin/delete", 403, self.deletion(account), **session)
            self.management("/user/identity", 404, **session)
            self.assertEqual(self.api.request("/health")[0], 200)
            with open(r"\\.\pipe\BattlePuzzle.Admin." + str(self.port), "r+b", buffering=0) as pipe:
                pipe.write(b"\x00")
            self.assertEqual(process.wait(timeout=8), 0)
            self.port = normal
            self.management(path, 401, **session)
            self.management(path, 200, **manager)
        finally:
            if process.poll() is None:
                process.terminate()
                process.wait(timeout=8)


if __name__ == "__main__":
    unittest.main(verbosity=2)
