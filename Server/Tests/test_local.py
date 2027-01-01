"""임시 계정과 별도 포트로 로컬 HTTP 서버를 검사한다."""
from xml.etree import ElementTree
from concurrent.futures import ThreadPoolExecutor
import hashlib
import http.client
import json
import os
from pathlib import Path
import re
import shutil
import socket
import subprocess
import tempfile
import time
import unittest
from unittest.mock import patch
import uuid


SERVER = Path(__file__).resolve().parents[1]
CONFIGURATION = "Release" if os.environ.get("PUZZLE_TEST_CONFIGURATION") == "Release" else "Debug"
DLL = SERVER / "bin" / CONFIGURATION / "net10.0/PuzzleGame.Server.dll"

DATA = SERVER.parent / "Client/Assets/04_Resources/GameData"
ROUND_REWARD = ElementTree.parse(DATA / "SpendingCosts.xml").find("PuzzleReward")
FIRST_GOLD = int(ROUND_REWARD.get("firstGold"))
RETRY_GOLD = int(ROUND_REWARD.get("retryGold"))


def data_version(root=DATA, *, version=5):
    """로비 판정 버전과 XML을 함께 대조한다. 최초 앱은 버전 접두사가 없다."""
    joined = f"LobbyStageRules/{version}\0" if version else ""
    for name in ("BattleScoreRules", "LobbyStageRules", "LobbyUnitCatalog", "SpendingCosts"):
        text = (root / f"{name}.xml").read_bytes().decode("utf-8-sig").replace("\r\n", "\n")
        joined += f"{name}\n{text}\0"
    return hashlib.sha256(joined.encode("utf-8")).hexdigest()


def server_environment(root, **settings):
    """테스트 서버와 이전 도구에 임시 루트와 이 검사가 지정한 게임 설정만 전달한다."""
    environment = {}
    for key, value in os.environ.items():
        # Windows 환경 이름은 대문자로 읽힌다. .NET의 호스트 설정과 연결 문자열 별칭도 제외한다.
        name = key.lower().replace("__", ":")
        if (name.startswith(("aspnetcore_", "aws_", "puzzle_test_")) or name.endswith("connstr_progress")
                or name.removeprefix("dotnet_").split(":")[0] in {
                    "contentroot", "kestrel", "urls", "progressstore", "connectionstrings",
                    "admin", "auth", "replays3", "enablelocalaccount", "enabledevuid"}):
            continue
        environment[key] = value
    environment.update(ASPNETCORE_CONTENTROOT=str(root), ReplayS3__Bucket="", EnableLocalAccount="true")
    environment.update(settings)
    return environment


class LocalApiTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        subprocess.run(["dotnet", "build", "PuzzleGame.Server.csproj", "--nologo", "-c", CONFIGURATION,
                        "-p:NuGetAudit=false"], cwd=SERVER, check=True)

    def setUp(self):
        self.work = tempfile.TemporaryDirectory()
        self.addCleanup(self.work.cleanup)
        self.root = Path(self.work.name)
        self.profile = self.root / "Data/player.json"
        self.profile.parent.mkdir()
        self.player = dict(uid="test-001", nickname="테스터", freeGold=123,
                           paidGold=4, freeDia=56, paidDia=7)
        self.write(self.player)
        self.start_server()

    def start_server(self, dll=DLL, *, enable_dev_uid=False):
        root = self.root
        with socket.socket() as listener:
            listener.bind(("127.0.0.1", 0))
            self.port = listener.getsockname()[1]
        environment = server_environment(root, **getattr(self, "replay_environment", {}))
        if enable_dev_uid:
            environment["EnableDevUid"] = "true"
        self.process = subprocess.Popen(
            ["dotnet", str(dll), "--LocalPort", str(self.port)], cwd=root,
            stdout=subprocess.DEVNULL, env=environment)
        self.addCleanup(self.stop_server)
        deadline = time.monotonic() + 15
        while time.monotonic() < deadline:
            if self.process.poll() is not None:
                raise RuntimeError("테스트 서버가 시작 중 종료됐습니다.")
            try:
                if self.request("/health")[0] == 200:
                    return
            except OSError:
                pass
            time.sleep(0.1)
        raise TimeoutError("서버 시작 시간 초과")

    def stop_server(self):
        if self.process.poll() is None:
            self.process.terminate()
            self.process.wait(timeout=10)

    def request(self, path="/user/identity", method="GET", data=None, *, dev_uid=None, headers=None):
        connection = http.client.HTTPConnection("127.0.0.1", self.port, timeout=3)
        try:
            fields = {"Content-Type": "application/json", **(headers or {})}
            if dev_uid is not None:
                fields["X-Dev-UID"] = dev_uid
            connection.request(method, path, json.dumps(data) if data else None, fields)
            response = connection.getresponse()
            return response.status, response.headers, response.read()
        finally:
            connection.close()

    def write(self, player):
        self.profile.write_text(json.dumps(player), encoding="utf-8")

    def test_parent_environment_isolation(self):
        """부모의 별도 서버 경로, DB 연결과 개발 설정이 임시 계정에 영향을 주지 않는다."""
        self.stop_server()
        sentinel = self.root / "other-server"
        sentinel.mkdir()
        with patch.dict(os.environ, ASPNETCORE_CONTENTROOT=str(sentinel), DOTNET_CONTENTROOT=str(sentinel),
                        CUSTOMCONNSTR_Progress="invalid", PROGRESSSTORE="Postgres", ENABLEDEVUID="true",
                        ADMIN__PORT="invalid", REPLAYS3__BUCKET="unused", REPLAYS3__USBMODE="invalid"):
            self.start_server()
        self.assertEqual(self.request(dev_uid="disabled")[0], 403)
        self.action("open")
        self.assertTrue((self.root / "App_Data/progress.json").is_file())
        self.assertEqual(list(sentinel.iterdir()), [])

    def test_guest_session(self):
        """세션이 필요한 실행에서 게스트가 기기 자격으로 복귀하고 탈퇴하면 접근할 수 없다."""
        self.stop_server()
        self.replay_environment = {"EnableLocalAccount": "false"}
        self.start_server(enable_dev_uid=True)

        def auth(kind, data=None, headers=None, expected=200):
            status, response, body = self.request("/auth/" + kind, "POST", data or {}, headers=headers)
            self.assertEqual(status, expected, kind)
            self.assertEqual(response["Cache-Control"], "no-store")
            return json.loads(body) if status == 200 else None

        def bearer(account):
            return {"Authorization": "Bearer " + account["accessToken"]}

        self.assertEqual(self.request()[0], 401)
        first = auth("guest")
        second = auth("guest")
        uid = first["uid"]
        self.assertNotEqual(uid, second["uid"])
        self.assertEqual(self.request(dev_uid=uid)[0], 400)
        self.assertEqual(self.request(dev_uid="dev1", headers=bearer(first))[0], 403)
        auth("logout", headers=bearer(first), expected=409)
        auth("start", {"provider": "facebook", "link": True}, bearer(first), 503)
        command = dict(uid=uid, revision=0, requestId=uuid.uuid4().hex, kind="open", data=data_version())
        for session, args, expected in [(second, {}, 400), (first, {"legacyBoard": "{}"}, 400), (first, {}, 200)]:
            status, _, _ = self.request("/user/actions", "POST", dict(command, **args), headers=bearer(session))
            self.assertEqual(status, expected)
        self.assertEqual(json.loads(self.request(headers=bearer(second))[2])["revision"], 0)
        raw = (self.root / "App_Data/Auth/accounts.json").read_text()
        for key in ("refreshToken", "accessToken"):
            self.assertNotIn(first[key], raw)
        self.stop_server()
        self.start_server()
        self.assertEqual(self.request(headers=bearer(first))[0], 401)
        refresh = dict(refreshToken=first["refreshToken"])
        auth("refresh", {"refreshToken": first["accessToken"]}, expected=401)
        restored = auth("refresh", refresh)
        self.assertEqual(restored["uid"], uid)
        self.assertEqual(json.loads(self.request(headers=bearer(restored))[2])["revision"], 1)
        # 최초 open이 끝난 계정은 진행 폴더 전체가 사라져도 신규 계정으로 초기화하지 않는다.
        self.stop_server()
        saved = self.account_dir(uid)
        backup = self.root / "saved-guest"
        saved.rename(backup)
        self.start_server()
        restored = auth("refresh", refresh)
        self.assertEqual(self.request(headers=bearer(restored))[0], 503)
        self.assertEqual(self.request("/user/actions", "POST", command, headers=bearer(restored))[0], 503)
        self.assertFalse(saved.exists())
        backup.rename(saved)
        self.assertEqual(json.loads(self.request(headers=bearer(restored))[2])["revision"], 1)
        auth("delete", headers=bearer(restored))
        self.assertEqual(self.request(headers=bearer(restored))[0], 401)
        auth("refresh", refresh, expected=401)
        self.stop_server()
        self.start_server()
        self.assertFalse(self.account_dir(uid).exists())
        auth("refresh", refresh, expected=401)
        self.assertEqual(auth("refresh", dict(refreshToken=second["refreshToken"]))["uid"], second["uid"])

    def test_guest_removal_without_bucket(self):
        """탈퇴 당시 연결되지 않은 게시 대상은 버킷 재연결까지 보관한다."""
        from replay_bucket import ReplayBucket
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        guest = json.loads(self.request("/auth/guest", "POST")[2])
        uid = guest["uid"]
        self.stop_server()
        path = self.root / "App_Data/Auth/accounts.json"
        accounts = json.loads(path.read_bytes())
        accounts[uid].update(Buckets=["test-replays"], Deleting=True, RefreshHash=None)
        path.write_text(json.dumps(accounts))
        for mode in ("ThreeMatch", "TapMatch", "Link"):
            bucket.objects[f"replays/v1/{mode}/{hashlib.sha256(uid.encode()).hexdigest()}.json"] = b"owned"
        bucket.objects["replays/v1/Link/other.json"] = b"other"
        self.start_server()
        self.stop_server()
        self.assertIn(uid, json.loads(path.read_bytes()))
        self.replay_environment = bucket.environment
        self.start_server()
        deadline = time.monotonic() + 5
        while uid in json.loads(path.read_bytes()) and time.monotonic() < deadline:
            time.sleep(0.05)
        self.assertNotIn(uid, json.loads(path.read_bytes()))
        self.assertEqual(bucket.objects, {"replays/v1/Link/other.json": b"other"})

    def test_default_profile(self):
        sample = (SERVER / "Data/player.json").read_bytes()
        self.profile.write_bytes(sample)
        status, _, body = self.request()
        self.assertEqual(status, 200)
        profile = json.loads(body)
        self.assertEqual(set(profile), set(self.player) | {"lives", "serverUtc", "revision", "nextLifeAtUtc", "fullAtUtc"})
        self.assertEqual({k: profile[k] for k in self.player}, json.loads(sample))
        self.assertEqual([profile[k] for k in ("freeGold", "paidGold", "freeDia", "paidDia")], [0] * 4)
        self.player = json.loads(sample)
        self.action("open")
        inventory = self.get("cards")["inventory"]
        self.assertEqual(len(inventory["Cards"]), 3)
        self.assertEqual(inventory["CardPoints"], [])
        self.assertEqual([inventory[k] for k in ("AllCardPoint", "Potions", "Potions30", "Potions50", "Potions100")], [0] * 5)
        self.assertEqual(profile["lives"], 5)

    def test_response_and_refresh(self):
        for nickname in ("테스터", "변경한 이름"):
            self.player["nickname"] = nickname
            self.write(self.player)
            status, headers, body = self.request()
            self.assertEqual(status, 200)
            self.assertEqual(headers.get_content_type(), "application/json")
            self.assertEqual(headers["Cache-Control"], "no-store")
            self.assertEqual({k: json.loads(body)[k] for k in self.player}, self.player)

    def test_invalid_data_and_recovery(self):
        self.assertEqual(self.request()[0], 200)
        for bad in (dict(self.player, uid=" "), dict(self.player, freeDia=-1),
                    dict(self.player, freeGold=2**64), dict(self.player, freeGold=2**64 - 1),
                    dict(self.player, freeDia=2**64 - 1), {"uid": "test"}, None):
            self.write(bad)
            self.assertEqual(self.request()[0], 503)
        self.profile.write_text("{", encoding="utf-8")
        self.assertEqual(self.request()[0], 503)
        self.profile.rename(self.profile.with_suffix(".missing"))
        self.assertEqual(self.request()[0], 503)
        self.write(self.player)
        self.assertEqual(self.request()[0], 200)

    def get(self, name, dev_uid=None):
        status, _, body = self.request("/user/" + name, dev_uid=dev_uid)
        self.assertEqual(status, 200)
        return json.loads(body)

    def action(self, kind, expected=200, *, dev_uid=None, **args):
        cmd = dict(uid=dev_uid or self.player["uid"], requestId=uuid.uuid4().hex,
                   revision=self.get("identity", dev_uid)["revision"], kind=kind,
                   data=data_version(getattr(self, "rules_root", DATA)))
        cmd.update(args)
        status, _, body = self.request("/user/actions", "POST", cmd, dev_uid=dev_uid)
        self.assertEqual(status, expected, kind)
        return json.loads(body) if status == 200 else None

    def account_dir(self, dev_uid=None):
        root = self.root / "App_Data"
        if dev_uid is None or dev_uid == self.player["uid"]:
            return root
        return root / "Accounts" / dev_uid.encode("ascii").hex().upper()

    def part_path(self, name, dev_uid=None):
        directory = self.account_dir(dev_uid)
        index = json.loads((directory / "progress.json").read_bytes())
        return directory / f"{name.lower()}.{index[name]['Slot']}.json"

    def part(self, name, dev_uid=None):
        return json.loads(self.part_path(name, dev_uid).read_bytes())

    def write_part(self, name, data, dev_uid=None):
        """검사할 필드만 바꾸고 저장 영역의 내용 검사는 통과하도록 맞춘다."""
        path = self.account_dir(dev_uid) / "progress.json"
        index = json.loads(path.read_bytes())
        raw = json.dumps(data).encode()
        self.part_path(name, dev_uid).write_bytes(raw)
        index[name]["Digest"] = hashlib.sha256(raw).hexdigest().upper()
        path.write_text(json.dumps(index))

    def legacy_account(self):
        """구형 서버와 같은 통합 저장본을 구성해 시각·전투 상태 이관을 검사한다."""
        data = json.loads((self.root / "App_Data/progress.json").read_bytes())
        if "Format" not in data:
            return data
        user = self.part("User")
        inventory = self.part("Inventory")
        board = self.part("Defense")["Board"]
        board.update(self.get("cards")["inventory"], Gold=user.pop("Gold"))
        data.update(user, Board=board, Pack=inventory["Pack"], Seed=inventory["Seed"], Events=self.part("Recent"))
        for key in ("Format", "User", "Inventory", "Defense", "Recent"):
            del data[key]
        return data

    def test_independent_save_areas(self):
        # 파일 번호와 수정 시각을 함께 검사해 같은 내용을 다시 쓰는 경우도 잡는다.
        def files():
            return {name: (self.part_path(name), self.part_path(name).stat().st_mtime_ns)
                    for name in ("User", "Inventory", "Defense")}

        def change(kind, *expected, **args):
            before = files()
            self.action(kind, **args)
            after = files()
            self.assertEqual({key for key in after if before[key] != after[key]}, set(expected), kind)

        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1) for _ in range(3)],
                     HasWaveProgress=True, AllCardPoint=30, Started=True, Result=2, Spawned=1)
        self.action("open", legacyBoard=json.dumps(board))
        ids = [card["Id"] for card in self.part("Inventory")["Cards"]]
        self.assertEqual(len(set(ids)), 3)
        self.assertNotIn("Cell", self.part("Inventory")["Cards"][0])
        self.assertFalse({"Cards", "Gold", "Potions", "CardPoints"} & self.part("Defense")["Board"].keys())
        change("heartbeat")
        change("motion", "User", option=True)
        change("place", "Defense", first=1, second=85)
        change("move", "Defense", first=85, second=86)
        change("heartbeat", "Defense", defenseSeconds=1)
        change("salvage", "Inventory", first=0)
        change("upgrade", "Inventory", first=0, second=0, option=True)
        change("upgrade", "Inventory", "Defense", first=0, second=2, option=True)
        change("draw", "Inventory", "User")
        self.stop_server()
        self.start_server()
        self.assertEqual(self.part("Inventory")["Cards"][0]["Id"], ids[1])
        self.assertEqual(self.part("Defense")["States"][0]["Id"], ids[1])
        card = self.get("snapshot")["inventory"]["Cards"][0]
        self.assertEqual((card["Cell"], card["AttackGrowth"], card["HealthGrowth"]), (86, 1, 1))
        change("salvage", "Inventory", "Defense", first=0, option=True)
        self.assertEqual(self.part("Defense")["States"], [])

    def test_missing_manifest_blocks_recreation(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        backup = path.with_suffix(".saved")
        path.rename(backup)
        files = {p: p.read_bytes() for p in path.parent.glob("*.json")}
        self.assertEqual(self.request()[0], 503)
        cmd = dict(uid=self.player["uid"], kind="open", revision=0, requestId=uuid.uuid4().hex, data=data_version())
        self.assertEqual(self.request("/user/actions", "POST", cmd)[0], 503)
        self.assertEqual(files, {p: p.read_bytes() for p in path.parent.glob("*.json")})
        backup.rename(path)
        self.assertEqual(self.get("snapshot")["revision"], 1)

    def test_damaged_receipts(self):
        """손상된 과거·현재 영수증으로 다른 요청을 승인하거나 500을 내지 않는다."""
        request = dict(revision=0, requestId=uuid.uuid4().hex)
        self.action("open", **request)
        self.action("motion", option=True)
        root = self.account_dir()
        archived = root / "Receipts" / request["requestId"][:2] / (request["requestId"] + ".json")
        saved = json.loads(archived.read_bytes())
        for field, value in (("uid", "wrong-user"), ("revision", 2)):
            changed = dict(saved["Response"]["user"], **{field: value})
            archived.write_text(json.dumps(dict(saved, Response=dict(saved["Response"], user=changed))))
            self.action("open", 503, **request)
        archived.write_text(json.dumps(dict(saved, Response={})))
        self.action("open", 503, **request)
        self.assertEqual(self.get("identity")["revision"], 2)
        path = root / "progress.json"
        current = json.loads(path.read_bytes())
        current["Receipt"]["Response"]["lastRequest"] = uuid.uuid4().hex
        path.write_text(json.dumps(current))
        self.assertEqual(self.request()[0], 503)

    def test_first_save_retry_after_interruption(self):
        blocked = self.root / "App_Data/inventory.0.json"
        blocked.mkdir(parents=True)
        self.action("open", 503)
        self.assertTrue((blocked.parent / "user.0.json").exists())
        self.stop_server()
        blocked.rmdir()
        self.start_server()
        self.assertEqual(self.get("identity")["revision"], 0)
        self.assertEqual(self.action("open")["user"]["revision"], 1)
        self.assertEqual(len(self.get("history")["events"]), 1)

    def test_split_failure_and_retry(self):
        self.action("open")
        self.action("place", first=0, second=85)
        before = self.get("snapshot")
        request = dict(requestId=uuid.uuid4().hex, revision=before["revision"], first=0, option=True)
        # 카드와 배치를 모두 쓴 뒤 확정 파일 교체에 실패해도 이전 두 영역을 함께 읽는다.
        blocked = self.root / "App_Data/progress.json.next"
        blocked.mkdir()
        self.action("salvage", 503, **request)
        self.stop_server()
        blocked.rmdir()
        self.start_server()
        self.assertEqual(self.get("snapshot"), before)
        self.action("salvage", **request)
        after = self.get("snapshot")
        self.action("salvage", **request)
        self.assertEqual(self.get("snapshot"), after)
        self.assertEqual(len(after["inventory"]["Cards"]), len(before["inventory"]["Cards"]) - 1)
        self.assertEqual(self.part("Defense")["States"], [])

    def test_split_migration_and_invalid_link(self):
        self.action("open")
        self.action("place", first=0, second=85)
        before = self.get("snapshot")
        path = self.root / "App_Data/progress.json"
        legacy = json.dumps(self.legacy_account()).encode()
        path.write_bytes(legacy)
        self.assertEqual(self.get("snapshot"), before)
        self.assertEqual(path.read_bytes(), legacy)
        blocked = path.with_suffix(".json.next")
        blocked.mkdir()
        self.action("heartbeat", 503)
        self.assertEqual(path.read_bytes(), legacy)
        blocked.rmdir()
        self.action("heartbeat")
        self.assertEqual(path.with_suffix(".json.legacy").read_bytes(), legacy)
        self.assertEqual(self.get("snapshot"), dict(before, revision=before["revision"] + 1))
        self.assertNotIn("Board", json.loads(path.read_bytes()))
        defense = self.part("Defense")
        defense["States"][0]["Id"] = str(uuid.uuid4())
        self.write_part("Defense", defense)
        saved = path.read_bytes()
        self.assertEqual(self.request("/user/snapshot")[0], 503)
        self.action("heartbeat", 503)
        self.assertEqual(path.read_bytes(), saved)

    def test_split_missing_or_damaged_inventory(self):
        self.action("open")
        path = self.part_path("Inventory")
        path.write_bytes(b"{}")
        for _ in range(2):
            self.assertEqual(self.get("identity")["revision"], 1)
            self.assertEqual(self.request("/user/cards")[0], 503)
            self.action("open", 503)
            if path.exists():
                path.rename(path.with_suffix(".missing"))

    def test_shop_rejects_invalid_legacy_layout(self):
        opened = self.action("open")
        day = (opened["user"]["serverUtc"] + 9 * 3600) // 86400
        data = self.legacy_account()
        data["Board"]["Cards"][0]["Cell"] = 99999
        path = self.root / "App_Data/progress.json"
        damaged = json.dumps(data).encode()
        path.write_bytes(damaged)
        self.action("shop", 422, first=0, second=day, revision=opened["user"]["revision"])
        self.assertEqual(path.read_bytes(), damaged)

    def test_currency_uint64_round_trip(self):
        """부호 있는 64비트 범위를 넘는 잔액과 차감 이력을 재시작 후에도 그대로 읽는다."""
        limit = 2**64 - 1
        self.player.update(freeGold=limit - 4, paidGold=4, freeDia=12, paidDia=limit - 12)
        self.write(self.player)
        opened = self.action("open")
        day = (opened["user"]["serverUtc"] + 9 * 3600) // 86400
        self.action("shop", 422, first=0, second=day)
        inventory = self.part("Inventory")
        inventory.update(Potions30=limit - 2, AllCardPoint=limit - 5,
                         CardPoints=[dict(UnitKey="Rabbit", Amount=limit)])
        self.write_part("Inventory", inventory)
        self.assertEqual(self.action("shop", first=1, second=day)["potions30"], limit)
        self.assertEqual(self.action("shop", first=2, second=day)["allCardPoint"], limit)
        self.stop_server()
        self.start_server()
        user = self.get("identity")
        self.assertEqual((user["freeGold"], user["paidGold"]), (limit - 49, 4))
        self.assertEqual((user["freeDia"], user["paidDia"]), (0, limit - 20))
        cards = self.get("snapshot")["inventory"]
        self.assertEqual((cards["Potions30"], cards["AllCardPoint"], cards["CardPoints"][0]["Amount"]),
                         (limit, limit, limit))
        purchases = [e for e in self.get("history")["events"] if e["kind"] == "shop"]
        self.assertEqual([e["goldChange"] for e in purchases], [-45, 0])
        self.assertEqual(purchases[-1]["gold"], limit - 45)

    def test_uint64_pack_cost_and_debit(self):
        """한 팩 가격이 최대치이면 묶음 결제는 차단하고 단품의 전체 차감액은 음수로 기록한다."""
        limit = 2**64 - 1
        app = self.copy_test_app("PackCost")
        self.rules_root = app / "Rules"
        path = self.rules_root / "SpendingCosts.xml"
        table = ElementTree.parse(path)
        table.find("CardDraw").set("gold", str(limit))
        table.write(path, encoding="utf-8")
        self.player.update(freeGold=limit - 4, paidGold=4)
        self.write(self.player)
        self.start_server(app / DLL.name)
        self.action("open")
        self.action("packBuy", 422, first=5)
        paid = self.action("packBuy", first=1)["user"]
        self.assertEqual((paid["freeGold"], paid["paidGold"]), (0, 0))
        self.assertEqual(self.get("history")["events"][-1]["goldChange"], -limit)

    def test_skin_purchase_and_equip(self):
        self.player.update(freeDia=110, paidDia=140)
        self.write(self.player)
        opened = self.action("open")
        self.assertTrue(opened["supportsSkins"])
        self.action("skin", 422, first=-1, second=0, option=True)
        self.action("skin", 422, first=1, second=3, option=True)
        self.action("skin", 422, first=1, second=2, option=False)
        self.action("skin", 422, first=1, second=2, option=True, skinPrice=1)
        self.action("skin", 422, first=1, second=2, option=True)
        self.action("skin", 422, first=1, second=2, option=False, skinPrice=250)
        request = dict(first=1, second=2, option=True, skinPrice=250, revision=opened["user"]["revision"], requestId=uuid.uuid4().hex)
        bought = self.action("skin", **request)
        self.assertEqual((bought["user"]["freeDia"], bought["user"]["paidDia"]), (0, 0))
        self.assertEqual(self.action("skin", **request)["ownedSkins"], bought["ownedSkins"])
        self.action("skin", 409, **dict(request, first=2))
        self.action("skin", 409, **dict(request, option=False))
        self.action("skin", 409, **dict(request, skinPrice=100))
        self.action("skin", 422, first=2, second=2, option=True, skinPrice=150)
        self.stop_server()
        self.start_server()
        self.assertEqual(self.action("skin", **request)["ownedSkins"], 34)
        saved = self.action("open")
        self.assertEqual((saved["blockSkin"], saved["boardSkin"]), (1, 2))
        self.action("skin", first=0, second=0)
        self.action("skin", first=1, second=2)
        self.action("skin", 422, first=1, second=2, option=True)

    def test_shop_daily_and_payment(self):
        self.player.update(freeGold=10, paidGold=50, freeDia=12, paidDia=30)
        self.write(self.player)
        opened = self.action("open")
        day = (opened["user"]["serverUtc"] + 9 * 3600) // 86400
        request = dict(first=0, second=day, revision=opened["user"]["revision"], requestId=uuid.uuid4().hex)
        gift = self.action("shop", **request)
        self.assertEqual(gift["user"]["freeGold"], 40)
        self.assertEqual(self.action("shop", **request)["user"]["freeGold"], 40)
        self.action("shop", 409, **dict(request, first=1))
        self.action("shop", 409, **dict(request, option=True))
        deal = self.action("shop", first=1, second=day)
        self.assertEqual((deal["user"]["freeGold"], deal["user"]["paidGold"]), (0, 45))
        self.assertEqual(deal["potions30"], opened["potions30"] + 2)
        sand = self.action("shop", first=2, second=day)
        self.assertEqual(sand["allCardPoint"], opened["allCardPoint"] + 5)
        self.assertEqual((sand["user"]["freeDia"], sand["user"]["paidDia"]), (0, 22))
        self.stop_server()
        self.start_server()
        restored = self.action("open")
        self.assertEqual((restored["shopDay"], restored["shopMask"]), (day, 7))
        for item in (-1, 0, 1, 2, 5, 8, 12, 17, 18):
            self.action("shop", 422, first=item, second=day)
        self.action("shop", 422, first=0, second=day + 1)
        coins = self.action("shop", first=3, second=day)
        self.assertEqual(coins["user"]["freeGold"], 300)
        for count in (1, 2):
            bundle = self.action("shop", first=7, second=day)
            self.assertEqual(bundle["potions50"], opened["potions50"] + 2 * count)
            self.assertEqual(bundle["user"]["freeGold"], 300 - 110 * count)
        self.shift_clock(ShopDay=1)
        renewed = self.action("shop", first=0, second=day)
        self.assertEqual((renewed["shopMask"], renewed["user"]["freeGold"]), (1, 110))
        self.action("shop", 422, first=0, second=day)
        self.assertEqual(self.action("shop", first=1, second=day)["shopMask"], 3)

    def test_packs_reconnect_and_skip(self):
        self.player.update(freeGold=100, paidGold=125)
        self.write(self.player)
        self.action("open")
        original = self.get("cards")["inventory"]["Cards"]

        for count, free, paid in ((5, 25, 125), (10, 0, 0)):
            request = dict(first=count, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
            receipt = self.action("packBuy", **request)
            self.assertEqual((receipt["user"]["freeGold"], receipt["user"]["paidGold"]), (free, paid))
            self.assertEqual(receipt["pack"], dict(Total=count, Choice=-1, Revealed=[], Won=[]))
            self.assertEqual(self.action("packBuy", **request)["pack"], receipt["pack"])
            self.action("packBuy", 409, **dict(request, first=1))
            self.action("packBuy", 422, first=1)
            self.action("packDone", 422)
            self.assertEqual(self.get("cards")["inventory"]["Cards"], original)
            hidden = self.part("Inventory")["Pack"]["Hidden"]
            self.stop_server()
            self.start_server()
            self.assertEqual(self.action("open")["pack"], receipt["pack"])
            self.action("packPick", 422, first=5)
            pick = self.action("packPick", first=3)["pack"]
            self.assertEqual(pick["Revealed"], hidden)
            self.assertEqual(pick["Won"], [hidden[3]])
            self.action("packPick", 422, first=1, second=0)
            self.assertEqual(self.action("lobby")["pack"], pick)
            next_hand = self.part("Inventory")["Pack"]["Hidden"]
            retry = dict(second=1, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
            result = self.action("packSkip", **retry)["pack"]
            self.assertEqual(result["Revealed"], [])
            cards = result["Won"]
            self.assertEqual(len(cards), count)
            self.assertEqual(cards[0], hidden[3])
            self.assertIn(cards[1], next_hand)
            self.stop_server()
            self.start_server()
            self.assertEqual(self.action("packSkip", **retry)["pack"], result)
            self.assertEqual(self.action("open")["pack"], result)
            self.action("packPick", 422, second=count)
            self.assertIsNone(self.action("packDone", second=count)["pack"])
            original += cards
            self.assertEqual(self.get("snapshot")["inventory"]["Cards"], original)
            event = [e for e in self.get("history")["events"] if e["kind"] == "packSkip"][-1]
            self.assertEqual(event["drawnUnitKeys"], [card["UnitKey"] for card in cards[1:]])

    def test_pack_restore_validates_candidates_without_changing_save(self):
        self.action("open")
        self.action("packBuy", first=5)
        self.action("packPick", first=2)
        path = self.part_path("Inventory")
        original = path.read_bytes()
        for field, value in (("Total", 0), ("Hidden", []), ("Revealed", []),
                             ("Won", None), ("Choice", 5), ("Hidden", None)):
            damaged = json.loads(original)
            damaged["Pack"][field] = value
            self.write_part("Inventory", damaged)
            before = path.read_bytes()
            self.action("open", 422)
            self.assertEqual(before, path.read_bytes())
        for field in ("Hidden", "Revealed", "Won"):
            damaged = json.loads(original)
            damaged["Pack"][field][0]["UnitKey"] = "retired"
            self.write_part("Inventory", damaged)
            before = path.read_bytes()
            self.action("open", 422)
            self.action("lobby", 422)
            self.action("packPick", 422, first=0, second=1)
            self.action("packSkip", 422, second=1)
            self.assertEqual(before, path.read_bytes())
        changed = json.loads(original)
        previous = changed["Pack"]["Hidden"][0].copy()
        changed["Pack"]["Hidden"][0]["Kind"] = -1
        self.write_part("Inventory", changed)
        self.assertEqual(self.action("packPick", first=0, second=1)["pack"]["Won"][-1], previous)

    def test_pack_invalid_and_single(self):
        self.player.update(freeGold=74, paidGold=0)
        self.write(self.player)
        self.action("open")
        before = self.get("snapshot")
        for count in (0, -1, 2, 5, 10, 11, 2147483647):
            self.action("packBuy", 422, first=count)
        self.assertEqual(self.get("snapshot"), before)
        self.action("packBuy", first=1)
        self.action("packSkip", 422)
        request = dict(first=4, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        pack = self.action("packPick", **request)["pack"]
        self.assertEqual(self.action("packPick", **request)["pack"], pack)
        self.action("packPick", 409, **dict(request, first=0))
        self.assertEqual(pack["Won"], [pack["Revealed"][4]])
        self.action("packDone", second=1)
        self.assertEqual(self.get("identity")["freeGold"], 59)

    def test_legacy_single_exit_capacity(self):
        # 구버전 20×10 전장은 출구 한 칸을 제외한 169칸에 253장까지 보유했다.
        cards = [dict(UnitKey="Rabbit", Cell=-1) for _ in range(253)]
        source = dict(Version=3, BoardWidth=20, BoardHeight=10, Cards=cards, HasWaveProgress=True)
        self.action("open", 422, legacyBoard=json.dumps(dict(source, Cards=cards + cards[:1])))
        self.action("open", legacyBoard=json.dumps(source))
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 253)
        self.action("draw", 422)
        self.action("packBuy", 422, first=1)
        self.action("salvage", first=0)
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 252)

    def test_card_capacity_pack_reservation(self):
        # 20×10에서 스폰·출구 각 3열을 빼면 140칸이다. 배치한 장도 210장 한도에 포함한다.
        cards = [dict(UnitKey="Rabbit", Cell=-1) for _ in range(205)]
        self.player.update(freeGold=500)
        self.write(self.player)
        oversized = dict(Cards=cards + cards[:6], HasWaveProgress=True)
        self.action("open", 422, legacyBoard=json.dumps(oversized))
        self.action("open", legacyBoard=json.dumps(dict(Cards=cards, HasWaveProgress=True)))
        self.action("place", first=0, second=85)
        before = self.get("snapshot")
        self.action("packBuy", 422, first=10)
        self.assertEqual(self.get("snapshot"), before)
        self.action("packBuy", first=5)
        self.action("draw", 422)
        self.action("packPick", first=1)
        self.stop_server()
        self.start_server()
        self.action("open")
        self.action("draw", 422)
        self.action("packSkip", second=1)
        self.action("packDone", second=5)
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 210)
        self.action("draw", 422)
        self.action("packBuy", 422, first=1)
        self.assertEqual(self.get("identity")["freeGold"], 425)
        self.action("salvage", first=1)
        self.action("draw")
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 210)

    def start_custom_zones(self):
        """같은 크기의 전장에서 출현·도착 열 수와 인벤토리 비율만 바꾼다."""
        app = self.copy_test_app("Zones")
        self.rules_root = app / "Rules"
        path = self.rules_root / "LobbyStageRules.xml"
        table = ElementTree.parse(path)
        table.find("DefenseBoard").attrib.update(spawnColumns="2", exitColumns="5", inventoryPercent="125")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)

    def test_configurable_zones(self):
        self.action("open")
        self.action("place", first=0, second=96)
        self.action("place", first=1, second=94)
        self.start_custom_zones()
        self.action("open")
        self.assertEqual([card["Cell"] for card in self.get("cards")["inventory"]["Cards"][:2]], [-1, 94])
        self.action("place", 422, first=0, second=81)
        self.action("place", 422, first=0, second=95)
        self.action("place", first=0, second=82)
        self.stop_server()
        self.rules_root = DATA
        self.start_server()
        self.action("open")
        self.assertEqual([card["Cell"] for card in self.get("cards")["inventory"]["Cards"][:2]], [-1, 94])

    def test_custom_inventory_percent(self):
        self.start_custom_zones()
        # (20 - 2 - 5) × 10 × 125% = 162.5장이다.
        cards = [dict(UnitKey="Rabbit", Cell=-1) for _ in range(161)]
        self.action("open", legacyBoard=json.dumps(dict(Cards=cards, HasWaveProgress=True)))
        self.action("draw")
        self.action("draw", 422)
        self.action("packBuy", 422, first=1)
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 162)

    def test_capacity_after_board_shrink(self):
        # 큰 전장에서 이미 구매한 묶음은 기본 전장으로 축소해도 모두 지급한다.
        app = self.copy_test_app("Capacity")
        self.rules_root = app / "Rules"
        path = self.rules_root / "LobbyStageRules.xml"
        table = ElementTree.parse(path)
        table.find("DefenseBoard").attrib.update(width="30", height="15")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        cards = [dict(UnitKey="Rabbit", Cell=-1) for _ in range(535)]
        self.action("open", legacyBoard=json.dumps(dict(Cards=cards, HasWaveProgress=True)))
        self.action("packBuy", first=5)
        self.action("draw", 422)
        self.stop_server()
        self.rules_root = DATA
        self.start_server()
        self.action("open")
        self.action("packSkip")
        self.action("packDone", second=5)
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), 540)
        self.action("draw", 422)
        self.action("packBuy", 422, first=1)

    def test_split_and_restart(self):
        self.action("open", option=True)
        before = self.get("cards")["inventory"]
        self.assertEqual(set(before), {"Cards", "CardPoints", "AllCardPoint", "Potions", "Potions30", "Potions50", "Potions100", "RecoveryVersion"})
        self.assertFalse(set(self.get("progress")["defense"]) & {"Gold", "Cards", "CardPoints", "AllCardPoint", "Potions", "Potions30", "Potions50", "Potions100", "RecoveryVersion"})
        request = dict(requestId=uuid.uuid4().hex, revision=1)
        self.action("draw", **request)
        self.stop_server()
        self.start_server()
        user = self.action("draw", **request)["user"]
        self.assertEqual((user["freeGold"], user["paidGold"]), (108, 4))
        self.assertEqual(len(self.get("cards")["inventory"]["Cards"]), len(before["Cards"]) + 1)
        self.action("draw", 409, revision=1)
        self.action("move", 422, first=-1)
        self.action("place", first=0, second=86)
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["Cell"], 86)
        self.action("heartbeat", defenseSeconds=1)
        self.action("heartbeat", 422, defenseSeconds=60)
        self.action("tick", 422, first=1)
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 1)
        self.assertEqual([event["kind"] for event in self.get("history")["events"]].count("draw"), 1)

    def test_heartbeat_without_changes(self):
        self.action("open")
        action = dict(requestId=uuid.uuid4().hex, revision=1, first=0, second=86)
        self.action("place", **action)
        manifest = self.root / "App_Data/progress.json"
        before = (manifest.stat().st_mtime_ns, manifest.read_bytes())
        check = dict(requestId=uuid.uuid4().hex, revision=2, allowUnchanged=True)
        for _ in range(2):
            receipt = self.action("heartbeat", **check)
            self.assertEqual(receipt["user"]["revision"], 2)
            self.assertEqual(receipt["lastRequest"], check["requestId"])
            self.assertEqual(receipt["rewards"], [])
            self.assertEqual(receipt["puzzleGold"], 0)
        self.assertEqual(before, (manifest.stat().st_mtime_ns, manifest.read_bytes()))
        self.assertEqual(self.action("place", **action)["user"]["revision"], 2)
        timed = self.action("heartbeat", allowUnchanged=True, defenseSeconds=1)
        self.assertEqual(timed["user"]["revision"], 3)
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 1)
        self.action("heartbeat", 409, **check)
        self.assertEqual(self.action("heartbeat")["user"]["revision"], 4)
        self.action("pause")
        self.action("heartbeat", 422, allowUnchanged=True)

    def test_lobby_first_shot_and_cadence(self):
        # 토끼의 기본 공격은 6, 1단계 첫 적의 체력은 11이다. 첫 초에 맞고 두 번째 초에는 이동만 한다.
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        self.action("place", first=0, second=83)
        path = self.root / "App_Data/progress.json"
        data = json.loads(path.read_text())
        data["TickAt"] -= 5
        path.write_text(json.dumps(data))
        for cell in (80, 81):
            self.action("heartbeat", defenseSeconds=1)
            enemy = self.get("progress")["defense"]["Monsters"][0]
            self.assertEqual((enemy["Cell"], enemy["Health"]), (cell, 5))
        self.action("heartbeat", defenseSeconds=1)
        self.assertEqual(self.get("identity")["freeGold"], self.player["freeGold"] + 3)

    def test_same_second_wave_after_restart(self):
        """병아리가 방금 처치한 정찰병과 같은 초에 등장한 다음 웨이브 병사를 두 번 공격한다."""
        app = self.copy_test_app("WaveTargets")
        self.rules_root = app / "Rules"
        path = self.rules_root / "LobbyStageRules.xml"
        table = ElementTree.parse(path)
        table.find("DefenseBoard").set("spawnColumns", "1")
        table.find("Stages/Stage").attrib.update(interval="4", waveSize="2", enemies="Scout Scout Soldier")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        # 위쪽 길을 막아 세 번째 적도 병아리 사거리를 지나게 한다.
        keys = ["ChickEgg", "ArmadilloAmber", "ArmadilloAmber"]
        cards = [dict(UnitKey="Prefab/LobbyRoster/" + key, Cell=-1) for key in keys]
        self.action("open", legacyBoard=json.dumps(dict(Cards=cards, HasWaveProgress=True)))
        for index, cell in enumerate((101, 41, 61)):
            self.action("place", first=index, second=cell)
        self.shift_clock(TickAt=6)
        self.action("heartbeat", defenseSeconds=4)
        waiting = self.get("progress")["defense"]
        self.assertEqual((waiting["Spawned"], waiting["Monsters"][0]["SpawnSecond"]), (3, 4))
        self.stop_server()
        self.start_server(app / DLL.name)
        self.action("heartbeat", defenseSeconds=2)
        self.assertEqual(self.get("progress")["defense"]["HighestClearedStage"], 1)

    def test_lobby_batch_failed_write_and_reload(self):
        self.action("open")
        self.action("place", first=0, second=86)
        path = self.root / "App_Data/progress.json"
        data = json.loads(path.read_text())
        data["TickAt"] -= 10
        path.write_text(json.dumps(data))
        self.action("heartbeat", defenseSeconds=1)
        # 임시 파일 자리에 폴더를 두어 판정 후 저장만 실패시킨다.
        blocked = path.with_suffix(".json.next")
        blocked.mkdir()
        request = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"], defenseSeconds=1)
        self.action("heartbeat", 503, **request)
        blocked.rmdir()
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 1)
        self.action("heartbeat", **request)
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 2)
        # 같은 변경 번호의 파일을 교체한 경우에도 디스크에 남은 진행을 우선한다.
        data = self.part("Defense")
        data["Board"]["IdleWaves"] = 1234
        self.write_part("Defense", data)
        self.assertEqual(self.action("heartbeat", defenseSeconds=1)["idleWaves"], 1234)

    def test_healing_and_reconnect(self):
        # 예전 미배치 체력 0은 부상으로 간주하지 않는다. 정비 중 유령은 피해를 주지 않는다.
        cards = [dict(UnitKey="Rabbit", Cell=83, RemainingHealth=6),
                 dict(UnitKey="Rabbit", Cell=-1, RemainingHealth=0),
                 dict(UnitKey="Trap", Cell=90, RemainingHealth=12)]
        legacy = dict(Version=2, Cards=cards, Started=True, Result=2, Spawned=1,
                      HasWaveProgress=True, Monsters=[dict(Ghost=True, Cell=82)])
        self.assertEqual(self.action("open", legacyBoard=json.dumps(legacy))["potions"], 0)
        inventory = self.part("Inventory")
        inventory["Potions"] = 3
        self.write_part("Inventory", inventory)
        self.action("heartbeat", defenseSeconds=1)
        self.assertEqual(self.get("cards")["inventory"]["Cards"][1]["RemainingHealth"], 12)
        self.action("heal", 422, first=0)
        self.action("heal", 422, first=1)
        self.action("heal", 422, first=2)
        self.action("recall", first=0)
        self.action("place", 422, first=0, second=84)
        self.stop_server()
        self.start_server()
        self.action("open")
        recalled = self.get("cards")["inventory"]["Cards"][0]
        self.assertEqual((recalled["RemainingHealth"], recalled["RecoveryEndUtc"]), (6, 0))
        request = dict(first=0, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        for _ in range(2):
            self.assertEqual(self.action("heal", **request)["potions"], 2)
        self.action("heal", 409, **dict(request, first=1))
        self.assertEqual(self.action("heal", **request)["potions"], 2)
        self.action("heal", 422, first=0)
        # 이전 저장본의 유령이 정비 중에도 원래 자리를 막지 않아야 한다.
        self.action("place", first=0, second=83)
        self.assertEqual(self.action("lobby")["potions"], 2)
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["RemainingHealth"], 12)

    def test_potion_sizes(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        state = self.legacy_account()
        board = state["Board"]
        self.assertEqual(board["Potions"], 0)
        board.update(Potions=3, Potions30=2, Potions50=1, Potions100=1)
        board["Cards"][0].update(UnitKey="Rabbit", Health=0, RemainingHealth=0, RecoveryEndUtc=0, RecoveryMaxHealth=0)
        path.write_text(json.dumps(state))
        self.action("heal", 422, first=0, second=11)
        request = dict(first=0, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        for _ in range(2):
            receipt = self.action("heal", second=10, **request)
            self.assertEqual(receipt["potions"], 2)
            self.assertEqual(receipt["healed"]["remainingHealth"], 10)
            self.assertEqual(receipt["healed"]["recoveryEndUtc"], 0)
            self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["RemainingHealth"], 10)
        self.action("heal", 409, second=30, **request)
        self.action("place", 422, first=0, second=83)
        receipt = self.action("heal", first=0, second=30)
        self.assertEqual(receipt["healed"]["remainingHealth"], 12)
        self.assertEqual(receipt["healed"]["recoveryEndUtc"], 0)
        self.action("place", first=0, second=83)
        self.action("heal", 422, first=0, second=100)
        self.stop_server()
        self.start_server()
        saved = self.get("snapshot")["inventory"]
        self.assertEqual([saved[k] for k in ("Potions", "Potions30", "Potions50", "Potions100")], [2, 1, 1, 1])
        self.assertEqual(saved["Cards"][0]["RemainingHealth"], 12)
        for power in (50, 100):
            state = self.legacy_account()
            state["Board"]["Cards"][0].update(RemainingHealth=1)
            path.write_text(json.dumps(state))
            healed = self.action("heal", first=0, second=power)
            self.assertEqual(healed["healed"]["remainingHealth"], 12)
            self.assertEqual(healed["potions" + str(power)], 0)
            self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["Cell"], 83)

    def test_upgrade_retry_options(self):
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], AllCardPoint=3)
        self.action("open", legacyBoard=json.dumps(board))
        request = dict(first=0, second=2, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        receipt = self.action("upgrade", option=True, **request)
        self.action("upgrade", 409, option=False, **request)
        self.action("upgrade", 409, option=True, **dict(request, second=1))
        self.assertEqual(self.action("upgrade", option=True, **request)["allCardPoint"], receipt["allCardPoint"])
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["HealthGrowth"], 1)

    def test_placed_materials_need_confirmation(self):
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1) for _ in range(3)], HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        for i in range(3):
            self.action("place", first=i, second=83+i)
        self.action("fuse", 422, first=0, second=1)
        self.action("salvage", 422, first=2)
        self.assertEqual([c["Cell"] for c in self.get("cards")["inventory"]["Cards"]], [83, 84, 85])
        request = dict(first=2, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        receipt = self.action("salvage", option=True, **request)
        self.assertEqual(self.action("salvage", option=True, **request)["user"]["revision"], receipt["user"]["revision"])
        self.action("salvage", 409, option=False, **request)
        before = self.get("cards")["inventory"]
        self.assertEqual(before["CardPoints"][0]["Amount"], 1)
        request = dict(first=0, second=1, revision=self.get("identity")["revision"], requestId=uuid.uuid4().hex)
        receipt = self.action("fuse", option=True, **request)
        self.assertEqual(self.action("fuse", option=True, **request)["user"]["revision"], receipt["user"]["revision"])
        self.action("fuse", 409, option=False, **request)
        after = self.get("snapshot")["inventory"]
        self.assertEqual([c["Cell"] for c in after["Cards"]], [-1])
        self.assertEqual(after["CardPoints"], before["CardPoints"])
        self.action("salvage", 422, first=0, option=True)
        self.action("place", first=0, second=83)

    def test_manual_recovery_migration(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["Board"].update(Potions=0, RecoveryVersion=1)
        cards = data["Board"]["Cards"]
        cards[0].update(UnitKey="Rabbit", Health=0, RemainingHealth=0, RecoveryEndUtc=int(time.time()) + 890, RecoveryMaxHealth=12)
        cards[1].update(RemainingHealth=0, RecoveryEndUtc=int(time.time()) - 1)
        path.write_text(json.dumps(data))
        self.action("open")
        snapshot = self.get("snapshot")["inventory"]
        self.assertEqual(snapshot["RecoveryVersion"], 2)
        self.assertEqual(snapshot["Cards"][0]["RemainingHealth"], 6)
        self.assertEqual(snapshot["Cards"][0]["RecoveryEndUtc"], 0)
        self.action("heal", 422, first=0, second=10)
        self.action("place", 422, first=0, second=83)
        self.action("place", first=1, second=83)
        self.action("pause")
        self.shift_clock(AwaySince=86400, LastSeen=86400)
        self.action("resume")
        self.stop_server()
        self.start_server()
        self.action("open")
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["RemainingHealth"], 6)
        self.action("place", 422, first=0, second=83)

    def test_idle_combat_resume_and_challenge(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["TickAt"] -= 60
        data["IdleSince"] = data["LastSeen"] - 120
        data["Board"].update(Started=True, HasWaveProgress=True, Result=3, HighestClearedStage=1,
                             StageTime=30, Seconds=30, Spawned=5, LastSpawnTime=25,
                             IdleWaves=0, Cards=[dict(UnitKey="Rabbit", Cell=85, Attack=5, RemainingHealth=12)])
        path.write_text(json.dumps(data))
        self.action("heartbeat", defenseSeconds=1)
        first = self.get("progress")["defense"]
        self.assertEqual((first["IdleTime"], first["IdleSpawned"], len(first["Monsters"])), (1, 1, 1))
        self.stop_server()
        self.start_server()
        self.assertEqual(self.get("progress")["defense"], first)
        self.action("heartbeat", defenseSeconds=15)
        defense = self.get("snapshot")["defense"]
        self.assertEqual((defense["Result"], defense["Stage"], defense["StageTime"]), (3, 1, 30))
        self.assertGreaterEqual(defense["IdleWaves"], 1)
        self.action("next")
        next_stage = self.get("progress")["defense"]
        self.assertEqual((next_stage["Stage"], next_stage["IdleSpawned"], len(next_stage["Monsters"])), (2, 0, 1))
        self.assertEqual(next_stage["IdleWaves"], defense["IdleWaves"])

    def test_next_stage_after_idle_trap(self):
        # 클리어 뒤 자동 방어에서 트랩을 쓴 직후 재접속해 다음 단계로 넘어간다.
        self.action("open")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["TickAt"] -= 60
        data["IdleSince"] = data["LastSeen"] - 120
        data["Board"].update(Started=True, HasWaveProgress=True, Result=3, HighestClearedStage=1,
                             StageTime=30, Seconds=30, Spawned=5, LastSpawnTime=25,
                             Cards=[dict(UnitKey="TrapFire", Cell=83, RemainingHealth=12)])
        path.write_text(json.dumps(data))
        self.action("heartbeat", defenseSeconds=4)
        idle = self.get("snapshot")
        self.assertGreater(idle["inventory"]["Cards"][0]["ReadyAt"], idle["defense"]["Seconds"])
        self.stop_server()
        self.start_server()
        self.action("next")
        stage = self.get("snapshot")
        self.assertEqual((stage["defense"]["Stage"], stage["defense"]["StageTime"]), (2, 0))
        self.assertEqual(stage["inventory"]["Cards"][0]["ReadyAt"], stage["defense"]["Seconds"])
        self.action("heartbeat", defenseSeconds=4)
        self.assertFalse(any(enemy["Ghost"] for enemy in self.get("progress")["defense"]["Monsters"]))
        self.action("heartbeat", defenseSeconds=1)
        self.assertEqual(sum(enemy["Ghost"] for enemy in self.get("progress")["defense"]["Monsters"]), 1)

    def test_lobby_last_second_wave(self):
        # 첫 웨이브를 끝낸 경우, 마지막 웨이브를 끝낸 경우, 아직 소환이 남은 경우를 비교한다.
        self.action("open")
        path = self.root / "App_Data/progress.json"
        for spawned, result, waves, gold in ((3, 2, 1, 3), (5, 3, 1, 33), (2, 2, 0, 3)):
            with self.subTest(spawned=spawned):
                data = self.legacy_account()
                data["TickAt"] -= 5
                data["Board"].update(Started=True, StageTime=134, Seconds=134, Spawned=spawned,
                                     LastSpawnTime=134, Result=0, HighestClearedStage=0, AwardedGold=0, AwardedPotions=0, Potions=3,
                                     IdleWaves=0, Gold=127, Cards=[dict(UnitKey="Rabbit", Cell=83, RemainingHealth=12)],
                                     Monsters=[dict(Cell=80, Health=1, MaxHealth=11)])
                path.write_text(json.dumps(data))
                request = dict(requestId=uuid.uuid4().hex, revision=data["Revision"], defenseSeconds=1)
                receipt = self.action("heartbeat", **request)
                self.assertEqual((receipt["idleWaves"], receipt["user"]["freeGold"]), (waves, 123 + gold))
                self.action("heartbeat", **request)
                defense = self.get("progress")["defense"]
                self.assertEqual((defense["Result"], defense["Spawned"], defense["IdleWaves"]), (result, spawned, waves))
                self.assertEqual(defense["AwardedGold"], 30 if result == 3 else 0)
                self.assertEqual(defense["AwardedPotions"], int(result == 3))
                self.assertEqual(self.get("cards")["inventory"]["Potions"], 3 + int(result == 3))
                self.assertEqual(self.get("identity")["freeGold"], 123 + gold)

    def test_first_clear_inside_defense_batch(self):
        """한 번에 보낸 30초 중 첫 초에 클리어하면 나머지 29초도 시간 보상에 포함한다."""
        self.action("open")
        data = self.legacy_account()
        data["TickAt"] -= 30
        data["Board"].update(Started=True, StageTime=9, Seconds=9, Spawned=5, LastSpawnTime=9,
                             Cards=[dict(UnitKey="Rabbit", Cell=83, RemainingHealth=12)],
                             Monsters=[dict(Cell=80, Health=1, MaxHealth=11)])
        (self.root / "App_Data/progress.json").write_text(json.dumps(data))
        request = dict(requestId=uuid.uuid4().hex, revision=data["Revision"], defenseSeconds=30)
        result = self.action("heartbeat", **request)
        self.assertEqual(result["idleSince"], result["actionUtc"] - 29)
        self.assertEqual(result["idleWaves"], 1 + 29 // 5)
        self.assertEqual(self.action("heartbeat", **request)["idleSince"], result["idleSince"])

    def test_blocker_upgrade_keeps_sand(self):
        key = "Prefab/LobbyRoster/ArmadilloAmber"
        board = dict(Cards=[dict(UnitKey=key, Attack=4, AttackGrowth=1), dict(UnitKey="Trap")],
                     CardPoints=[dict(UnitKey=key, Amount=2)], AllCardPoint=2, HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        before = self.get("cards")
        self.action("upgrade", 422, first=0, second=0)
        self.assertEqual(self.get("cards"), before)
        self.action("upgrade", first=0, second=1)
        before = self.get("cards")
        self.action("upgrade", 422, first=0, second=0, option=True)
        self.assertEqual(self.get("cards"), before)
        self.action("upgrade", first=1, second=0, option=True)
        inventory = self.get("cards")["inventory"]
        self.assertEqual(inventory["Cards"][0]["DefenseGrowth"], 1)
        self.assertEqual(inventory["Cards"][0]["AttackGrowth"], 1)
        self.assertEqual(inventory["Cards"][1]["AttackGrowth"], 1)
        self.assertEqual(inventory["AllCardPoint"], 0)

    def test_existing_spawn_card_recovered_before_placement(self):
        self.action("open")
        self.action("place", first=0, second=64)
        path = self.root / "App_Data/progress.json"
        saved = self.legacy_account()
        self.stop_server()
        card = saved["Board"]["Cards"][0]
        card.update(Cell=62, AttackGrowth=1)
        path.write_text(json.dumps(saved), encoding="utf-8")
        self.start_server()
        self.action("open")
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0], dict(card, Cell=-1))
        self.action("place", first=0, second=64)
        self.action("lobby")
        self.assertEqual(self.get("cards")["inventory"]["Cards"][0]["Cell"], 64)

    def test_growth_and_paid_gold(self):
        self.player.update(freeGold=10, paidGold=7)
        self.write(self.player)
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)],
                     Sand=[dict(UnitKey="Rabbit", Amount=2)], HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        self.action("upgrade", first=0, second=0)
        after = self.get("cards")["inventory"]
        self.assertEqual(after["Cards"][0]["AttackGrowth"], 1)
        self.assertEqual(after["CardPoints"][0]["Amount"], 0)
        self.action("upgrade", 422, first=0, second=0)
        user = self.action("draw")["user"]
        self.assertEqual((user["freeGold"], user["paidGold"]), (0, 2))
        self.action("draw", 422)
        self.assertEqual(self.get("history")["events"][-1]["goldChange"], -15)

    def test_free_first_fusion_and_draw(self):
        self.player.update(freeGold=30, paidGold=20)
        self.write(self.player)
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1) for _ in range(2)], HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        fused = self.action("fuse", first=0, second=1)["user"]
        self.assertEqual((fused["freeGold"], fused["paidGold"]), (0, 20))
        drawn = self.action("draw")["user"]
        self.assertEqual((drawn["freeGold"], drawn["paidGold"]), (0, 5))
        self.action("draw", 422)
        user = self.get("identity")
        for key in ("revision", "freeGold", "paidGold", "freeDia", "paidDia"):
            self.assertEqual(user[key], drawn[key])
        self.assertEqual((user["freeDia"], user["paidDia"]), (56, 7))

    def test_matching_profile_and_records(self):
        self.player["leagueRank"] = "Gold II"
        self.write(self.player)
        self.assertEqual(self.get("identity")["leagueRank"], "Gold II")
        self.assertEqual(self.request("/user/replays?match=1")[0], 409)
        self.action("open")
        result = self.get("replays?match=1")
        self.assertEqual(result["opponent"], dict(nickname="CPU", leagueRank=None))
        self.assertEqual(len(result["records"]), 1)
        self.assertEqual(self.get("identity")["leagueRank"], "Gold II")
        self.assertEqual(self.get("replays"), dict(revision=result["revision"], records=[]))

    def test_first_cpu_battle(self):
        """신규 계정은 첫 대전부터 세 보드의 CPU와 매칭되고 리그 점수 없이 완주·재도전한다."""
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        self.action("open")
        matches = [self.get("replays?match=1") for _ in range(3)]
        self.assertEqual({json.loads(m["records"][0])["puzzleType"] for m in matches}, {1, 2, 3})
        self.assertTrue(all(m["opponent"]["nickname"] == "CPU" for m in matches))
        cpu = json.loads(matches[-1]["records"][0])
        mine = dict(cpu, recordId="first-cpu", playerDefense=self.solo("empty")["playerDefense"])
        replay = self.duel(mine, cpu)
        self.action("enter", 422, opponent="wrong")
        self.assertEqual(self.action("enter", opponent=replay["opponentInputHash"])["user"]["lives"], 4)
        self.shift_clock(RoundStart=60)
        result = self.action("finish", replay=json.dumps(replay))
        self.assertIsNone(result["leagueChange"])
        self.assertEqual(result["league"]["current"]["games"], 0)
        self.assertEqual(json.loads(self.get("replays")["records"][0])["recordId"], "first-cpu")
        self.assertEqual(self.action("retry")["user"]["lives"], 4)

    def test_life_and_records(self):
        self.action("open")
        user = self.action("enter")["user"]
        self.assertEqual(user["lives"], 4)
        self.assertEqual(user["nextLifeAtUtc"] - user["serverUtc"], 1800)
        self.assertEqual(user["fullAtUtc"], user["nextLifeAtUtc"])
        self.action("enter", 422)
        self.action("finish", 422, replay="{}")
        self.action("retry", 422)
        self.assertEqual(self.get("replays")["records"], [])
        self.assertEqual(self.get("identity")["lives"], 4)

    def solo(self, record_id, mode=3):
        assets = SERVER.parent / "Client/Assets"
        address = {3: "TapMatchRule", 1: "ThreeMatchRule", 2: "LinkMatchRule"}[mode]
        rule = (assets / f"05_Table/Rule/{address}.json").read_text(encoding="utf-8-sig")
        stage = (assets / "05_Table/Stage/Stage.json").read_text(encoding="utf-8-sig")
        fingerprint = hashlib.sha256(f"Rule\n{rule}\0Stage\n{stage}\0".encode()).hexdigest()
        rules = json.loads(rule)
        snapshot = (assets / "02_Scripts/PuzzleCore/Module/ReplayData.cs").read_text(encoding="utf-8-sig")
        version = int(re.search(r"public const int CurrentVersion = (\d+)", snapshot.split("class BattleDefenseSnapshot", 1)[1])[1])
        score = (assets / "04_Resources/GameData/BattleScoreRules.xml").read_text(encoding="utf-8-sig")
        score_rules = ElementTree.fromstring(score)
        blockade = score_rules.find("Blockade")
        effects = {"AttackSpeed": 1, "DamageReduction": 2, "RechargeSpeed": 3, "AttackPower": 4}
        pivot = {row.tag: dict(Effect=effects[row.get("effect")], Percent=int(row.get("percent")))
                 for row in score_rules.find("CardPivot")}
        health, step = map(int, re.search(r'<Scout health="(\d+)" stepFrames="(\d+)"', score).groups())
        layout = ElementTree.parse(getattr(self, "rules_root", DATA) / "LobbyStageRules.xml").find("DefenseBoard")
        width, height, spawn, goal = (int(layout.get(key)) for key in ("width", "height", "spawnColumns", "exitColumns"))
        entrance = (height - 1) // 2 * width
        return dict(recordId=record_id, formatVersion=1, mode=1, timeLimit=60, frameCount=3000,
                    ruleAddress=address, stageAddress="Stage", ruleFingerprint=fingerprint, puzzleType=mode, finalScore=0,
                    restoresBlockedLinks=mode == 2,
                    numericRuleVersion=3, comboRuleVersion=1, randomVersion=1, randomSeed=73,
                    inputs=[], inputEnds=[], pivotSettings=rules["pivotSettings"], defenseRuleVersion=6,
                    Penalty=dict(BonusSeconds=int(blockade.get("bonusSeconds")), MaxBonusDamage=int(blockade.get("maxBonusDamage"))),
                    CardPivot=pivot,
                    ScoutAttack=int(blockade.get("scoutAttack")), GhostAttack=int(blockade.get("ghostAttack")),
                    GhostSeconds=int(blockade.get("ghostSeconds")), RangedDamagePercent=int(blockade.get("rangedDamagePercent")),
                    ScoutHealth=health, ScoutStepFrames=step,
                    playerDefense=dict(Version=version, Width=width, Height=height, Entrance=entrance, Exit=entrance+width-1,
                                       SpawnZoneColumns=spawn, ExitZoneColumns=goal, RouteLength=width-goal, Cards=[]))

    def tutorial(self, record_id, mode):
        record = self.played(record_id) if mode == 3 else self.solo(record_id, mode)
        del record["playerDefense"]
        return record

    def played(self, record_id):
        # 시드 73의 탭 매치 첫 두 블럭을 실제 보드에서 터뜨리는 한 번의 조작이다.
        record = self.solo(record_id)
        record.update(inputs=[dict(frame=50, sequence=0, position=dict(X=0, Y=0))],
                      inputEnds=[dict(frame=50, sequence=1)], finalScore=20)
        return record

    def shift_clock(self, **seconds):
        path = self.root / "App_Data/progress.json"
        data = json.loads(path.read_bytes())
        user = self.part("User")
        for field, value in seconds.items():
            target = data if field in data else user
            target[field] -= value
        path.write_text(json.dumps(data))
        self.write_part("User", user)

    def test_legacy_round_gold(self):
        """이전 버전의 미정산 완주 틱은 기존 비율로 한 번만 지급한다."""
        self.action("open")
        user = self.part("User")
        user.pop("PendingPuzzleGold")
        self.write_part("User", user)
        defense = self.part("Defense")
        defense["Board"]["PendingPuzzleFrames"] = 4500
        self.write_part("Defense", defense)
        self.assertEqual(self.action("open")["puzzleGold"], 15)
        self.assertEqual(self.action("lobby")["puzzleGold"], 0)

    def test_pending_gold_at_balance_limit(self):
        """보유 한도까지 남은 금액만 안내하고 재도전과 복귀 때 중복 지급하지 않는다."""
        limit = 2**64 - 1
        self.player["freeGold"] = limit - self.player["paidGold"] - 3
        self.write(self.player)
        self.action("open")
        for i, kind in enumerate(("enter", "retry")):
            self.assertEqual(self.action(kind)["pendingPuzzleGold"], 0 if i == 0 else 3)
            self.shift_clock(RoundStart=60)
            receipt = self.action("finish", replay=json.dumps(self.solo(f"cap-{i}")))
            self.assertEqual(receipt["pendingPuzzleGold"], 3)
        returned = self.action("lobby")
        self.assertEqual((returned["puzzleGold"], returned["pendingPuzzleGold"]), (3, 0))
        self.assertEqual(returned["user"]["freeGold"] + returned["user"]["paidGold"], limit)
        self.assertEqual(self.action("lobby")["puzzleGold"], 0)

    def test_configurable_round_gold(self):
        """무입력 완주도 설정대로 적립하며 재시작·가격 변경·중복 복귀로 지급액이 바뀌지 않는다."""
        app = self.copy_test_app("rewards")
        self.rules_root = app / "Rules"
        path = self.rules_root / "SpendingCosts.xml"
        table = ElementTree.parse(path)
        table.find("Life").set("referenceGold", "300")
        reward = table.find("PuzzleReward")
        reward.set("firstGold", "23")
        reward.set("retryGold", "4")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        self.action("open")
        for i, kind in enumerate(("enter", "retry", "retry")):
            self.assertEqual(self.action(kind)["pendingPuzzleGold"], (0, 23, 27)[i])
            self.shift_clock(RoundStart=60)
            receipt = self.action("finish", replay=json.dumps(self.solo(f"reward-{i}")))
            self.assertEqual((receipt["pendingPuzzleGold"], receipt["puzzleGold"]), (23 + 4 * i, 0))
        self.assertEqual(self.part("User")["PendingPuzzleGold"], 31)
        self.action("pause")
        self.assertEqual(self.action("resume")["puzzleGold"], 0)
        self.stop_server()
        reward.set("retryGold", "0")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        returned = self.action("open")
        self.assertEqual((returned["puzzleGold"], returned["pendingPuzzleGold"]), (31, 0))
        self.assertEqual(self.action("lobby")["puzzleGold"], 0)
        for kind in ("enter", "retry"):
            self.action(kind)
            self.shift_clock(RoundStart=60)
            receipt = self.action("finish", replay=json.dumps(self.solo(kind)))
            self.assertEqual(receipt["pendingPuzzleGold"], 23)
        self.assertEqual(self.action("lobby")["puzzleGold"], 23)

    def match_mode(self, mode=3):
        for _ in range(5):
            match = self.get("replays?match=1")
            if json.loads(match["records"][0])["puzzleType"] == mode:
                return match
        self.fail(f"두 묶음 안에 모드 {mode}가 없습니다.")

    def duel(self, mine, opponent):
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        return json.loads(subprocess.check_output(
            ["dotnet", str(core / "bin/Debug/net10.0/PuzzleCore.dll"), "--league-match"],
            input=json.dumps([mine, opponent]), text=True))

    def placed_account(self, dev_uid=None):
        """공식전 전용 검사에서 배치 완료 시점의 계정을 복원한다."""
        user = self.part("User", dev_uid)
        user["League"]["Current"].update(Joined=True, PlacementGames=5)
        self.write_part("User", user, dev_uid)

    def test_dev_uid_selection(self):
        """명시적으로 허용한 서버에서만 UID를 선택하며 기존 기본 계정은 같은 저장본을 쓴다."""
        self.action("open")
        original = self.get("snapshot")
        self.assertEqual(self.request(dev_uid="10001")[0], 403)
        self.stop_server()
        self.start_server(enable_dev_uid=True)
        self.assertEqual(self.get("snapshot", self.player["uid"]), original)
        for invalid in ("", "../test", "one two", "A,B", "A" * 65):
            self.assertEqual(self.request(dev_uid=invalid)[0], 400, invalid)
        self.assertEqual(self.request(dev_uid="10001", headers={"x-dev-uid": "10002"})[0], 400)

        uid = "Test_-" + "1" * 58
        identity = self.get("identity", uid)
        self.assertEqual((identity["uid"], identity["revision"]), (uid, 0))
        self.assertNotEqual(identity["nickname"], self.player["nickname"])
        self.action("open", 400, dev_uid=uid, uid=self.player["uid"])
        self.action("open", 400, uid=uid)
        for legacy in (dict(legacyBoard="{}"), dict(legacyRecords=["{}"]), dict(legacyFullAt=1)):
            self.action("open", 400, dev_uid=uid, **legacy)
        self.assertFalse((self.account_dir(uid) / "progress.json").exists())
        self.action("open", dev_uid=uid)
        self.assertEqual(self.get("session", uid)["uid"], uid)
        self.assertEqual(self.get("identity", uid.lower())["revision"], 0)
        self.assertEqual(self.get("snapshot"), original)
        preview = "replays?match=1&preview=1"
        tutorial = self.get(preview, uid)
        self.get(preview)
        self.assertEqual(self.action("enter", dev_uid=uid, offerId=tutorial["offerId"])["user"]["lives"], 5)

    def test_dev_uid_save_and_restart(self):
        """같은 포트에서 변경 번호가 경합해도 구매는 한 번만 확정하고 계정별 배치·이력을 복구한다."""
        self.stop_server()
        self.start_server(enable_dev_uid=True)
        a, b = "10001", "10002"
        with ThreadPoolExecutor(2) as pool:
            opened = [pool.submit(self.action, "open", dev_uid=uid) for uid in (a, b)]
            self.assertEqual([f.result()["user"]["uid"] for f in opened], [a, b])
            cmd = dict(uid=b, revision=1, data=data_version(), kind="packBuy", first=1)
            requests = [dict(cmd, requestId=uuid.uuid4().hex) for _ in range(2)]
            pending = [pool.submit(self.request, "/user/actions", "POST", body, dev_uid=b) for body in requests]
            statuses = [f.result()[0] for f in pending]
        self.assertCountEqual(statuses, [200, 409])
        before = self.get("history", b)
        winner = requests[statuses.index(200)]
        self.assertEqual(self.request("/user/actions", "POST", winner, dev_uid=b)[0], 200)
        self.assertEqual(self.get("history", b), before)
        self.action("packPick", dev_uid=b, first=0)
        self.action("packDone", dev_uid=b, second=1)
        self.assertEqual(self.get("identity", b)["freeGold"], self.player["freeGold"] - 15)
        self.assertEqual(self.get("identity", a)["freeGold"], self.player["freeGold"])
        self.assertEqual(self.get("identity", a)["revision"], 1)

        # 한 계정만 이력이 한 페이지를 넘도록 만들어 보관본과 최근 이력을 함께 검사한다.
        path = self.account_dir(a) / "progress.json"
        event = self.part("Recent", a)[0]
        self.write_part("Recent", [dict(event, Revision=i + 1) for i in range(256)], a)
        # 이력을 합성했으므로 첫 요청의 영수증을 256번째 승인 내역으로 사용하지 않는다.
        path.write_text(json.dumps(dict(json.loads(path.read_bytes()), Revision=256, Receipt=None)))
        self.action("place", dev_uid=a, first=0, second=85)
        self.assertTrue((self.account_dir(a) / "History").is_dir())
        self.assertFalse((self.account_dir(b) / "History").exists())

        def saved(uid):
            user = self.get("identity", uid)
            return user["freeGold"], self.get("snapshot", uid), self.get("history", uid)

        first, second = saved(a), saved(b)
        self.assertEqual(first[1]["inventory"]["Cards"][0]["Cell"], 85)
        self.assertEqual(len(second[1]["inventory"]["Cards"]), len(first[1]["inventory"]["Cards"]) + 1)
        self.assertEqual([e["revision"] for e in first[2]["events"]], list(range(1, 258)))
        self.assertEqual([e["kind"] for e in second[2]["events"]], ["open", "packBuy", "packPick", "packDone"])
        self.stop_server()
        self.start_server(enable_dev_uid=True)
        self.assertEqual((saved(a), saved(b)), (first, second))
        path.rename(path.with_suffix(".missing"))
        self.assertEqual(self.request(dev_uid=a)[0], 503)
        self.action("motion", dev_uid=b, option=True)
        self.assertTrue(self.get("progress", b)["motion"])

    def test_dev_uid_previews(self):
        """상대 계정의 구매와 선조회가 자기 제안과 모드 순서를 바꾸지 않는다."""
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"],
                       cwd=SERVER.parent / "Client/Tests/PuzzleCore", check=True)
        self.stop_server()
        self.start_server(enable_dev_uid=True)
        a, b = "10001", "10002"
        preview = "replays?match=1&preview=1"
        for uid in (a, b):
            self.action("open", dev_uid=uid)
            self.placed_account(uid)
        previous = {}
        for cycle in range(3):
            modes = {a: [], b: []}
            for turn in range(3):
                if cycle == 0 and turn == 2 and os.getenv("TEST_MATCH_IDLE") == "1":
                    # 유휴 기준 10분과 정리 주기 1분을 모두 넘긴다.
                    time.sleep(661)
                for uid in (a, b):
                    record = self.get("replays?match=1", uid)["records"][0]
                    mode = json.loads(record)["puzzleType"]
                    self.assertNotEqual(mode, previous.get(uid))
                    previous[uid] = mode
                    modes[uid].append(mode)
            for selected in modes.values():
                self.assertCountEqual(selected, [1, 2, 3])

        def entry(uid):
            offer = self.get(preview, uid)
            cpu = json.loads(offer["records"][0])
            mine = dict(cpu, recordId=uid, playerDefense=self.solo("empty")["playerDefense"])
            return dict(offerId=offer["offerId"], opponent=self.duel(mine, cpu)["opponentInputHash"])

        first = entry(a)
        self.action("packBuy", dev_uid=b, first=1)
        self.action("packPick", dev_uid=b, first=0)
        self.action("packDone", dev_uid=b, second=1)
        second = entry(b)
        self.action("enter", 422, dev_uid=b, **first)
        for uid, offer in ((a, first), (b, second)):
            self.assertEqual(self.get("identity", uid)["lives"], 5)
            self.assertEqual(self.action("enter", dev_uid=uid, **offer)["user"]["lives"], 4)

        # 두 계정의 재접속이 겹칠 때 최초 검증과 캐시 재사용 모두 본인 기록만 반환한다.
        for uid in (a, b):
            user = self.part("User", uid)
            user["Records"] = [json.dumps(self.played(uid))]
            self.write_part("User", user, uid)
        with ThreadPoolExecutor(2) as pool:
            for _ in range(2):
                pending = [pool.submit(self.action, "open", dev_uid=uid) for uid in (a, b)]
                for future in pending:
                    future.result()
                for uid in (a, b):
                    records = self.get("replays", uid)["records"]
                    self.assertEqual([json.loads(text)["recordId"] for text in records], [uid])

    def test_dev_uid_s3_pages(self):
        """모드마다 첫 세 쪽은 양쪽 계정이 모두 읽고 본인만 있는 마지막 쪽에서는 처음부터 다시 찾는다."""
        from replay_bucket import ReplayBucket
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        self.stop_server()
        self.replay_environment = bucket.environment
        self.start_server(enable_dev_uid=True)
        # 모의 버킷은 한 쪽에 키 하나를 반환한다. 정렬상 마지막 키의 소유자가 B다.
        players = sorted(("10001", "10002", "10003", "10004"), key=lambda uid: hashlib.sha256(uid.encode()).digest())
        a, b = players[0], players[-1]
        for uid in (a, b):
            self.action("open", dev_uid=uid)
            self.placed_account(uid)
            user = self.part("User", uid)
            user["HasCompletedBattle"] = True
            self.write_part("User", user, uid)
        for mode, name in enumerate(("ThreeMatch", "Link", "TapMatch"), 1):
            for uid in players:
                key = f"replays/v1/{name}/{hashlib.sha256(uid.encode()).hexdigest()}.json"
                stored = dict(DataVersion=data_version(), Nickname=uid, Replay=self.solo(uid, mode))
                bucket.objects[key] = json.dumps(stored).encode()
        preview = "replays?match=1&preview=1"
        for uid, offsets in ((a, [0, 1, 2]), (b, [0, 1, 2]), (b, [3, 0, 1]), (a, [3])):
            for _ in range(3):
                bucket.list_offsets.clear()
                offer = self.get(preview, uid)
                self.assertEqual(bucket.list_offsets, offsets)
                self.assertIn(offer["opponent"]["nickname"], set(players) - {uid})

    def test_dev_uid_delayed_s3(self):
        """한 계정이 게시 잠금을 보유한 동안에도 다른 계정이 진행하고 늦은 매칭 취소는 계정별로 적용한다."""
        from replay_bucket import ReplayBucket
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        self.stop_server()
        self.replay_environment = bucket.environment
        self.start_server(enable_dev_uid=True)
        self.action("open")
        self.action("open", dev_uid="10002")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        with ThreadPoolExecutor(1) as pool:
            bucket.allow_put.clear()
            pending = pool.submit(self.action, "finish", replay=json.dumps(self.solo("delayed")))
            try:
                self.assertTrue(bucket.put_started.wait(2))
                self.assertEqual(self.get("session", "10002")["uid"], "10002")
                self.action("motion", dev_uid="10002", option=True)
                self.assertFalse(pending.done())
            finally:
                bucket.allow_put.set()
            pending.result()
            self.action("lobby")
            self.placed_account()
            for uid, expected in (("10002", 200), (None, 409)):
                bucket.list_started.clear()
                bucket.allow_list.clear()
                pending = pool.submit(self.request, "/user/replays?match=1&preview=1")
                try:
                    self.assertTrue(bucket.list_started.wait(2))
                    self.action("lobby", dev_uid=uid)
                finally:
                    bucket.allow_list.set()
                self.assertEqual(pending.result()[0], expected)

    def test_lobby_preview(self):
        """로비 조회로는 참여하지 않고 실제 입장 때만 비용과 참여를 확정한다."""
        before = self.action("open")["user"]
        first = self.get("replays?match=1&preview=1")
        match = self.get("replays?match=1&preview=1")
        self.assertEqual(before["revision"], self.get("identity")["revision"])
        self.assertIsNone(self.part("User")["League"].get("TutorialScores"))
        self.assertGreater(match["expiresUtc"], before["serverUtc"])
        self.assertEqual(match["league"]["tutorialMode"], 3)
        self.assertEqual(match["records"], [])
        self.action("enter", 422, offerId=first["offerId"])
        self.action("enter", 422, offerId=match["offerId"], opponent="wrong")
        self.action("heartbeat")
        entered = self.action("enter", offerId=match["offerId"])
        self.assertEqual(entered["user"]["fullAtUtc"], before["fullAtUtc"])
        self.assertEqual(entered["user"]["lives"], 5)
        self.assertEqual(self.part("User")["League"]["TutorialScores"], [])
        self.action("lobby")
        self.action("enter", 422, offerId=match["offerId"])

    def test_free_tutorial_without_lives(self):
        """라이프가 없어도 연습은 진행하고 배치전부터 충전을 기다린다."""
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        self.player.update(freeGold=0, paidGold=0, freeDia=0, paidDia=0)
        self.write(self.player)
        full_at = self.get("identity")["serverUtc"] + 8900
        self.action("open", legacyFullAt=full_at)
        for index, mode in enumerate((3, 1, 2), 1):
            match = self.get("replays?match=1&preview=1")
            user = self.action("enter", offerId=match["offerId"])["user"]
            self.assertEqual((user["lives"], user["fullAtUtc"]), (0, full_at))
            self.shift_clock(RoundStart=60)
            replay = self.tutorial(f"free-practice-{index}", mode)
            result = self.action("finish", replay=json.dumps(replay))
            self.assertEqual(result["league"]["tutorialGames"], index)
            self.assertEqual(self.action("lobby")["user"]["freeGold"], 15 * index)
        match = self.get("replays?match=1&preview=1")
        cpu = json.loads(match["records"][0])
        mine = dict(cpu, recordId="placement", playerDefense=self.solo("empty")["playerDefense"])
        opponent = self.duel(mine, cpu)["opponentInputHash"]
        self.action("enter", 422, offerId=match["offerId"], opponent=opponent)
        self.assertEqual(self.get("identity")["fullAtUtc"], full_at)

    def test_lobby_preview_opponent(self):
        """같은 규칙의 상대도 이전 제안 번호와 다른 입력 해시는 거부하고 최신 제안만 소비한다."""
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        self.action("open")
        self.placed_account()
        first = self.get("replays?match=1&preview=1")
        match = self.get("replays?match=1&preview=1")
        cpu = json.loads(match["records"][0])
        mine = dict(cpu, recordId="preview", playerDefense=self.solo("empty")["playerDefense"])
        opponent = self.duel(mine, cpu)["opponentInputHash"]
        self.action("enter", 422, offerId=first["offerId"], opponent=opponent)
        self.action("enter", 422, offerId=match["offerId"], opponent="wrong")
        self.action("heartbeat")
        entered = self.action("enter", offerId=match["offerId"], opponent=opponent)
        self.assertEqual(entered["user"]["lives"], 4)
        self.action("lobby")
        self.action("enter", 422, offerId=match["offerId"], opponent=opponent)

    def test_tutorial_and_league_placement(self):
        """세 모드의 첫 완주, 다음 클릭, 배치 다섯 판, 공식전과 다음 시즌까지 검증한다."""
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        opened = self.action("open")["league"]
        self.assertFalse(opened["current"]["joined"])
        self.assertEqual(opened["tutorialGames"], 0)
        scores = []
        for n in range(9):
            self.shift_clock(FullAt=36000)
            if n <= 3:
                join = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"])
                result = self.action("leagueJoin", **join)
                repeated = self.action("leagueJoin", **join)
                self.assertEqual(repeated["league"], result["league"])
                self.assertEqual(repeated["user"]["revision"], result["user"]["revision"])
                self.assertEqual(result["league"]["current"]["joined"], n == 3)
                self.assertEqual(result["user"]["lives"], 5)
            if n == 8:
                # 정규전은 개인 완주 기록이 있는 모드로 진행한다. 임의의 빈 모드는 연습 CPU라 집계되지 않는다.
                previous = json.loads(self.get("replays")["records"][0])
                match = self.match_mode(previous["puzzleType"])
                self.assertEqual(json.loads(match["records"][0])["recordId"], previous["recordId"])
            else:
                match = self.get("replays?match=1")
            if n < 8:
                self.action("enter", 422, opponent="wrong")
            for attempt in range(2 if n in (0, 4) else 1):
                if attempt:
                    self.action("lobby")
                    self.assertEqual(self.action("leagueJoin")["league"]["current"]["placementGames"], max(0, n-3))
                    match = self.get("replays?match=1")
                if n < 3:
                    mode = (3, 1, 2)[n]
                    self.assertEqual(match["league"]["tutorialMode"], mode)
                    self.assertEqual(match["records"], [])
                    self.assertIsNone(match.get("opponent"))
                    self.assertEqual(self.get("replays?match=1")["league"], match["league"])
                    replay = self.tutorial(f"round-{n}", mode)
                    self.assertEqual(self.action("enter")["user"]["lives"], 5)
                else:
                    if n < 8:
                        self.action("enter", 422)
                    cpu = json.loads(match["records"][0])
                    mine = dict(cpu, recordId=f"round-{n}", playerDefense=self.solo("empty")["playerDefense"])
                    replay = self.duel(mine, cpu)
                    entered = self.action("enter", opponent=replay["opponentInputHash"])
                    self.assertEqual(entered["user"]["lives"], 4 - attempt)
            self.shift_clock(RoundStart=60)
            if n < 3:
                for bad in (self.tutorial("wrong-mode", mode % 3 + 1), self.solo("field", mode),
                            dict(replay, opponentDefense=self.solo("field")["playerDefense"]),
                            dict(replay, opponentInputHash="fake"), dict(replay, finalScore=999999)):
                    self.action("finish", 422, replay=json.dumps(bad))
                self.assertEqual(self.part("User")["League"]["TutorialScores"], scores)
                scores.append(replay["finalScore"])
            request = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"], replay=json.dumps(replay))
            result = self.action("finish", **request)
            self.assertEqual(self.action("finish", **request)["league"], result["league"])
            league = result["league"]
            current = league["current"]
            self.assertEqual(league["tutorialGames"], min(n + 1, 3))
            self.assertEqual(current["placementGames"], min(5, max(0, n-2)))
            self.assertEqual(current["placed"], n >= 7)
            self.assertEqual(current["games"], int(n == 8))
            self.assertEqual(bool(result["user"].get("leagueRank")), n >= 7)
            if n < 3:
                self.assertEqual(self.get("replays")["records"], [])
                self.assertIsNone(result["leagueChange"])
                self.assertFalse(current["joined"])
            elif n < 8:
                self.assertEqual(result["leagueChange"]["placementGames"], n-2)
                self.assertEqual(bool(result["leagueChange"].get("rank")), n == 7)
            if n in (0, 3):
                self.action("retry")
                self.shift_clock(RoundStart=60)
                replay["recordId"] = f"free-{n}"
                retry = self.action("finish", replay=json.dumps(replay))
                self.assertEqual(retry["league"], league)
                self.assertIsNone(retry["leagueChange"])
            if n == 8:
                # 상대가 있는 재도전 도중 분기가 바뀌어도 튜토리얼로 바뀌지 않는다.
                self.action("retry")
                self.shift_clock(RoundStart=60)
                user = self.part("User")
                user["League"]["Current"]["Id"] -= 10
                self.write_part("User", user)
                self.assertFalse(self.action("heartbeat")["league"]["current"]["joined"])
                replay["recordId"] = "free-rollover"
                retry = self.action("finish", replay=json.dumps(replay))
                self.assertIsNone(retry["leagueChange"])
                self.assertEqual(retry["league"]["current"]["games"], 0)
                self.assertGreaterEqual(retry["pendingPuzzleGold"], FIRST_GOLD + RETRY_GOLD)
            self.action("lobby")
            if n in (1, 5):
                self.stop_server()
                self.start_server()
                self.assertEqual(self.action("open")["league"], league)
        user = self.part("User")
        self.assertEqual(user["League"]["TutorialScores"], scores)
        user["League"]["Current"]["Id"] -= 10
        self.write_part("User", user)
        new = self.action("open")["league"]
        self.assertFalse(new["current"]["joined"])
        self.assertEqual(new["tutorialGames"], 3)
        self.assertTrue(self.action("leagueJoin")["league"]["current"]["joined"])
        self.assertEqual(len(new["history"]), 1)

    def test_s3_invalid_credentials_file(self):
        """지정 파일이 없거나 불완전하면 환경 변수의 다른 키로 실행하지 않는다."""
        from replay_bucket import ReplayBucket
        self.stop_server()
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        path = self.root / "credentials"
        config = self.root / "config"
        config.write_text("[default]\naws_access_key_id = other\naws_secret_access_key = other\n", encoding="utf-8")
        env = server_environment(self.root, **bucket.environment)
        env["AWS_CONFIG_FILE"] = str(config)
        env["ReplayS3__CredentialsFile"] = str(path)
        for content, expected in (
            (None, b"CredentialsFile"),
            ("[default]\naws_secret_access_key = test-private-value\n", b"aws_access_key_id"),
            ("[default]\ntest-private-value\n", b"[default]"),
        ):
            if content:
                path.write_text(content, encoding="utf-8")
            result = subprocess.run(["dotnet", str(DLL), "--LocalPort", str(self.port)],
                                    cwd=self.root, env=env, capture_output=True, timeout=15)
            self.assertNotEqual(result.returncode, 0)
            self.assertIn(expected, result.stderr)
            self.assertNotIn(b"test-private-value", result.stdout + result.stderr)

    def test_s3_reconnect_upload_budget(self):
        """재접속에서 두 모드가 게시 시간을 나눠 쓰고, 재시작 후 미완료 건만 다시 보낸다."""
        from replay_bucket import Handler, ReplayBucket
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        self.stop_server()
        self.replay_environment = bucket.environment
        self.start_server()
        self.action("open")
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        for mode in (3, 1):
            cpu = json.loads(self.match_mode(mode)["records"][0])
            mine = dict(cpu, recordId=f"pending-{mode}", playerDefense=self.solo("empty")["playerDefense"])
            duel = self.duel(mine, cpu)
            self.action("enter", opponent=duel["opponentInputHash"])
            self.shift_clock(RoundStart=60)
            bucket.deny = True
            self.action("finish", 503, replay=json.dumps(duel))
            bucket.deny = False
            self.action("lobby")

        manifest = self.account_dir() / "progress.json"
        self.assertEqual(len(json.loads(manifest.read_bytes())["PendingReplays"]), 2)
        put = Handler.do_PUT
        attempts = []

        def delay(handler):
            attempts.append(handler.path)
            if len(attempts) == 1:
                # 첫 PUT이 1.3초를 사용한다. 두 번째에 새로 2초를 주면 HTTP 검사 제한 3초를 넘는다.
                time.sleep(1.3)
                put(handler)
            else:
                handler.rfile.read(int(handler.headers["Content-Length"]))
                bucket.allow_put.clear()
                bucket.allow_put.wait(timeout=4)

        request = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"])
        try:
            with patch.object(Handler, "do_PUT", delay):
                opened = self.action("open", **request)
        finally:
            bucket.allow_put.set()
        self.assertEqual(len(attempts), 2)
        self.assertEqual(bucket.puts, 1)
        pending = json.loads(manifest.read_bytes())["PendingReplays"]
        self.assertEqual([item["RecordId"] for item in pending], ["pending-3"])
        self.stop_server()
        self.start_server()
        retry = self.action("open", **request)
        self.assertEqual(retry, dict(opened, latestRevision=request["revision"] + 1))
        self.assertEqual(bucket.puts, 2)
        self.assertEqual(len(bucket.objects), 2)
        self.assertFalse(json.loads(manifest.read_bytes()).get("PendingReplays"))

    def test_s3_match(self):
        """두 계정이 한 버킷의 최신 기록을 교환하고 상대가 갱신해도 기존 원문으로 정산한다."""
        from replay_bucket import ReplayBucket
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        self.stop_server()
        credentials = self.root / "credentials"
        credentials.write_text("[default]\naws_access_key_id = file-test\naws_secret_access_key = file-secret\n",
                               encoding="utf-8")
        self.replay_environment = dict(bucket.environment, ReplayS3__CredentialsFile=str(credentials),
                                       ReplayS3__UsbMode="Required")
        self.start_server()
        self.action("open")
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        bucket.deny = True
        match = self.match_mode()
        bucket.deny = False
        self.assertEqual(match["opponent"], dict(nickname="CPU", leagueRank=None))
        first = self.duel(self.played("first"), json.loads(match["records"][0]))
        self.action("enter", 422, opponent="wrong")
        self.action("enter", opponent=first["opponentInputHash"])
        self.shift_clock(RoundStart=60)
        self.action("finish", 422, replay=json.dumps(dict(first, finalScore=10)))
        self.assertFalse(bucket.objects)
        result = self.action("finish", replay=json.dumps(first))
        self.assertIsNone(result["leagueChange"])
        self.action("lobby")
        self.assertEqual(self.match_mode()["opponent"]["nickname"], "CPU")
        self.assertEqual(len(bucket.objects), 1)
        self.assertTrue(bucket.used_file_key)
        key = next(iter(bucket.objects))
        self.assertTrue(key.startswith("replays/v1/TapMatch/"))
        original = bucket.objects[key]

        other = LocalApiTests()
        self.addCleanup(other.doCleanups)
        other.replay_environment = bucket.environment
        other.setUp()
        other.player.update(uid="other", nickname="다른 유저")
        other.write(other.player)
        other.action("open")
        other.action("enter")
        other.shift_clock(RoundStart=60)
        other.action("finish", replay=json.dumps(other.solo("second")))
        other.action("lobby")
        other.placed_account()
        self.assertEqual(len(bucket.objects), 2)
        # 조회가 지연돼도 로비 재진입이 먼저 끝나야 하며 이전 조회로 상대를 덮어쓰지 않는다.
        bucket.list_started.clear()
        bucket.allow_list.clear()
        with ThreadPoolExecutor(1) as executor:
            pending = executor.submit(other.request, "/user/replays?match=1&preview=1")
            try:
                self.assertTrue(bucket.list_started.wait(2))
                other.action("lobby")
            finally:
                bucket.allow_list.set()
            self.assertEqual(pending.result()[0], 409)
        saved = bucket.objects
        bucket.objects = {f"replays/v1/{mode}/{n:064x}.json": b"{}"
                          for mode in ("TapMatch", "ThreeMatch", "Link") for n in range(10)}
        bucket.list_count = 0
        self.assertEqual(other.get("replays?match=1&preview=1")["opponent"]["nickname"], "CPU")
        self.assertEqual(bucket.list_count, 3)
        bucket.objects = saved
        bucket.deny = True
        self.assertEqual(other.request("/user/replays?match=1")[0], 503)
        bucket.deny = False
        bucket.objects[key] = b"{}"
        self.assertEqual(other.match_mode()["opponent"]["nickname"], "CPU")
        bucket.objects[key] = original
        match = other.match_mode()
        self.assertEqual(match["opponent"]["nickname"], self.player["nickname"])
        self.assertEqual(match["records"], self.get("replays")["records"])
        downloads = bucket.downloads
        match = other.match_mode()
        self.assertEqual(bucket.downloads, downloads)
        # 같은 키와 크기라도 저장본이 바뀌면 이전 상대를 재사용하지 않는다.
        bucket.objects[key] = original.replace(b'"DataVersion"', b'"dataVersion"')
        self.assertNotEqual(bucket.objects[key], original)
        self.assertEqual(other.match_mode()["opponent"]["nickname"], "CPU")
        self.assertEqual(bucket.downloads, downloads + 1)
        # 같은 XML을 사용한 이전 로비 판정의 대전만 허용한다.
        stored = json.loads(original)
        stored["DataVersion"] = "0" * 64
        bucket.objects[key] = json.dumps(stored).encode()
        self.assertEqual(other.match_mode()["opponent"]["nickname"], "CPU")
        stored["DataVersion"] = data_version(version=4)
        bucket.objects[key] = json.dumps(stored).encode()
        self.assertEqual(other.match_mode()["opponent"]["nickname"], self.player["nickname"])
        bucket.objects[key] = original
        match = other.match_mode()
        opponent = json.loads(match["records"][0])
        replay = self.duel(other.solo("duel"), opponent)
        lives = other.get("identity")["lives"]
        other.action("enter", 422, opponent="wrong")
        other.action("enter", 422)
        self.assertEqual(other.get("identity")["lives"], lives)

        # 영역 저장 후 확정 파일 교체가 막히면 재시작해도 새 기록이 게시되지 않는다.
        rival = json.loads(self.match_mode()["records"][0])
        replacement = self.duel(self.solo("replacement"), rival)
        self.action("enter", opponent=replacement["opponentInputHash"])
        self.shift_clock(RoundStart=60)
        request = dict(replay=json.dumps(replacement), requestId=uuid.uuid4().hex,
                       revision=self.get("identity")["revision"])
        blocked = self.root / "App_Data/progress.json.next"
        blocked.mkdir()
        self.action("finish", 503, **request)
        blocked.rmdir()
        self.stop_server()
        self.start_server()
        self.assertEqual(self.get("identity")["revision"], request["revision"])
        self.assertTrue(self.part("User")["InRound"])
        self.assertEqual(bucket.puts, 2)
        self.assertEqual(bucket.objects[key], original)

        # S3만 실패하면 정산은 한 번만 확정하고 재시작 후 같은 요청으로 게시만 재시도한다.
        bucket.deny = True
        self.action("finish", 503, **request)
        self.assertEqual(bucket.objects[key], original)
        self.assertEqual(self.get("identity")["revision"], request["revision"] + 1)
        saved = self.part("User")
        self.assertFalse(saved["InRound"])
        self.stop_server()
        self.start_server()
        # 여전히 게시가 막힌 상태에서도 앱은 이미 승인된 완주를 확인할 수 있어야 한다.
        recovered = self.action("finish", **request)
        self.assertEqual(recovered["lastRequest"], request["requestId"])
        self.assertEqual(self.part("User"), saved)
        self.assertEqual(bucket.objects[key], original)
        bucket.deny = False
        self.action("finish", **request)
        self.action("finish", **request)
        self.assertEqual(self.part("User"), saved)
        self.assertEqual(bucket.puts, 3)
        self.assertEqual(len(bucket.objects), 2)
        self.assertEqual(json.loads(bucket.objects[key])["Replay"]["recordId"], "replacement")
        other.action("enter", opponent=replay["opponentInputHash"])
        self.assertEqual(json.loads(other.part("User")["Opponent"])["recordId"], "first")
        other.stop_server()
        other.start_server()
        other.shift_clock(RoundStart=60)
        result = other.action("finish", replay=json.dumps(replay))
        self.assertEqual(result["league"]["current"]["games"], 1)
        other.action("lobby")
        self.assertEqual(json.loads(other.match_mode()["records"][0])["recordId"], "replacement")

        # 탭 매치 기록을 유지한 채 나머지 두 모드에서 CPU전으로 첫 기록을 만든다.
        self.action("lobby")
        for mode in (1, 2):
            cpu = json.loads(self.match_mode(mode)["records"][0])
            mine = dict(cpu, recordId=f"new-{mode}", playerDefense=self.solo("empty")["playerDefense"])
            duel = self.duel(mine, cpu)
            self.action("enter", opponent=duel["opponentInputHash"])
            self.shift_clock(RoundStart=60)
            self.assertIsNone(self.action("finish", replay=json.dumps(duel))["leagueChange"])
            self.action("lobby")
            self.assertEqual(json.loads(other.match_mode(mode)["records"][0])["recordId"], mine["recordId"])
        self.assertEqual(len(bucket.objects), 4)
        self.assertEqual(json.loads(bucket.objects[key])["Replay"]["recordId"], "replacement")

    def test_tutorial_s3_and_season_boundary(self):
        """튜토리얼은 버킷이 닫혀도 진행하고, 분기 경계와 S3 장애에도 배치 횟수를 보존한다."""
        from replay_bucket import ReplayBucket
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        bucket = ReplayBucket()
        self.addCleanup(bucket.close)
        bucket.deny = True
        self.stop_server()
        self.replay_environment = bucket.environment
        self.start_server()
        self.action("open")
        self.action("leagueJoin")
        for index, mode in enumerate((3, 1, 2)):
            self.assertEqual(self.get("replays?match=1")["league"]["tutorialMode"], mode)
            replay = self.tutorial(f"tutorial-{index}", mode)
            self.action("enter")
            self.shift_clock(RoundStart=60)
            result = self.action("finish", replay=json.dumps(replay))
            self.assertEqual(result["league"]["tutorialGames"], index+1)
            self.action("lobby")
        self.assertEqual(bucket.puts, 0)
        self.action("leagueJoin")
        self.assertEqual(self.request("/user/replays?match=1")[0], 503)
        bucket.deny = False
        # 같은 모드라도 튜토리얼 실력에서 먼 후보보다 가까운 기록을 우선한다.
        key = "replays/v1/TapMatch/" + "0"*64 + ".json"
        bucket.objects[key] = json.dumps(dict(DataVersion=data_version(), Nickname="Near", Replay=self.played("near"))).encode()
        key = "replays/v1/TapMatch/" + "f"*64 + ".json"
        bucket.objects[key] = json.dumps(dict(DataVersion=data_version(), Nickname="Far", Replay=self.solo("far"))).encode()
        match = self.match_mode()
        self.assertEqual(match["opponent"]["nickname"], "Near")
        replay = self.duel(self.played("placement"), json.loads(match["records"][0]))
        self.action("enter", opponent=replay["opponentInputHash"])
        user = self.part("User")
        user["League"]["Current"].update(Id=user["League"]["Current"]["Id"]-10, PlacementGames=4)
        self.write_part("User", user)
        rollover = self.action("heartbeat")["league"]["current"]
        self.assertEqual(rollover["placementGames"], 0)
        self.assertFalse(rollover["joined"])
        self.shift_clock(RoundStart=60)
        bucket.deny = True
        self.action("finish", 503, replay=json.dumps(replay))
        self.assertEqual(self.part("User")["League"]["Current"]["PlacementGames"], 1)
        self.assertFalse(self.part("User")["Ranked"])
        self.action("open")
        bucket.deny = False
        league = self.action("open")["league"]
        self.assertEqual(league["current"]["placementGames"], 1)
        self.assertEqual(league["history"], [])
        self.assertEqual(league["tutorialGames"], 3)
        self.assertEqual(bucket.puts, 1)

    def test_ranked_rounds(self):
        """개인 기록 상대와 승·무·패, 재전송과 무료 재도전을 실제 전투로 검사한다."""
        core = SERVER.parent / "Client/Tests/PuzzleCore"
        subprocess.run(["dotnet", "build", "--nologo", "-p:NuGetAudit=false"], cwd=core, check=True)
        self.action("open")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        self.action("finish", replay=json.dumps(self.solo("first")))
        self.assertEqual(self.action("lobby")["puzzleGold"], FIRST_GOLD)
        self.placed_account()
        lives = self.get("identity")["lives"]
        for number, (make, delta, points) in enumerate(((self.played, 25, 1125), (self.played, 0, 1125),
                                                         (self.solo, -10, 1115)), 1):
            opponent = json.loads(self.get("replays")["records"][0])
            pair = [make(f"ranked-{number}"), opponent]
            replay = json.loads(subprocess.check_output(
                ["dotnet", str(core / "bin/Debug/net10.0/PuzzleCore.dll"), "--league-match"],
                input=json.dumps(pair), text=True))
            self.action("enter", opponent=replay["opponentInputHash"])
            self.shift_clock(RoundStart=60)
            request = dict(replay=json.dumps(replay), requestId=uuid.uuid4().hex,
                           revision=self.get("identity")["revision"])
            self.action("finish", 412, data="0" * 64, **request)
            result = self.action("finish", **request)
            current = result["league"]["current"]
            self.assertEqual((current["games"], current["points"]), (number, points))
            self.assertEqual(result["leagueChange"]["delta"], delta)
            self.assertEqual(result["leagueChange"]["season"], current["id"])
            self.assertEqual(result["pendingPuzzleGold"], FIRST_GOLD)
            again = self.action("finish", data="0" * 64, **request)
            self.assertEqual(again["league"], result["league"])
            self.assertEqual(again["pendingPuzzleGold"], FIRST_GOLD)
            self.assertEqual(again["user"]["revision"], result["user"]["revision"])
            self.assertEqual(self.action("retry")["pendingPuzzleGold"], FIRST_GOLD)
            self.shift_clock(RoundStart=60)
            replay["recordId"] = f"retry-{number}"
            retry = self.action("finish", replay=json.dumps(replay))
            self.assertEqual(retry["league"]["current"], current)
            self.assertIsNone(retry["leagueChange"])
            self.assertEqual(retry["pendingPuzzleGold"], FIRST_GOLD + RETRY_GOLD)
            lobby = self.action("lobby")
            self.assertEqual(lobby["pendingPuzzleGold"], 0)
            self.assertEqual(lobby["puzzleGold"], FIRST_GOLD + RETRY_GOLD)
            self.assertEqual(lobby["user"]["lives"], lives - number)
        self.assertEqual((current["wins"], current["draws"]), (1, 1))

    def test_league_divisions_and_rewards(self):
        """7개 티어의 다섯 단계와 승급 직전 점수, 최상위 초과 점수의 정산을 확인한다."""
        opened = self.action("open")
        rules = opened["leagueRules"]
        divisions = ["V", "IV", "III", "II", "I"]
        self.assertEqual(rules["divisions"], divisions)
        self.assertEqual((rules["start"], rules["step"], len(rules["tiers"])), (1100, 100, 7))
        self.assertEqual([tier["dia"] for tier in rules["tiers"]], [50, 100, 300, 500, 700, 900, 1500])
        for index, tier in enumerate(rules["tiers"]):
            self.assertEqual(set(tier), {"name", "dia"})
            for offset, division in enumerate(divisions):
                points = 1100 + index * 500 + offset * 100
                with self.subTest(points=points):
                    user = self.part("User")
                    current = user["League"]["Current"]
                    current.update(Id=current["Id"] - 10, Joined=True, PlacementGames=5, Games=1,
                                   Points=points, Peak=points + 99 if points < 4500 else 9999)
                    user["League"]["History"] = []
                    self.write_part("User", user)
                    closed = self.action("open")["league"]["history"][0]
                    expected = tier["name"] + " " + division
                    self.assertEqual((closed["rank"], closed["peakRank"]), (expected, expected))
                    self.assertEqual(closed["reward"], tier)

    def test_previous_season_keeps_rules_after_deployment(self):
        """같은 시즌의 등급표와 이월률은 서버를 갱신하고 늦게 복귀해도 유지한다."""
        self.action("open")
        user = self.part("User")
        # 단계 목록을 저장하지 않던 버전에서 시작한 시즌을 복원한다.
        user["League"]["Rules"].pop("Divisions")
        user["League"]["Current"].update(Points=1800, Peak=2400, Games=40, Wins=31)
        self.write_part("User", user)
        opened = self.action("open")
        self.assertEqual(opened["leagueRules"]["divisions"], ["III", "II", "I"])
        app = self.copy_test_app("updated")
        path = app / "Rules/league.json"
        rules = json.loads(path.read_text(encoding="utf-8-sig"))
        rules["Tiers"][2]["Dia"] = 350
        rules.update(CarryPercent=50, Step=200)
        path.write_text(json.dumps(rules), encoding="utf-8")
        self.start_server(app / DLL.name)
        same = self.action("open")
        self.assertEqual(same["leagueRules"], opened["leagueRules"])
        self.assertEqual(same["user"]["leagueRank"], "Gold II")
        user = self.part("User")
        closed = user["League"]["Current"]["Id"] - 10
        user["League"]["Current"]["Id"] = closed
        self.write_part("User", user)
        result = self.action("heartbeat", allowUnchanged=True)
        self.assertEqual(result["user"]["revision"], same["user"]["revision"] + 1)
        self.assertEqual(result["leagueRules"]["step"], 200)
        self.assertEqual(result["leagueRules"]["divisions"], ["V", "IV", "III", "II", "I"])
        self.assertEqual(result["league"]["current"]["points"], 1625)
        previous = result["league"]["history"][0]
        self.assertEqual((previous["rank"], previous["reward"]["dia"]), ("Gold II", 300))
        paid = self.action("leagueClaim", first=closed)
        self.assertEqual(paid["user"]["freeDia"], self.player["freeDia"] + 300)
        self.assertEqual(paid["user"]["freeGold"], self.player["freeGold"])

    def test_legacy_unclaimed_season_pays_only_diamonds(self):
        """구형 보상표와 미수령분은 다이아만 지급하고 과거 거래의 실제 지급량은 유지한다."""
        current = self.action("open")["league"]["current"]
        closed = current["id"] - 10
        user = self.part("User")
        user["League"]["Current"].update(Id=closed, Points=2400, Peak=2400, Games=1)
        user["League"]["Rules"]["Tiers"][2].update(Gold=10000, Sand=15)
        self.write_part("User", user)
        self.action("open")
        user = self.part("User")
        user["League"]["History"][0]["Reward"].update(Gold=10000, Sand=15, Dia=275)
        self.write_part("User", user)
        before = self.get("cards")["inventory"]
        snapshot = self.action("open")["league"]["history"][0]
        self.assertEqual(snapshot["reward"], {"name": "Gold", "dia": 275})
        paid = self.action("leagueClaim", first=closed)
        self.assertEqual(paid["user"]["freeDia"], self.player["freeDia"] + 275)
        self.assertEqual(paid["user"]["freeGold"], self.player["freeGold"])
        self.assertEqual(self.get("cards")["inventory"], before)
        recent = self.part("Recent")
        recent[-1]["SeasonReward"].update(Gold=10000, Sand=15)
        self.write_part("Recent", recent)
        self.assertEqual(self.get("history")["events"][-1]["seasonReward"],
                         dict(name="Gold", dia=275, gold=10000, sand=15))

    def test_season_rollover_and_claim(self):
        opened = self.action("open")
        current = opened["league"]["current"]
        self.assertEqual(opened["league"]["history"], [])
        self.assertGreater(opened["leagueEndsAtUtc"], opened["user"]["serverUtc"])
        self.action("leagueClaim", 422, first=current["id"])
        user = self.part("User")
        # 접속하지 않은 여러 분기를 건너뛴다. 최고 등급과 마감 등급은 다르다.
        closed = current["id"] - 20
        user["League"]["Current"].update(Id=closed, Points=2400, Peak=3100, Games=40, Wins=31)
        self.write_part("User", user)
        before = self.get("cards")["inventory"]
        defense = self.get("progress")["defense"]
        next_season = self.action("open")
        self.assertIsNone(next_season["user"].get("leagueRank"))
        self.assertFalse(next_season["league"]["current"]["joined"])
        league = next_season["league"]
        self.assertEqual(league["current"]["points"], 2075)
        self.assertEqual(league["current"]["games"], 0)
        self.assertEqual(len(league["history"]), 1)
        self.assertEqual(league["history"][0]["rank"], "Gold II")
        self.assertEqual(league["history"][0]["peakRank"], "Diamond V")
        self.assertFalse(league["history"][0]["claimed"])
        revision = self.get("identity")["revision"]
        request = dict(first=closed, requestId=uuid.uuid4().hex, revision=revision)
        paid = self.action("leagueClaim", **request)
        self.assertTrue(paid["league"]["history"][0]["claimed"])
        self.assertEqual(paid["user"]["freeGold"], self.player["freeGold"])
        self.assertEqual(paid["user"]["freeDia"], self.player["freeDia"] + 300)
        self.assertEqual(paid["allCardPoint"], before["AllCardPoint"])
        self.stop_server()
        self.start_server()
        self.assertEqual(self.action("leagueClaim", **request)["user"]["revision"], revision + 1)
        self.action("leagueClaim", 409, **dict(request, first=closed - 10))
        self.action("leagueClaim", 422, first=closed)
        self.assertEqual(self.get("cards")["inventory"], dict(before, AllCardPoint=paid["allCardPoint"]))
        self.assertEqual(self.get("progress")["defense"], defense)
        self.assertEqual(self.get("identity")["paidDia"], self.player["paidDia"])
        self.assertEqual(self.get("history")["events"][-1]["seasonReward"], {"name": "Gold", "dia": 300})
        self.assertEqual(self.action("open")["league"], paid["league"])

    def test_season_claim_atomic_and_concurrent(self):
        current = self.action("open")["league"]["current"]
        closed = current["id"] - 10
        user = self.part("User")
        user["League"]["Current"].update(Id=closed, Games=1)
        user["FreeDia"] = 2**64 - 1 - user["PaidDia"]
        self.write_part("User", user)
        self.action("heartbeat")
        self.action("leagueClaim", 422, first=closed)
        self.assertEqual(self.get("identity")["freeGold"], self.player["freeGold"])
        user = self.part("User")
        self.assertFalse(user["League"]["History"][0]["Claimed"])
        user["FreeDia"] = 0
        self.write_part("User", user)
        revision = self.get("identity")["revision"]
        command = dict(uid=self.player["uid"], requestId=uuid.uuid4().hex, revision=revision,
                       kind="leagueClaim", first=closed, data=data_version())
        with ThreadPoolExecutor(2) as pool:
            results = list(pool.map(lambda _: self.request("/user/actions", "POST", command), range(2)))
        self.assertEqual([status for status, _, _ in results], [200, 200])
        self.assertEqual(self.get("identity")["revision"], revision + 1)
        self.assertEqual(self.get("identity")["freeGold"], self.player["freeGold"])
        self.assertEqual(self.get("identity")["freeDia"], 50)
        self.assertEqual(self.get("cards")["inventory"]["AllCardPoint"], 0)
        self.assertEqual([e["kind"] for e in self.get("history")["events"]].count("leagueClaim"), 1)

    def test_season_legacy_and_unplayed(self):
        self.action("open")
        user = self.part("User")
        for key in ("League", "Ranked", "Change"):
            user.pop(key)
        self.write_part("User", user)
        self.action("open")
        user = self.part("User")
        user["League"]["Current"]["Id"] -= 10
        self.write_part("User", user)
        self.assertEqual(self.action("heartbeat")["league"]["history"], [])
        self.action("enter")
        self.shift_clock(RoundStart=60)
        legacy_solo = self.action("finish", replay=json.dumps(self.solo("legacy_solo")))
        self.assertEqual(legacy_solo["league"]["current"]["games"], 0)
        self.assertIsNone(legacy_solo["leagueChange"])
        self.action("retry")
        self.assertFalse(self.part("User")["Ranked"])

    def test_active_round_time(self):
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, HighestClearedStage=1,
                     HasWaveProgress=True, IdleWaveSeconds=18)
        self.action("open", legacyBoard=json.dumps(board))
        self.action("enter")
        self.set_idle_rate(18)
        replay = json.dumps(self.played("active"))
        for delay in (90, 9 * 3600):
            self.action("pause")
            self.shift_clock(RoundStart=delay, AwaySince=delay, LastSeen=delay, IdleSince=delay)
            self.action("finish", 422, replay=replay)
            resumed = self.action("resume")
            self.assertGreaterEqual(resumed["idleWaves"], 5)
            self.action("resume")
            self.action("finish", 422, replay=replay)
        self.shift_clock(RoundStart=60)
        self.action("finish", replay=replay)
        self.assertEqual(self.action("lobby")["puzzleGold"], FIRST_GOLD)

    def test_round_states_and_fingerprints(self):
        self.action("open")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        record = self.solo("solo")
        revision = self.get("identity")["revision"]
        for change in [dict(timeLimit=90, frameCount=4500), dict(frameCount=2999), dict(frameCount=3001),
                       dict(opponentRecordId="other"), dict(ruleFingerprint="0" * 64),
                       dict(ruleFingerprint="f" * 32), dict(ruleFingerprint=None)]:
            self.action("finish", 422, replay=json.dumps(dict(record, **change)))
        self.assertEqual(self.get("identity")["revision"], revision)
        self.action("finish", replay=json.dumps(record))
        for kind in ("draw", "place", "enter", "motion", "tick"):
            self.action(kind, 422, first=0, second=86)
        self.action("heartbeat")
        self.assertEqual(self.action("retry")["user"]["lives"], 4)
        self.action("finish", 422, replay=json.dumps(self.solo("retry")))
        self.action("lobby")
        self.action("place", first=0, second=86)
        self.action("retry", 422)

    def test_leave_unfinished_round(self):
        """도움말에서 나가면 직전 완주만 보존하고 현재 판의 보상과 무료 재도전을 막는다."""
        self.action("open")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        self.action("finish", replay=json.dumps(self.played("completed")))
        records = self.get("replays")["records"]
        self.assertEqual(len(records), 1)
        self.assertEqual(self.action("retry")["user"]["lives"], 4)
        # 재도전 도중 나가도 앞서 완주한 판의 미정산 보상은 한 번 지급한다.
        self.assertEqual(self.action("lobby")["puzzleGold"], FIRST_GOLD)
        entry = self.action("enter")["user"]
        self.assertEqual(entry["lives"], 3)
        # 도움말을 오래 읽어 실제 시간이 제한 시간을 넘어도 완주 요청 없이는 정산하지 않는다.
        self.shift_clock(RoundStart=210)
        self.action("heartbeat")
        result = self.action("lobby")
        self.assertEqual(result["puzzleGold"], 0)
        self.assertEqual(result["user"]["fullAtUtc"], entry["fullAtUtc"])
        self.action("finish", 422, replay=json.dumps(self.solo("abandoned")))
        self.action("retry", 422)
        self.assertEqual(self.get("replays")["records"], records)
        events = self.get("history")["events"]
        self.assertEqual([e["recordId"] for e in events if e["kind"] == "finish"], ["completed"])
        self.assertEqual(self.action("enter")["user"]["lives"], 2)

    def test_replay_migration(self):
        record = self.solo("old")
        self.action("open", legacyRecords=[json.dumps(dict(record, ruleFingerprint="a" * 32))])
        for _ in range(2):
            self.action("open")
            migrated = json.loads(self.get("replays")["records"][0])
            matches = [self.get("replays?match=1") for _ in range(3)]
            self.assertEqual({json.loads(item["records"][0])["puzzleType"] for item in matches}, {1, 2, 3})
            match = next(item for item in matches if json.loads(item["records"][0])["puzzleType"] == 3)
            self.assertEqual(json.loads(match["records"][0]), migrated)
            self.assertEqual(match["opponent"]["nickname"], self.player["nickname"])
            snapshot = self.get("snapshot")
            self.assertEqual(snapshot.pop("records"), match["records"])
            self.assertEqual(self.get("snapshot?replays=0"), snapshot)
            self.assertEqual(migrated["ruleFingerprint"], record["ruleFingerprint"])
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["Records"] = [json.dumps(dict(record, ruleFingerprint="0" * 64))]
        path.write_text(json.dumps(data))
        self.action("open")
        self.assertEqual(self.get("replays")["records"], [])
        self.assertEqual(self.get("replays?match=1")["opponent"]["nickname"], "CPU")

    def test_local_match_rotation(self):
        """구버전 계정의 완주 이력만 남아도 세 모드를 제공하고 연습 기록은 개인 기록에 넣지 않는다."""
        self.action("open")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        self.action("finish", replay=json.dumps(self.solo("completed")))
        self.action("lobby")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data.pop("HasCompletedBattle")
        data["Records"] = [json.dumps(dict(self.solo("completed"), ruleFingerprint="f" * 64))]
        path.write_text(json.dumps(data))
        self.action("open")
        identity = self.get("identity")
        previous = None
        for _ in range(3):
            modes = set()
            for _ in range(3):
                response = self.get("replays?match=1")
                self.assertEqual(len(response["records"]), 1)
                record = json.loads(response["records"][0])
                self.assertEqual(response["opponent"]["nickname"], "CPU")
                self.assertEqual(record["frameCount"], 3000)
                self.assertGreater(record["finalScore"], 0)
                self.assertTrue(record["inputs"] and record["inputEnds"] and record["playerDefense"]["Cards"])
                self.assertNotEqual(previous, record["puzzleType"])
                previous = record["puzzleType"]
                modes.add(previous)
            self.assertEqual(modes, {1, 2, 3})
        self.assertEqual(self.get("replays")["records"], [])
        self.assertEqual(self.get("snapshot")["records"], [])
        self.action("enter", 422, opponent="0" * 64)
        self.assertEqual(self.get("identity")["revision"], identity["revision"])
        self.assertEqual(self.get("identity")["lives"], identity["lives"])
        self.action("enter", opponent=record["recordId"])
        self.assertEqual(json.loads(self.part("User")["Opponent"]), record)
        self.assertEqual(self.get("identity")["lives"], identity["lives"] - 1)

    def test_routes_and_snapshot(self):
        self.assertEqual(self.request("/user/snapshot")[0], 409)
        self.assertTrue(self.action("open")["supportsSnapshot"])
        self.action("place", first=0, second=86)
        snapshot = self.get("snapshot")
        self.assertEqual(snapshot, self.get("cards") | self.get("progress") | self.get("replays"))
        for name in ("identity", "cards", "history", "replays", "progress", "snapshot"):
            self.assertEqual(self.get(name).keys(), self.get(name.upper() + "/").keys())

    def test_parallel_requests(self):
        self.action("open")
        count = len(self.get("cards")["inventory"]["Cards"])
        cmd = dict(uid=self.player["uid"], revision=1, kind="draw", data=data_version())

        def request(index):
            if index % 2:
                return self.request("/user/actions", "POST", dict(cmd, requestId=uuid.uuid4().hex))[0]
            snapshot = self.get("snapshot")
            self.assertEqual(len(snapshot["inventory"]["Cards"]), count + snapshot["revision"] - 1)
            return 0

        with ThreadPoolExecutor(max_workers=6) as pool:
            statuses = list(pool.map(request, range(24)))
        self.assertEqual((statuses.count(200), statuses.count(409)), (1, 11))

    def test_history_archive(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["Events"] = [dict(data["Events"][0], Revision=i + 1) for i in range(515)]
        data["Events"][0].update(Kind="finish", RecordId="archived")
        data["Revision"] = 515
        path.write_text(json.dumps(data))
        # 진행 파일 교체가 실패하면 새 이력 묶음이 보이지 않아야 한다.
        blocked = path.with_suffix(".json.next")
        blocked.mkdir()
        self.action("motion", 503)
        self.assertEqual(len(self.get("history")["events"]), 515)
        blocked.rmdir()
        self.action("motion")
        saved = json.loads(path.read_text())
        self.assertEqual((saved["HistoryPages"], len(self.part("Recent"))), (2, 4))
        self.stop_server()
        self.start_server()
        events = self.get("history")["events"]
        self.assertEqual([e["revision"] for e in events], list(range(1, 517)))
        for offset in (0, 254, 511, 512, 516, 1000):
            self.assertEqual(self.get(f"history?offset={offset}&limit=5")["events"], events[offset:offset + 5])
        for query in ("offset=-1", "limit=0", "limit=1001"):
            self.assertEqual(self.request("/user/history?" + query)[0], 400)
        self.action("open")
        self.assertEqual(self.get("replays?match=1")["opponent"]["nickname"], "CPU")
        self.action("enter")
        self.shift_clock(RoundStart=60)
        self.action("finish", 422, replay=json.dumps(self.solo("archived")))
        self.action("finish", replay=json.dumps(self.played("new")))
        self.assertEqual(self.action("lobby")["puzzleGold"], FIRST_GOLD)

    def test_incompatible_import(self):
        self.action("open", 422, legacyBoard="{")
        self.assertEqual(self.get("identity")["revision"], 0)
        stale = dict(self.solo("old"), stageJson="{}", finalScore=123456)
        self.action("open", legacyRecords=[json.dumps(stale)])
        self.assertEqual(self.get("replays")["records"], [])
        self.assertEqual(self.get("identity")["lives"], 5)

    def test_round_history_and_settlement(self):
        self.action("open")
        self.action("enter")
        for record_id, status in (("a", 200), ("b", 200), ("a", 422)):
            # 임시 계정에서만 시작 시각을 당겨 실제 60초 대기 없이 전체 재생을 검사한다.
            self.shift_clock(RoundStart=60)
            self.action("finish", status, replay=json.dumps(self.played(record_id)))
            if status == 200:
                self.action("retry")
        self.action("pause")
        self.assertEqual(self.action("resume")["puzzleGold"], 0)
        self.assertEqual(self.action("lobby")["puzzleGold"], FIRST_GOLD + RETRY_GOLD)
        self.assertEqual(self.action("lobby")["puzzleGold"], 0)
        events = self.get("history")["events"]
        self.assertEqual([e["recordId"] for e in events if e["kind"] == "finish"], ["a", "b"])

    def copy_test_app(self, folder):
        """공용 규칙 파일을 바꾸지 않고 실행할 수 있는 서버 복사본을 만든다."""
        self.stop_server()
        app = self.root / folder
        shutil.copytree(DLL.parent / "Rules", app / "Rules")
        for name in ("PuzzleGame.Server.deps.json", "PuzzleGame.Server.runtimeconfig.json"):
            shutil.copyfile(DLL.parent / name, app / name)
        for library in DLL.parent.glob("*.dll"):
            shutil.copyfile(library, app / library.name)
        return app

    def test_board_resize(self):
        app = self.copy_test_app("BoardSize")
        self.rules_root = app / "Rules"
        path = self.rules_root / "LobbyStageRules.xml"
        table = ElementTree.parse(path)
        table.find("DefenseBoard").attrib.update(width="30", height="15")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        # 이전 20열 저장본의 7열 5행은 새 전장에서도 같은 위치에 있어야 한다.
        cards = [dict(UnitKey="Rabbit", Cell=86, RemainingHealth=9, DefenseGrowth=1),
                 dict(UnitKey="Rabbit", Cell=-1),
                 dict(UnitKey="Rabbit", Cell=-1, AttackGrowth=2),
                 dict(UnitKey="Rabbit", Cell=-1),
                 dict(UnitKey="Rabbit", Cell=-1)]
        legacy = dict(Version=2, Cards=cards, HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(legacy))
        state = self.get("snapshot")
        defense = state["defense"]
        self.assertEqual((defense["Version"], defense["BoardWidth"], defense["BoardHeight"]), (3, 30, 15))
        self.assertEqual(state["inventory"]["Cards"][0]["Cell"], 126)
        for cell in [239, 420, 447, 449, 450]:
            self.action("place", 422, first=1, second=cell)
        # 마지막 배치 칸, 축소 후 출구, 열만 넘는 칸, 행만 넘는 칸에 각각 배치한다.
        placements = [446, 139, 80, 424]
        for index, cell in enumerate(placements, start=1):
            self.action("place", first=index, second=cell)
        self.assertEqual(self.get("progress")["defense"]["Monsters"][0]["Cell"], 210)
        self.stop_server()
        self.start_server(app / DLL.name)
        self.action("open")
        expanded = self.get("cards")["inventory"]["Cards"]
        self.assertEqual([card["Cell"] for card in expanded], [126, *placements])
        self.assertEqual((expanded[0]["DefenseGrowth"], expanded[2]["AttackGrowth"]), (1, 2))
        # 축소해도 범위 밖 카드는 잃지 않고, 기존 배치와 몬스터는 원래 행·열로 돌아온다.
        self.stop_server()
        self.rules_root = DATA
        self.start_server()
        self.action("open")
        state = self.get("snapshot")
        restored = state["inventory"]["Cards"]
        self.assertEqual([card["Cell"] for card in restored], [86, -1, -1, -1, -1])
        self.assertEqual((restored[0]["DefenseGrowth"], restored[2]["AttackGrowth"]), (1, 2))
        self.assertEqual(state["defense"]["Monsters"][0]["Cell"], 140)
        self.action("open")
        self.assertEqual(self.get("cards")["inventory"]["Cards"], restored)

    def test_mixed_idle_rewards(self):
        app = self.copy_test_app("MixedTest")
        path = app / "Rules/LobbyStageRules.xml"
        table = ElementTree.parse(path)
        mixed = {"freeGold": 9, "paidGold": 3, "freeDia": 4, "paidDia": 2,
                 "lives": 1, "all_CardPoint": 6, "cardPoint/Rabbit": 2}
        # 1분에 한 웨이브로 쌓여 1시간이면 정확히 한 번 받도록 맞춘다.
        table.find("Stages")[0].set("idleWaves", "60")
        table.find("Stages")[0].set("idleReward", " ".join(f"{k}:{v}" for k, v in mixed.items()))
        table.write(path, encoding="utf-8")
        self.rules_root = app / "Rules"
        self.start_server(app / DLL.name)
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, HighestClearedStage=1,
                     HasWaveProgress=True, HasAwayBaseline=True, IdleWaveSeconds=60)
        now = self.get("identity")["serverUtc"]
        request = dict(legacyBoard=json.dumps(board), legacyClock=json.dumps(dict(SinceUtc=0, TotalSeconds=3600)),
                       legacyFullAt=now + 5400, revision=0, requestId=uuid.uuid4().hex)
        opened = self.action("open", **request)
        repeated = self.action("open", **request)
        self.assertGreaterEqual(repeated["user"]["serverUtc"], opened["user"]["serverUtc"])
        repeated["user"]["serverUtc"] = opened["user"]["serverUtc"]
        self.assertEqual(repeated, opened)
        # 자리를 비운 동안에는 웨이브만 쌓이고, 수령해야 재화가 들어온다.
        self.assertEqual((opened["rewards"], opened["idleWaves"]), ([], 0))
        self.set_idle_rate(60)
        self.shift_clock(IdleSince=3600)
        self.assertEqual(self.action("idle")["idleWaves"], 60)
        self.assertEqual(self.get("cards")["inventory"]["AllCardPoint"], 0)
        receipt = self.action("claim")
        expected = [dict(currency=i, amount=v) for i, v in enumerate(mixed.values(), 1)]
        expected[-1]["unitKey"] = "Rabbit"
        self.assertEqual((receipt["rewards"], receipt["idleWaves"]), (expected, 0))
        self.assertEqual(self.get("history")["events"][-1]["idleRewards"], receipt["rewards"])
        self.action("claim", 422)
        user = self.get("identity")
        self.assertEqual([user[k] for k in ("freeGold", "paidGold", "freeDia", "paidDia")], [132, 7, 60, 9])
        self.assertEqual((user["lives"], user["fullAtUtc"]), (3, now + 3600))
        cards = self.get("cards")["inventory"]
        self.assertEqual(cards["AllCardPoint"], 6)
        self.assertEqual(cards["CardPoints"], [dict(UnitKey="Rabbit", Amount=2)])
        self.action("upgrade", first=0, second=0)
        self.assertEqual(self.get("cards")["inventory"]["CardPoints"][0]["Amount"], 0)

        # 무료·유료 다이아를 합친 한 회분(6개)이 들어가지 않으면 다른 재화도 지급하지 않는다.
        state = self.part("User")
        state["FreeDia"] = 2**64 - 1 - state["PaidDia"] - 5
        self.write_part("User", state)
        self.shift_clock(IdleSince=3600)
        preview = self.action("idle")
        self.assertEqual(preview["idlePreview"], [])
        self.action("claim", 422)
        self.assertEqual(self.get("identity")["freeGold"], user["freeGold"])
        self.assertEqual(self.action("idle")["idleWaves"], 60)

    def test_life_overflow_and_recharge(self):
        """충전 중 받은 보상이 한도를 넘으면 재접속 뒤에도 초과분부터 소모한다."""
        app = self.copy_test_app("LifeRewards")
        self.rules_root = app / "Rules"
        path = self.rules_root / "LobbyStageRules.xml"
        table = ElementTree.parse(path)
        table.find("Stages")[0].set("idleWaves", "60")
        table.find("Stages")[0].set("idleReward", "lives:3")
        table.write(path, encoding="utf-8")
        self.start_server(app / DLL.name)
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, HighestClearedStage=1,
                     HasWaveProgress=True, HasAwayBaseline=True, IdleWaveSeconds=60)
        opened = self.action("open", legacyBoard=json.dumps(board), legacyFullAt=self.get("identity")["serverUtc"] + 600,
                             legacyClock=json.dumps(dict(SinceUtc=0, TotalSeconds=3600)))
        self.assertEqual(opened["user"]["lives"], 4)
        self.set_idle_rate(60)
        self.shift_clock(IdleSince=3600)
        old = self.part("User")
        old.pop("ExtraLives", None)
        self.write_part("User", old)
        receipt = self.action("claim")
        self.assertEqual(receipt["rewards"], [dict(currency=5, amount=3)])
        self.assertEqual(self.part("User")["ExtraLives"], 2)
        self.assertEqual(self.get("history")["events"][-1]["lives"], 7)
        self.stop_server()
        self.start_server(app / DLL.name)
        for remaining in (7, 6, 5):
            user = self.get("identity")
            self.assertEqual((user["lives"], user["nextLifeAtUtc"]), (remaining, 0))
            self.assertEqual(self.action("enter")["user"]["lives"], remaining - 1)
            self.action("lobby")
        user = self.get("identity")
        self.assertEqual(user["lives"], 4)
        self.assertEqual(user["nextLifeAtUtc"], user["fullAtUtc"])
        self.assertGreater(user["nextLifeAtUtc"] - user["serverUtc"], 1790)

    def test_idle_uint64_limit_keeps_unpaid_waves(self):
        """황금 모래 한 개만 들어갈 때 한 회만 지급하고 나머지 두 회는 보존한다."""
        limit = 2**64 - 1
        row = ElementTree.parse(DATA / "LobbyStageRules.xml").find("Stages")[0]
        waves = int(row.get("idleWaves"))
        self.action("open")
        data = self.legacy_account()
        data["Board"].update(Stage=2, HighestClearedStage=1, IdleWaveSeconds=60,
                             IdleWaves=3 * waves, AllCardPoint=limit - 1)
        (self.root / "App_Data/progress.json").write_text(json.dumps(data))
        self.assertEqual(self.action("idle")["idlePreview"], [dict(currency=6, amount=1)])
        receipt = self.action("claim")
        self.assertEqual((receipt["allCardPoint"], receipt["idleWaves"]), (limit, 2 * waves))
        self.action("claim", 422)
        self.assertEqual(self.action("idle")["idleWaves"], 2 * waves)
        inventory = self.part("Inventory")
        inventory["AllCardPoint"] -= 2
        self.write_part("Inventory", inventory)
        paid = self.action("claim")
        self.assertEqual((paid["allCardPoint"], paid["idleWaves"]), (limit, 0))

    def test_idle_all_card_point_by_stage(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        total = 0
        stages = ElementTree.parse(DATA / "LobbyStageRules.xml").find("Stages")
        for stage, hours in ((0, 1), (1, 1), (5, 1), (6, 1), (9, 1), (10, 1), (10, 12)):
            # 한 시간에 그 단계의 웨이브 수를 조금 넘게 쌓아 시간당 한 번 받도록 맞춘다. 한 번에 최대 8시간만 인정한다.
            row = stages[max(stage, 1) - 1]
            waves = int(row.get("idleWaves"))
            seconds = 3600 // waves
            expected = 0 if stage == 0 else int(row.get("idleReward").split(":")[1]) * min(hours, 8)
            with self.subTest(stage=stage, hours=hours):
                self.action("pause")
                data = self.legacy_account()
                data["Board"]["Stage"] = stage + 1
                data["Board"]["HighestClearedStage"] = stage
                data["Board"]["IdleWaveSeconds"] = seconds
                # 앞 단계에서 남은 웨이브와 초가 다음 단계 횟수에 섞이지 않게 비운다.
                data["Board"]["IdleWaves"] = 0
                data["Board"]["IdleRemainder"] = 0
                data["AwaySince"] -= hours * 3600
                data["IdleSince"] = data["AwaySince"]
                path.write_text(json.dumps(data))
                resumed = self.action("resume")
                self.assertEqual(resumed["rewards"], [])
                self.assertEqual(resumed["idleWaves"] // waves, min(hours, 8) if stage else 0)
                if not expected:
                    self.action("claim", 422)
                    continue
                receipt = self.action("claim")
                grants = [dict(currency=6, amount=expected)]
                self.assertEqual(receipt["rewards"], grants)
                self.assertEqual(self.get("history")["events"][-1]["idleRewards"], grants)
                total += expected
                self.assertEqual(receipt["allCardPoint"], total)
                self.assertEqual(self.get("cards")["inventory"]["AllCardPoint"], total)
                self.assertEqual(receipt["user"]["freeGold"], self.player["freeGold"])
                self.action("claim", 422)

    def set_idle_rate(self, seconds):
        """검증한 클리어 당시의 웨이브 시간을 서버 저장본에 설정한다."""
        defense = self.part("Defense")
        defense["Board"]["IdleWaveSeconds"] = seconds
        self.write_part("Defense", defense)

    def test_session_read_does_not_commit(self):
        """대전 중 정기 조회는 진행 번호와 저장 파일, 입장 거래의 재전송 결과를 유지한다."""
        self.assertEqual(self.request("/user/session")[0], 409)
        opened = self.action("open")
        request = dict(revision=opened["user"]["revision"], requestId=uuid.uuid4().hex)
        entered = self.action("enter", **request)
        root = self.root / "App_Data"
        before = {p: (p.stat().st_mtime_ns, p.read_bytes()) for p in root.glob("*.json")}
        for _ in range(2):
            status, headers, body = self.request("/user/session")
            self.assertEqual((status, headers["Cache-Control"]), (200, "no-store"))
            check = json.loads(body)
            self.assertEqual(set(check), {"uid", "revision", "serverUtc", "dataVersion", "idleWaves"})
            self.assertEqual((check["uid"], check["revision"], check["dataVersion"]),
                             (self.player["uid"], entered["user"]["revision"], data_version()))
            self.assertGreaterEqual(check["serverUtc"], entered["user"]["serverUtc"])
        self.assertEqual(before, {p: (p.stat().st_mtime_ns, p.read_bytes()) for p in root.glob("*.json")})
        repeated = self.action("enter", **request)
        self.assertEqual(repeated["user"]["lives"], entered["user"]["lives"])
        self.assertEqual(repeated["user"]["revision"], check["revision"])
        self.write(dict(self.player, uid="other"))
        self.assertEqual(self.request("/user/session")[0], 503)

    def test_heartbeat_and_snapshot_idle_clock(self):
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, HighestClearedStage=1, HasWaveProgress=True)
        opened = self.action("open", legacyBoard=json.dumps(board))
        self.set_idle_rate(10)
        self.shift_clock(IdleSince=3600, LastSeen=3600)
        session = self.get("session")
        self.assertEqual(session["revision"], opened["user"]["revision"])
        self.assertGreaterEqual(session["idleWaves"], 360)
        check = self.action("heartbeat", allowUnchanged=True)
        self.assertEqual(check["user"]["revision"], opened["user"]["revision"])
        self.assertGreaterEqual(check["idleWaves"], 360)
        for query in ("progress", "snapshot?replays=0"):
            snapshot = self.get(query)
            self.assertEqual(snapshot["revision"], check["user"]["revision"])
            self.assertGreaterEqual(snapshot["defense"]["IdleWaves"], check["idleWaves"])

    def test_idle_session_and_away_share_one_clock(self):
        """비접속 4시간과 접속 1시간, 재조회와 수령 재전송을 검증한다."""
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, HighestClearedStage=1,
                     IdleWaves=99999, IdleRemainder=300, IdleWaveSeconds=1, HasWaveProgress=True)
        opened = self.action("open", legacyBoard=json.dumps(board))
        self.assertEqual(opened["idleWaves"], 0)
        self.set_idle_rate(5)
        self.shift_clock(IdleSince=4 * 3600, LastSeen=4 * 3600)
        self.stop_server()
        self.start_server()
        self.assertEqual(self.action("open")["idleWaves"], 2880)
        self.shift_clock(IdleSince=3600)
        heartbeat = self.action("heartbeat")
        self.assertIsNone(heartbeat.get("idlePreview"))
        self.assertEqual(heartbeat["idleSince"], opened["idleSince"] - 5 * 3600)
        preview = self.action("idle")
        self.assertEqual(preview["idleSince"], heartbeat["idleSince"])
        self.assertEqual(preview["idleWaves"], 3600)
        self.assertEqual(preview["idlePreview"], [dict(currency=6, amount=5)])
        self.assertEqual(preview["allCardPoint"], 0)
        self.assertEqual(self.action("idle")["idlePreview"], preview["idlePreview"])
        self.assertEqual(self.action("pause")["idleWaves"], 3600)
        self.assertEqual(self.action("resume")["idleWaves"], 3600)
        request = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"])
        claim = self.action("claim", **request)
        self.assertEqual(claim["rewards"], preview["idlePreview"])
        self.assertEqual(claim["idleSince"], claim["actionUtc"])
        self.assertEqual(self.action("claim", **request)["allCardPoint"], 5)
        self.assertEqual(self.action("idle")["idlePreview"], [])
        self.action("claim", 422)
        self.shift_clock(IdleSince=3590)
        self.assertEqual(self.action("idle")["idlePreview"], [])
        self.shift_clock(IdleSince=10)
        self.assertEqual(self.action("claim")["allCardPoint"], 6)

    def test_defense_before_action(self):
        """서버는 변경 전 배치로만 전투를 진행하며 재시도해도 한 번만 반영한다."""
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1) for _ in range(2)], HasWaveProgress=True)
        self.action("open", legacyBoard=json.dumps(board))
        self.action("heartbeat", 422, defenseSeconds=1)
        self.action("place", first=0, second=83)
        self.shift_clock(TickAt=30)
        self.action("heartbeat", 422, defenseSeconds=61)
        self.action("idle", 422, defenseSeconds=-1)
        self.action("recall", 422, first=999, defenseSeconds=3)
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 0)
        request = dict(requestId=uuid.uuid4().hex, revision=self.get("identity")["revision"],
                       first=1, second=86, defenseSeconds=3)
        for _ in range(2):
            result = self.action("place", **request)
            self.assertEqual(result["user"]["freeGold"], self.player["freeGold"] + 3)
        self.assertEqual(self.get("progress")["defense"]["Seconds"], 3)
        self.action("place", 409, **dict(request, defenseSeconds=4))
        self.action("place", 409, **dict(request, first=0))
        self.action("place", 409, **dict(request, second=87))

    def test_one_time_import(self):
        board = dict(Version=2, Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=2, Gold=9, HasWaveProgress=True,
                     HighestClearedStage=1, HasAwayBaseline=True, AccountedAwaySeconds=20, IdleWaveSeconds=18)
        # 기기에서 가져온 시간과 웨이브는 지급에 쓰지 않고 서버에서 확인한 경과 시간만 쓴다.
        stages = ElementTree.parse(SERVER.parent / "Client/Assets/04_Resources/GameData/LobbyStageRules.xml").find("Stages")
        per = int(stages[0].get("idleWaves"))
        waves = per * 2 + 3
        clock = dict(SinceUtc=0, TotalSeconds=20 + 18 * waves)
        hourly = dict(item.split(":") for item in stages[0].get("idleReward").split())
        payouts = waves // per
        expected = [dict(currency=6, amount=int(hourly["all_CardPoint"]) * payouts)]
        args = dict(legacyBoard=json.dumps(board), legacyClock=json.dumps(clock))
        opened = self.action("open", **args)
        self.assertEqual((opened["rewards"], opened["idleWaves"]), ([], 0))
        self.action("claim", 422)
        self.set_idle_rate(18)
        self.shift_clock(IdleSince=18 * waves)
        self.assertEqual(self.action("idle")["idleWaves"], waves)
        self.assertTrue(payouts)
        received = self.action("claim")
        self.assertEqual(received["rewards"], expected)
        self.assertEqual(received["idleWaves"], 3)
        self.assertEqual(received["user"]["freeGold"], 132)
        self.action("open", 400, **args)
        self.assertEqual(self.action("open")["rewards"], [])
        self.assertEqual(self.get("history")["events"][-1]["idleRewards"], [])

    def test_data_version(self):
        # 서버와 다른 게임 데이터로 보낸 행동은 판정 전에 거절하고 계정을 만들지 않는다.
        self.assertEqual(json.loads(self.request("/health")[2])["dataVersion"], data_version())
        self.action("open", 412, data=data_version(version=0))
        self.action("open", 412, data=data_version(version=4))
        self.action("open", 412, data="0" * 64)
        self.action("open", 412, data=None)
        self.assertEqual(self.get("identity")["revision"], 0)
        self.action("open")

    def test_card_point_legacy_balance(self):
        # 기기 이관과 이전 서버 저장본을 각각 읽고 잔액이 한 번만 반영되는지 확인한다.
        board = dict(Version=2, Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=1, GoldenSand=11)
        self.assertEqual(self.action("open", legacyBoard=json.dumps(board))["allCardPoint"], 11)
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        self.assertEqual(data["Board"].pop("AllCardPoint"), 11)
        data["Board"]["GoldenSand"] = 17
        path.write_text(json.dumps(data))
        self.assertEqual(self.get("cards")["inventory"]["AllCardPoint"], 17)
        self.assertEqual(self.action("heartbeat")["allCardPoint"], 17)
        saved = self.part("Inventory")
        self.assertEqual(saved["AllCardPoint"], 17)
        self.assertNotIn("GoldenSand", saved)

    def test_card_point_scope_and_legacy_names(self):
        # 이전 저장본의 공용 포인트와 다른 카드의 개별 포인트는 합산하지 않는다.
        board = dict(Cards=[dict(UnitKey="Rabbit", Cell=-1)], Stage=1, CardPoint=4,
                     Sand=[dict(UnitKey="Rabbit", Amount=1), dict(UnitKey="Prefab/LobbyTurtle", Amount=8)])
        receipt = self.action("open", legacyBoard=json.dumps(board))
        self.assertEqual(receipt["allCardPoint"], 4)
        self.action("upgrade", 422, first=0, second=0)
        self.assertEqual(self.get("cards")["inventory"]["CardPoints"], board["Sand"])
        self.action("upgrade", first=0, second=0, option=True)
        cards = self.get("cards")["inventory"]
        self.assertEqual(cards["AllCardPoint"], 3)
        self.assertEqual(cards["CardPoints"], [dict(UnitKey="Rabbit", Amount=0), board["Sand"][1]])
        saved = self.part("Inventory")
        self.assertFalse(set(saved) & {"GoldenSand", "CardPoint", "Sand"})
        self.assertEqual(saved["CardPoints"], cards["CardPoints"])
        self.assertEqual(saved["AllCardPoint"], 3)

    def test_legacy_currency_history(self):
        self.action("open")
        path = self.root / "App_Data/progress.json"
        data = self.legacy_account()
        data["Events"][0]["IdleRewards"] = [dict(Currency="freeGold", Amount=2),
                                           dict(Currency="goldenSand", Amount=3),
                                           dict(Currency="sand/Rabbit", Amount=4),
                                           dict(Currency="cardPoint", Amount=5),
                                           dict(Currency="cardPoint/Rabbit", Amount=6)]
        path.write_text(json.dumps(data))
        self.action("heartbeat")
        self.assertEqual(self.get("history")["events"][0]["idleRewards"],
                         [dict(currency=1, amount=2), dict(currency=6, amount=3),
                          dict(currency=7, amount=4, unitKey="Rabbit"), dict(currency=6, amount=5),
                          dict(currency=7, amount=6, unitKey="Rabbit")])
        self.assertEqual(self.get("identity")["freeGold"], 123)

    def test_read_only(self):
        self.assertEqual(self.request(method="POST")[0], 405)
        self.assertEqual(self.request("/Data/player.json")[0], 404)
        self.assertEqual(self.request("/auth/login", "POST")[0], 404)


if __name__ == "__main__":
    unittest.main(verbosity=2)
