"""Exercise the in-memory room broker without opening any outside ports."""
import json
import os
from pathlib import Path
import runpy
import threading
import unittest
from unittest.mock import patch
from urllib.request import urlopen

api = runpy.run_path(str(Path(__file__).resolve().parents[1] / "tools/remote-rooms.py"))
Rooms, Rejected = api["Rooms"], api["Rejected"]


class RoomTests(unittest.TestCase):
    def setUp(self):
        env = patch.dict(os.environ, {key: "" for key in (
            "BOOM_STUN_URL", "BOOM_TURN_URL", "BOOM_ROOM_KEY")})
        env.start()
        self.addCleanup(env.stop)
        self.rooms = Rooms()
        self.host = self.send("create", password="test")
        self.code = self.host["code"]
        self.assertRegex(self.code, r"^[1-9][0-9]{5}$")

    def send(self, op, user=None, now=0, **data):
        packet = {"code": getattr(self, "code", ""), **(user or {}), **data, "op": op}
        return self.rooms.request(packet, now)

    def join(self, name):
        return self.send("join", password="test", name=name)

    def test_approval_and_isolation(self):
        with self.assertRaises(Rejected):
            self.send("join", name="Test", password="no")
        a, b = self.join("One"), self.join("Two")
        self.assertEqual(0, self.send("poll", a)["seat"])
        self.assertNotIn("key", self.send("poll", self.host)["guests"][0])
        for op in ("admit", "close", "leave", "poll"):
            with self.assertRaises(Rejected):
                self.send(op, b, id=a["id"], seat=2)
        for seat in (1, 5, "2", None, []):
            with self.assertRaises(Rejected):
                self.send("admit", self.host, id=a["id"], seat=seat)
        self.send("admit", self.host, id=a["id"], seat=2)
        with self.assertRaises(Rejected):
            self.send("admit", self.host, id=b["id"], seat=2)
        self.send("admit", self.host, id=b["id"], seat=3)
        self.send("leave", self.host, id=a["id"])
        with self.assertRaises(Rejected):
            self.send("poll", a)
        self.assertEqual(3, self.send("poll", b)["seat"])
        self.send("close", self.host)
        with self.assertRaises(Rejected):
            self.send("poll", b)

    def test_stale_signals(self):
        guest = self.join("One")
        self.send("admit", self.host, id=guest["id"], seat=2)
        self.send("offer", self.host, id=guest["id"], generation=1, sdp="hello")
        self.assertEqual("hello", self.send("poll", guest)["offer"])
        self.send("answer", guest, generation=1, sdp="world")
        self.assertEqual("world", self.send("poll", self.host)["guests"][0]["answer"])
        self.send("restart", guest, generation=1)
        self.assertEqual("", self.send("poll", guest)["offer"])
        self.assertEqual("", self.send("poll", self.host)["guests"][0]["answer"])
        with self.assertRaises(Rejected):
            self.send("answer", guest, generation=1, sdp="late")
        self.send("offer", self.host, id=guest["id"], generation=2, sdp="retry")
        self.assertEqual("retry", self.send("poll", guest)["offer"])

    def test_expiry_and_limits(self):
        for i in range(8):
            self.join(str(i))
        with self.assertRaises(Rejected):
            self.join("extra")
        self.send("poll", self.host, now=20)
        self.assertEqual([], self.send("poll", self.host, now=45)["guests"])
        with self.assertRaises(Rejected):
            self.send("poll", self.host, now=91)

    def test_relay_only_after_approval(self):
        with patch.dict(os.environ, BOOM_TURN_URL="turn:example.invalid", BOOM_TURN_SECRET="relay",
                        BOOM_ROOM_KEY="admin"):
            with self.assertRaises(Rejected):
                self.send("create")
            host = self.send("create", access="admin", password="test")
            self.code = host["code"]
            guest = self.join("A")
            self.assertNotIn("ice", self.send("poll", guest))
            self.send("admit", host, id=guest["id"], seat=3)
            ice = self.send("poll", guest)["ice"]
            self.assertEqual("turn:example.invalid", ice[0]["urls"])
            self.assertNotEqual("relay", ice[0]["credential"])

    def test_http(self):
        with api["Server"](0) as server:
            worker = threading.Thread(target=server.serve_forever, daemon=True)
            worker.start()
            try:
                url = f"http://127.0.0.1:{server.server_port}"
                with urlopen(url + "/join", timeout=3) as page:
                    self.assertIn(b"Join Room", page.read())
                with self.create(url) as response:
                    self.assertEqual(6, len(json.load(response)["code"]))
            finally:
                server.shutdown()
                worker.join()

    @staticmethod
    def create(url):
        from urllib.request import Request
        return urlopen(Request(url + "/v1", b'{"op":"create"}', {"Content-Type": "application/json"}), timeout=3)


if __name__ == "__main__":
    unittest.main()
