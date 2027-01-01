"""파일 계정 이전 검사는 PUZZLE_TEST_MIGRATION으로 지정한 새 일회용 DB에서만 한 번 실행한다."""

import hashlib
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
import uuid

if __package__:
    from . import test_local
    from .replay_bucket import ReplayBucket
else:
    import test_local
    from replay_bucket import ReplayBucket


@unittest.skipUnless(os.environ.get("PUZZLE_TEST_MIGRATION"), "이전 전용 빈 DB가 필요합니다.")
class MigrationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def setUp(self):
        self.bucket = ReplayBucket()
        self.addCleanup(self.bucket.close)
        self.api = test_local.LocalApiTests()
        self.api.replay_environment = dict(self.bucket.environment, EnableDevUid="true")
        self.api.setUp()
        self.source = self.api.root
        destination = tempfile.TemporaryDirectory()
        self.addCleanup(destination.cleanup)
        # Windows에서는 대상 폴더를 쓰는 서버 프로세스를 먼저 종료한다.
        self.addCleanup(self.api.doCleanups)
        self.target = Path(destination.name)
        self.database = dict(ProgressStore="Postgres", ConnectionStrings__Progress=os.environ["PUZZLE_TEST_MIGRATION"])

    def auth(self, kind, **args):
        status, _, body = self.api.request("/auth/" + kind, "POST", args)
        self.assertEqual(status, 200)
        return json.loads(body)

    def migrate(self, *, apply=False, success=True):
        args = ["dotnet", str(test_local.DLL), "--import-accounts", str(self.source)]
        if apply:
            args.append("--apply")
        result = subprocess.run(args, cwd=self.target, env=test_local.server_environment(self.target, **self.database),
                                stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=90)
        self.assertFalse(any(value.encode() in result.stdout for value in self.private))
        self.assertEqual(result.returncode == 0, success, "계정 이전 명령의 종료 코드가 예상과 다릅니다.")

    def source_hashes(self):
        return {file.relative_to(self.source): hashlib.sha256(file.read_bytes()).digest()
                for file in self.source.rglob("*") if file.is_file()}

    def test_migration(self):
        """누락과 중간 오류는 롤백하고 검증·적용 후 원본과 각 UID의 복귀, 거래, 게시 결과를 확인한다."""
        api = self.api
        guest = self.auth("guest")
        unopened = self.auth("guest")
        guest_header = {"Authorization": "Bearer " + guest["accessToken"]}
        command = dict(uid=guest["uid"], revision=0, requestId=uuid.uuid4().hex, kind="open",
                       data=test_local.data_version())
        self.assertEqual(api.request("/user/actions", "POST", command, headers=guest_header)[0], 200)
        api.action("open")
        api.action("enter")
        api.shift_clock(RoundStart=60)
        self.bucket.deny = True
        finish = dict(requestId=uuid.uuid4().hex, revision=2, replay=json.dumps(api.solo("publish-after-import")))
        api.action("finish", 503, **finish)
        self.bucket.deny = False
        self.assertFalse(self.bucket.objects)
        root = api.account_dir()
        self.assertTrue(json.loads((root / "progress.json").read_bytes())["PendingReplays"])
        snapshot = api.get("snapshot")
        dev = "Migration-Dev"
        opened = dict(requestId=uuid.uuid4().hex, revision=0, dev_uid=dev)
        original = api.action("open", **opened)
        for revision in range(1, 256):
            api.action("motion", dev_uid=dev, revision=revision, option=bool(revision % 2))
        purchase = dict(requestId=uuid.uuid4().hex, revision=256, dev_uid=dev, first=1)
        paid = api.action("packBuy", **purchase)
        history = api.get("history", dev)
        self.assertEqual(len(history["events"]), 257)
        api.stop_server()
        auth = root / "Auth/accounts.json"
        entries = json.loads(auth.read_bytes())
        self.private = [self.database["ConnectionStrings__Progress"], guest["uid"], guest["refreshToken"],
                        entries[guest["uid"]]["RefreshHash"]]
        # 버전 1은 전장 크기를 기록하지 않고 100열 기준으로 카드 위치를 저장했다.
        legacy_uid = "Migration-Legacy"
        legacy_path = api.account_dir(legacy_uid) / "progress.json"
        legacy_path.parent.mkdir()
        card = dict(UnitKey="Rabbit", Cell=405, RemainingHealth=1)
        board = dict(Version=1, Stage=1, Cards=[card])
        legacy = dict(Uid=legacy_uid, Revision=1, Board=board)
        for cards in ([dict(card, Cell=99999)], [card, dict(card)]):
            with self.subTest(invalid_legacy_cards=cards):
                damaged = dict(legacy, Board=dict(board, Cards=cards))
                legacy_path.write_text(json.dumps(damaged), encoding="utf-8")
                self.migrate(apply=True, success=False)
        legacy_path.write_text(json.dumps(legacy), encoding="utf-8")
        before = self.source_hashes()
        dev_root = api.account_dir(dev)
        page = next((dev_root / "History").glob("*.json"))
        receipt = next((dev_root / "Receipts").glob("*/*.json"))
        for path in (auth, api.account_dir(guest["uid"]) / "progress.json", page, api.part_path("Inventory", dev)):
            with self.subTest(missing=path.name):
                saved = path.read_bytes()
                path.unlink()
                try:
                    self.migrate(apply=True, success=False)
                finally:
                    path.write_bytes(saved)
        saved = receipt.read_bytes()
        damaged = json.loads(saved)
        damaged["Response"]["user"]["uid"] = guest["uid"]
        receipt.write_text(json.dumps(damaged), encoding="utf-8")
        self.migrate(apply=True, success=False)
        receipt.write_bytes(saved)

        # 실패·건식 검증이 어느 행이라도 남겼다면 다음 실행에서 빈 DB 검사를 통과하지 못한다.
        self.migrate()
        self.migrate(apply=True)
        self.migrate(apply=True, success=False)
        self.assertEqual(before, self.source_hashes())
        self.assertFalse(self.bucket.objects)
        api.root = self.target
        api.profile = api.root / "Data/player.json"
        api.profile.parent.mkdir(exist_ok=True)
        api.write(api.player)
        api.replay_environment.update(self.database)
        api.start_server()
        self.assertEqual(api.get("snapshot"), snapshot)
        restored = api.get("snapshot", legacy_uid)
        self.assertEqual(restored["revision"], 1)
        self.assertEqual(restored["defense"]["Version"], 3)
        self.assertEqual(restored["inventory"]["Cards"][0]["Cell"], 4 * snapshot["defense"]["BoardWidth"] + 5)
        api.action("finish", **finish)
        api.action("finish", **finish)
        self.assertEqual(self.bucket.puts, 1)
        self.assertEqual(api.action("open", **opened), dict(original, latestRevision=257))
        self.assertEqual(api.action("packBuy", **purchase), paid)
        self.assertEqual(api.get("history", dev), history)
        self.assertEqual(api.request(headers=guest_header)[0], 401)
        for session, revision in ((guest, 1), (unopened, 0)):
            restored = self.auth("refresh", refreshToken=session["refreshToken"])
            self.assertEqual(restored["uid"], session["uid"])
            headers = {"Authorization": "Bearer " + restored["accessToken"]}
            status, _, body = api.request(headers=headers)
            self.assertEqual(status, 200)
            self.assertEqual(json.loads(body)["revision"], revision)


if __name__ == "__main__":
    unittest.main()
