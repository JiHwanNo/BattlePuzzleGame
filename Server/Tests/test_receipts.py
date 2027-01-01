"""승인한 HTTP 행동의 재전송 검사. PUZZLE_TEST_POSTGRES는 일회용 테스트 DB에만 지정한다."""

from concurrent.futures import ThreadPoolExecutor
import json
import os
from threading import Barrier
import time
import unittest
import uuid

if __package__:
    from . import test_local
else:
    import test_local


class ReceiptTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        test_local.LocalApiTests.setUpClass()

    def setUp(self):
        # 기존 HTTP 도우미가 테스트마다 별도 포트와 임시 App_Data를 만든다.
        self.api = test_local.LocalApiTests()
        self.addCleanup(self.api.doCleanups)
        self.api.replay_environment = {"EnableDevUid": "true"}
        connection = os.environ.get("PUZZLE_TEST_POSTGRES")
        if connection:
            self.api.replay_environment.update(ProgressStore="Postgres", ConnectionStrings__Progress=connection)
        self.api.setUp()
        self.uid = "receipt-" + uuid.uuid4().hex
        self.api.player["uid"] = self.uid
        self.api.write(self.api.player)
        self.version = test_local.data_version()

    def command(self, kind, revision, **args):
        command = dict(uid=self.uid, kind=kind, requestId=uuid.uuid4().hex, revision=revision, data=self.version)
        command.update(args)
        return command

    def post(self, command, expected=200):
        uid = command["uid"]
        status, _, body = self.api.request("/user/actions", "POST", command,
                                           dev_uid=None if uid == self.uid else uid)
        self.assertEqual(status, expected, command["kind"])
        return json.loads(body) if status == 200 else None

    def replay(self, command, original, latest):
        """승인 시점의 응답을 그대로 돌려주고 최신 변경 번호만 별도로 알린다."""
        self.assertEqual(self.post(command), dict(original, latestRevision=latest))

    def test_pack_replay_after_restart(self):
        """과거 결제와 카드 선택을 다시 보내도 비용·카드·이력이 복제되지 않는다."""
        opened = self.command("open", 0)
        initial = self.post(opened)
        cards = self.api.get("cards")["inventory"]["Cards"]
        purchase = self.command("packBuy", 1, first=1)
        paid = self.post(purchase)
        self.assertEqual(paid["user"]["freeGold"], initial["user"]["freeGold"] - 15)
        self.assertEqual(paid["pack"], dict(Total=1, Choice=-1, Revealed=[], Won=[]))
        self.replay(purchase, paid, 2)
        self.post(dict(purchase, first=5), 409)
        pick = self.command("packPick", 2, first=2)
        picked = self.post(pick)
        self.assertEqual(picked["pack"]["Won"], [picked["pack"]["Revealed"][2]])
        self.post(self.command("packDone", 3, second=1))
        self.replay(purchase, paid, 4)
        self.replay(pick, picked, 4)
        inventory = self.api.get("cards")
        history = self.api.get("history")
        self.assertEqual(len(inventory["inventory"]["Cards"]), len(cards) + 1)
        self.assertEqual([event["kind"] for event in history["events"]], ["open", "packBuy", "packPick", "packDone"])

        self.api.stop_server()
        self.api.start_server()
        self.replay(opened, initial, 4)
        self.replay(purchase, paid, 4)
        self.replay(pick, picked, 4)
        # 이미 확정한 행동은 클라이언트의 게임 데이터 버전이 달라져도 조회할 수 있다.
        self.replay(dict(purchase, data="old-version"), paid, 4)
        for changed in (dict(first=5), dict(kind="motion"), dict(revision=4),
                        dict(kind="motion", revision=4, option=True), dict(defenseSeconds=1)):
            with self.subTest(changed=changed):
                self.post(dict(purchase, **changed), 409)
        self.post(dict(pick, first=3), 409)
        self.assertEqual(self.api.get("cards"), inventory)
        self.assertEqual(self.api.get("history"), history)
        self.assertEqual(self.api.get("identity")["freeGold"], paid["user"]["freeGold"])
        self.assertIsNone(self.post(self.command("lobby", 4))["pack"])
        self.replay(purchase, paid, 5)

    def test_finish_recovery_before_open(self):
        """완주 응답을 받기 전 앱이 종료돼도 같은 요청부터 복구하고 다음 접속에서 한 번만 정산한다."""
        self.post(self.command("open", 0))
        entered = self.post(self.command("enter", 1))
        gold = entered["user"]["freeGold"]
        record = self.api.played("recover-" + uuid.uuid4().hex)
        if os.environ.get("PUZZLE_TEST_POSTGRES"):
            # DB는 HTTP로만 접근하므로 실제 경기 시간을 기다린다.
            time.sleep(record["timeLimit"])
        else:
            self.api.shift_clock(RoundStart=record["timeLimit"])

        saved = json.dumps(self.command("finish", 2, replay=json.dumps(record)))
        # 서버 승인까지 확인하되 첫 응답 본문은 복구에 사용하지 않는다.
        self.assertEqual(self.api.request("/user/actions", "POST", json.loads(saved))[0], 200)
        self.api.stop_server()
        self.api.start_server()
        identity = self.api.get("identity")
        self.assertEqual(identity.get("localStore"), "db" if os.environ.get("PUZZLE_TEST_POSTGRES") else None)
        self.assertEqual((identity["uid"], identity["revision"], identity["freeGold"]), (self.uid, 3, gold))
        finish = json.loads(saved)
        recovered = self.post(finish)
        self.assertEqual(recovered["lastRequest"], finish["requestId"])
        self.assertEqual(recovered["user"]["revision"], 3)
        self.assertEqual((recovered["pendingPuzzleGold"], recovered["puzzleGold"]), (test_local.FIRST_GOLD, 0))

        reconnect = self.command("open", recovered["user"]["revision"])
        settled = self.post(reconnect)
        self.assertEqual((settled["pendingPuzzleGold"], settled["puzzleGold"]), (0, test_local.FIRST_GOLD))
        self.replay(finish, recovered, 4)
        self.replay(reconnect, settled, 4)
        again = self.post(self.command("open", 4))
        self.assertEqual((again["pendingPuzzleGold"], again["puzzleGold"]), (0, 0))
        self.assertEqual(again["user"]["freeGold"], gold + test_local.FIRST_GOLD)
        events = self.api.get("history")["events"]
        self.assertEqual([e["kind"] for e in events], ["open", "enter", "finish", "open", "open"])
        self.assertEqual(events[2]["recordId"], record["recordId"])

    def test_same_id_independent_accounts(self):
        """다른 UID의 같은 요청 ID는 별개다. 골드 지급과 차감은 각 계정에 한 번씩만 적용한다."""
        other = "receipt-" + uuid.uuid4().hex
        opened = self.command("open", 0)
        first = self.post(opened)
        second = self.post(dict(opened, uid=other))
        self.assertEqual(second["user"]["uid"], other)
        day = (first["user"]["serverUtc"] + 9 * 3600) // 86400
        gift = self.command("shop", 1, first=0, second=day)
        granted = self.post(gift)
        purchase = dict(gift, uid=other, kind="packBuy", first=1, second=0)
        paid = self.post(purchase)
        self.assertEqual(granted["user"]["freeGold"], first["user"]["freeGold"] + 30)
        self.assertEqual(paid["user"]["freeGold"], second["user"]["freeGold"] - 15)
        self.post(self.command("motion", 2, option=True))
        self.replay(gift, granted, 3)
        self.replay(purchase, paid, 2)
        self.post(dict(gift, option=True), 409)
        self.assertEqual(self.api.get("identity")["freeGold"], granted["user"]["freeGold"])
        self.assertEqual(self.api.get("identity", other)["freeGold"], paid["user"]["freeGold"])
        self.assertEqual([event["kind"] for event in self.api.get("history")["events"]], ["open", "shop", "motion"])
        self.assertEqual([event["kind"] for event in self.api.get("history", other)["events"]], ["open", "packBuy"])

    def test_concurrent_purchase(self):
        """동시에 도착한 같은 요청은 같은 영수증을 받고 실제 결제는 한 건만 기록한다."""
        self.api.player.update(freeGold=2**64 - 5, paidGold=4)
        self.api.write(self.api.player)
        opened = self.post(self.command("open", 0))
        purchase = self.command("packBuy", 1, first=5)
        barrier = Barrier(4, timeout=5)

        def buy():
            barrier.wait()
            return self.post(purchase)

        with ThreadPoolExecutor(4) as pool:
            pending = [pool.submit(buy) for _ in range(barrier.parties)]
            results = [future.result() for future in pending]
        for result in results:
            self.assertEqual(result.get("latestRevision", 2), 2)
            self.assertEqual(dict(result, latestRevision=2), dict(results[0], latestRevision=2))
            self.assertEqual(result["user"]["revision"], 2)
            self.assertEqual(result["lastRequest"], purchase["requestId"])
        self.assertGreaterEqual(sum("latestRevision" in result for result in results), 3)
        self.replay(purchase, results[0], 2)
        self.assertEqual(opened["user"]["freeGold"], 2**64 - 5)
        self.assertEqual(self.api.get("identity")["freeGold"], 2**64 - 5 - 75)
        self.assertEqual([event["kind"] for event in self.api.get("history")["events"]], ["open", "packBuy"])

    def test_only_committed_changes_reserve_ids(self):
        """조회성 접속 확인과 거절된 구매는 영수증이나 거래 이력을 만들지 않는다."""
        self.post(self.command("open", 0))
        check = self.command("heartbeat", 1, allowUnchanged=True)
        self.assertEqual(self.post(check)["user"]["revision"], 1)
        purchase = self.command("packBuy", 1, first=1, requestId=check["requestId"])
        self.post(dict(purchase, first=2), 422)
        self.assertEqual(self.api.get("identity")["revision"], 1)
        paid = self.post(purchase)
        self.post(check, 409)
        self.replay(purchase, paid, 2)
        self.assertEqual([event["kind"] for event in self.api.get("history")["events"]], ["open", "packBuy"])


if __name__ == "__main__":
    unittest.main(verbosity=2)
