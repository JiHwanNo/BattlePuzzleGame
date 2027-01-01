"""기본 프로필과 게스트의 첫 저장을 확인한다. DB 비교에는 일회용 PUZZLE_TEST_POSTGRES를 사용한다."""
import json
import os
import unittest
import uuid

if __package__:
    from . import test_local
else:
    import test_local


class ProfileTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def server(self, **settings):
        api = test_local.LocalApiTests()
        self.addCleanup(api.doCleanups)
        api.replay_environment = dict(EnableDevUid="true", **settings)
        api.setUp()
        return api

    def check_dev_uid(self, api):
        """기본 UID는 첫 조회부터 검사하고 유효한 64자 UID는 헤더와 같은 계정으로 읽는다."""
        for uid in ("qa.player", "a" * 65, "g." + uuid.uuid4().hex):
            self.assertEqual(api.request(dev_uid=uid)[0], 400)
        for uid in (None, "", "qa.player", "한글", "a" * 65, "g." + uuid.uuid4().hex):
            with self.subTest(uid=uid):
                api.write(dict(api.player, uid=uid))
                self.assertEqual(api.request()[0], 503)
                command = dict(uid=uid, kind="open", requestId=uuid.uuid4().hex, revision=0,
                               data=test_local.data_version())
                self.assertEqual(api.request("/user/actions", "POST", command)[0], 503)
        self.assertFalse((api.account_dir() / "progress.json").exists())
        # 기본 개발 UID가 잘못되어도 서버 발급 계정은 별도 폴더와 자격으로 접근한다.
        guest = json.loads(api.request("/auth/guest", "POST")[2])
        headers = {"Authorization": "Bearer " + guest["accessToken"]}
        for bad_uid in ("qa.player", guest["uid"]):
            api.write(dict(api.player, uid=bad_uid))
            self.assertEqual(api.request()[0], 503)
            status, _, body = api.request(headers=headers)
            self.assertEqual(status, 200)
            self.assertEqual(json.loads(body)["uid"], guest["uid"])
        api.write(dict(api.player, uid="A"))
        self.assertEqual(api.get("identity")["uid"], "A")
        uid = "Dev_-" + uuid.uuid4().hex + "9" * 27
        api.player["uid"] = uid
        api.write(api.player)
        self.assertEqual(api.action("open")["user"]["revision"], 1)
        self.assertEqual(api.get("identity", uid)["revision"], 1)

    def test_file_dev_uid(self):
        self.check_dev_uid(self.server())

    @unittest.skipUnless(os.environ.get("PUZZLE_TEST_POSTGRES"), "전용 테스트 DB를 지정해야 합니다.")
    def test_postgres_dev_uid(self):
        self.check_dev_uid(self.server(ProgressStore="Postgres",
                                       ConnectionStrings__Progress=os.environ["PUZZLE_TEST_POSTGRES"]))

    def test_guest_first_open_auth_write_retry(self):
        """인증 목록을 갱신하지 못해도 재시작 후 같은 요청으로 진행 이력만 복구한다."""
        api = self.server()
        guest = json.loads(api.request("/auth/guest", "POST")[2])
        uid = guest["uid"]
        headers = {"Authorization": "Bearer " + guest["accessToken"]}
        command = dict(uid=uid, kind="open", requestId=uuid.uuid4().hex, revision=0,
                       data=test_local.data_version())
        auth = api.root / "App_Data/Auth/accounts.json"
        blocked = auth.with_name("accounts.json.next")
        blocked.mkdir()
        self.assertEqual(api.request("/user/actions", "POST", command, headers=headers)[0], 503)
        saved = api.account_dir(uid) / "progress.json"
        committed = saved.read_bytes()
        self.assertEqual(json.loads(committed)["Revision"], 1)
        self.assertFalse(json.loads(auth.read_bytes())[uid]["HasProgressFile"])
        self.assertEqual(api.request(headers=headers)[0], 503)
        api.stop_server()
        blocked.rmdir()
        api.start_server()
        refresh = dict(refreshToken=guest["refreshToken"])
        restored = json.loads(api.request("/auth/refresh", "POST", refresh)[2])
        headers = {"Authorization": "Bearer " + restored["accessToken"]}
        status, _, body = api.request("/user/actions", "POST", command, headers=headers)
        self.assertEqual(status, 200)
        receipt = json.loads(body)
        self.assertEqual((receipt["lastRequest"], receipt["latestRevision"]), (command["requestId"], 1))
        self.assertEqual(saved.read_bytes(), committed)
        self.assertTrue(json.loads(auth.read_bytes())[uid]["HasProgressFile"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
