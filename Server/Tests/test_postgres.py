"""일회용 PostgreSQL과 파일 저장을 비교한다. 게임 DB에 실제 테스트 행을 생성한다."""
import json
import os
import unittest
import uuid

if __package__:
    from . import test_local
else:
    import test_local


@unittest.skipUnless(os.environ.get("PUZZLE_TEST_POSTGRES"), "전용 테스트 DB를 지정해야 합니다.")
class StorageTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def server(self, uid, database):
        api = test_local.LocalApiTests()
        self.addCleanup(api.doCleanups)
        if database:
            api.replay_environment = dict(ProgressStore="Postgres",
                                          ConnectionStrings__Progress=os.environ["PUZZLE_TEST_POSTGRES"])
        api.setUp()
        api.player["uid"] = uid
        api.write(api.player)
        return api

    def test_storage_parity(self):
        """동일 계정에 같은 순서로 행동한 뒤 재시작해도 잔액, 카드 배치, 거래 이력이 일치한다."""
        uid = "parity-" + uuid.uuid4().hex
        files = self.server(uid, False)
        database = self.server(uid, True)
        # 임의로 뽑는 초기 카드가 달라지지 않도록 두 서버에 동일한 합성 저장본을 넣는다.
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1) for _ in range(2)], HasWaveProgress=True)
        for kind, args in (("open", dict(legacyBoard=json.dumps(board))), ("place", dict(first=0, second=86)),
                           ("motion", dict(option=False)), ("packBuy", dict(first=1))):
            key = uuid.uuid4().hex
            expected = files.action(kind, requestId=key, **args)
            actual = database.action(kind, requestId=key, **args)
            for field in ("uid", "freeGold", "paidGold", "freeDia", "paidDia", "revision", "lives"):
                self.assertEqual(actual["user"][field], expected["user"][field])
            self.assertEqual(actual["pack"], expected["pack"])
            self.assertEqual(database.get("snapshot"), files.get("snapshot"))
        for api in (files, database):
            api.stop_server()
            api.start_server()
            self.assertEqual(api.action("open")["pack"]["Total"], 1)
            self.assertEqual(api.get("cards")["inventory"]["Cards"][0]["Cell"], 86)
        self.assertEqual(database.get("snapshot"), files.get("snapshot"))
        self.assertFalse((database.account_dir() / "progress.json").exists())
        for query in ("history", "history?offset=1&limit=2", "history?offset=99"):
            a, b = files.get(query), database.get(query)
            for result in (a, b):
                for event in result["events"]:
                    del event["utc"]
            self.assertEqual(a, b)

    def test_legacy_auth_requires_import(self):
        """진행 없는 계정도 구형 DB 인증 파일을 무시한 채 새 게스트로 시작하지 않는다."""
        api = self.server("legacy-" + uuid.uuid4().hex, True)
        api.stop_server()
        auth = api.root / "App_Data/Postgres/Auth/accounts.json"
        auth.parent.mkdir(parents=True)
        uid = "g." + uuid.uuid4().hex
        original = json.dumps({uid: {"Uid": uid, "RefreshHash": "A" * 64}})
        auth.write_text(original, encoding="utf-8")
        with self.assertRaises(RuntimeError):
            api.start_server()
        self.assertEqual(auth.read_text(encoding="utf-8"), original)
        auth.rename(auth.with_suffix(".backup"))
        api.start_server()
        self.assertEqual(api.request("/health")[0], 200)

    def test_guest_recovery(self):
        """DB 저장용 게스트는 인증 파일 없이 다시 접속하고 탈퇴 후 갱신할 수 없다."""
        api = self.server("guest-test-" + uuid.uuid4().hex, True)

        def post(path, data, token=None, expected=200):
            headers = {"Authorization": "Bearer " + token} if token else {}
            status, _, body = api.request(path, "POST", data, headers=headers)
            self.assertEqual(status, expected)
            return json.loads(body) if expected == 200 and body else None

        account = post("/auth/guest", {})
        uid = account["uid"]
        command = dict(uid=uid, revision=0, requestId=uuid.uuid4().hex, kind="open", data=test_local.data_version())
        receipt = post("/user/actions", command, account["accessToken"])
        self.assertFalse((api.root / "App_Data/Postgres/Auth/accounts.json").exists())
        self.assertFalse((api.root / "App_Data/Auth/accounts.json").exists())
        api.stop_server()
        api.start_server()
        refresh = dict(refreshToken=account["refreshToken"])
        restored = post("/auth/refresh", refresh)
        self.assertEqual(restored["uid"], uid)
        self.assertEqual(post("/user/actions", command, restored["accessToken"]), dict(receipt, latestRevision=1))
        post("/auth/delete", {}, restored["accessToken"])
        api.stop_server()
        api.start_server()
        post("/auth/refresh", refresh, expected=401)


if __name__ == "__main__":
    unittest.main(verbosity=2)
