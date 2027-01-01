"""관리자 전용 HTTP 인터페이스를 폐기 가능한 PUZZLE_TEST_POSTGRES에서만 검증한다."""
import http.client
import json
import os
from pathlib import Path
import secrets
import socket
import sys
import unittest
import uuid

sys.path.insert(0, str(Path(__file__).resolve().parents[2] / "Server" / "Tests"))
import test_local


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
        for path in ("/", "/admin.js", "/admin.css"):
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

    def test_delete_guest(self):
        status, _, data = self.api.request("/auth/guest", "POST", {})
        self.assertEqual(status, 200)
        guest = json.loads(data)
        uid = guest["uid"]
        row = self.row(uid)
        self.assertEqual(row["kind"], "guest")
        self.assertEqual(row["revision"], 0)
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
        self.api.player.update(freeGold=2**64-5, paidGold=4)
        self.api.write(self.api.player)
        self.api.action("open", dev_uid=self.uid)
        row = self.row(self.uid)
        self.assertEqual(row["gold"], str(2**64-1))
        self.assertEqual(row["kind"], "dev")
        body = self.deletion(row)
        self.management("/admin/delete", 202, body)
        self.assertEqual(self.api.get("identity", self.uid)["revision"], 0)
        self.api.action("open", dev_uid=self.uid)
        self.management("/admin/delete", 409, body)
        self.assertNotEqual(self.row(self.uid)["version"], row["version"])
        self.assertEqual(len(self.api.get("history", self.uid)["events"]), 1)


if __name__ == "__main__":
    unittest.main(verbosity=2)
