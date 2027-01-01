"""Small single-process signaling service for Boom Remote Play. Run behind HTTPS."""
import argparse
import base64
from collections import deque
import hmac
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
import json
import os
from pathlib import Path
import secrets
import threading
import time
from urllib.parse import urlsplit

PAGE = Path(__file__).with_name("remote-play.html")
MAX_BODY = 70000
LEASE = 45
MAX_ROOMS = 128


class Rejected(Exception):
    pass


def field(data, key, limit, optional=False):
    value = data.get(key, "")
    if not isinstance(value, str) or len(value) > limit or (not optional and not value.strip()):
        raise Rejected("Invalid " + key)
    return value


def token():
    return secrets.token_urlsafe(24)


def ice_servers():
    servers = []
    if url := os.getenv("BOOM_STUN_URL"):
        servers.append({"urls": url})
    if url := os.getenv("BOOM_TURN_URL"):
        # coturn's time-limited REST credentials. The shared secret stays on the server.
        name = str(int(time.time()) + 86400) + ":" + secrets.token_hex(6)
        digest = hmac.digest(os.environ["BOOM_TURN_SECRET"].encode(), name.encode(), "sha1")
        servers.append({"urls": url, "username": name, "credential": base64.b64encode(digest).decode()})
    return servers


class Rooms:
    def __init__(self):
        self.rooms = {}
        self.lock = threading.Lock()
        self.admissions = deque()

    def request(self, data, now):
        if not isinstance(data, dict):
            raise Rejected("Expected JSON object")
        with self.lock:
            return self._handle(data, now)

    def _handle(self, data, now):
        self.expire(now)
        op = field(data, "op", 16)
        if op in ("create", "join"):
            if len(self.admissions) >= 60:
                raise Rejected("Too many attempts. Wait a minute.")
            self.admissions.append(now)
            password = field(data, "password", 64, True).encode()
            if op == "create":
                access = os.getenv("BOOM_ROOM_KEY", "")
                if not hmac.compare_digest(field(data, "access", 128, True).encode(), access.encode()):
                    raise Rejected("Check the host access key.")
                if len(self.rooms) >= MAX_ROOMS:
                    raise Rejected("Server full")
                while (code := str(100000 + secrets.randbelow(900000))) in self.rooms:
                    pass
                key = token()
                digest = hmac.digest(key.encode(), password, "sha256")
                self.rooms[code] = dict(owner=key, password=digest, guests={}, seen=now)
                return dict(code=code, key=key, ice=ice_servers())

        code = field(data, "code", 6)
        room = self.rooms.get(code)
        if op == "join":
            if not room or not hmac.compare_digest(room["password"], hmac.digest(room["owner"].encode(), password, "sha256")):
                raise Rejected("Check the room code and password.")
            guests = room["guests"]
            if len(guests) >= 8:
                raise Rejected("Waiting list full")
            uid, key = token(), token()
            guests[uid] = dict(key=key, seen=now, name=field(data, "name", 24).strip(),
                               seat=0, generation=0, offer="", answer="")
            return dict(id=uid, key=key)

        if not room:
            raise Rejected("Room closed or expired")
        key = field(data, "key", 48)
        owner = hmac.compare_digest(room["owner"].encode(), key.encode())
        guests = room["guests"]
        if owner:
            room["seen"] = now
            if op == "close":
                del self.rooms[code]
                return {}
            if op == "poll":
                return dict(guests=[dict(id=uid, name=g["name"], seat=g["seat"],
                                         generation=g["generation"], answer=g["answer"])
                                    for uid, g in guests.items()])
        uid = field(data, "id", 48)
        guest = guests.get(uid)
        if not guest or not (owner or hmac.compare_digest(guest["key"].encode(), key.encode())):
            raise Rejected("Seat released or invitation expired")
        if op == "leave":
            del guests[uid]
            return {}
        if owner and op == "admit":
            seat = data.get("seat")
            if type(seat) is not int or seat not in (2, 3, 4) or guest["seat"] or any(
                    g["seat"] == seat for g in guests.values()):
                raise Rejected("Seat unavailable")
            guest.update(seat=seat, generation=1)
            return {}
        if not owner:
            guest["seen"] = now
            if op == "poll":
                result = dict(seat=guest["seat"], generation=guest["generation"], offer=guest["offer"])
                if guest["seat"] and guest["generation"] != data.get("known"):
                    result["ice"] = ice_servers()
                return result
        if not guest["seat"] or data.get("generation") != guest["generation"]:
            raise Rejected("Stale connection")
        if op == "restart":
            guest.update(generation=guest["generation"] + 1, offer="", answer="")
        elif owner and op == "offer" and not guest["offer"]:
            guest["offer"] = field(data, "sdp", 65536)
        elif not owner and op == "answer" and guest["offer"] and not guest["answer"]:
            guest["answer"] = field(data, "sdp", 65536)
        else:
            raise Rejected("Unexpected operation")
        return {}

    def expire(self, now):
        while self.admissions and self.admissions[0] <= now - 60:
            self.admissions.popleft()
        for code, room in list(self.rooms.items()):
            if room["seen"] <= now - LEASE:
                del self.rooms[code]
                continue
            for uid, guest in list(room["guests"].items()):
                if guest["seen"] <= now - LEASE:
                    del room["guests"][uid]


class Handler(BaseHTTPRequestHandler):
    def setup(self):
        super().setup()
        self.connection.settimeout(8)

    def log_message(self, *args):
        pass

    def reply(self, status, body, mime="application/json"):
        self.send_response(status)
        self.send_header("Content-Type", mime)
        self.send_header("Content-Length", str(len(body)))
        self.send_header("Cache-Control", "no-store")
        self.send_header("X-Frame-Options", "DENY")
        self.send_header("Referrer-Policy", "no-referrer")
        self.send_header("Access-Control-Allow-Origin", "*")
        self.send_header("Access-Control-Allow-Headers", "Content-Type")
        self.send_header("Access-Control-Allow-Methods", "POST, OPTIONS")
        self.end_headers()
        self.wfile.write(body)

    def do_OPTIONS(self):
        self.reply(204, b"")

    def do_GET(self):
        if urlsplit(self.path).path == "/join":
            self.reply(200, PAGE.read_bytes(), "text/html; charset=utf-8")
        else:
            self.reply(404, b"{}")

    def do_POST(self):
        try:
            size = int(self.headers.get("Content-Length", "0"))
            if self.path != "/v1" or not 0 < size <= MAX_BODY or self.headers.get_content_type() != "application/json":
                raise ValueError()
            data = json.loads(self.rfile.read(size).decode("utf-8"))
            result = self.server.rooms.request(data, time.monotonic())
            self.reply(200, json.dumps(result).encode())
        except Rejected as error:
            self.reply(409, json.dumps(dict(error=str(error))).encode())
        except (ValueError, RecursionError):
            self.reply(400, b'{"error":"Invalid request"}')


class Server(ThreadingHTTPServer):
    def __init__(self, port):
        self.rooms = Rooms()
        super().__init__(("127.0.0.1", port), Handler)

    def service_actions(self):
        with self.rooms.lock:
            self.rooms.expire(time.monotonic())


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--port", type=int, default=7846)
    args = parser.parse_args()
    if os.getenv("BOOM_TURN_URL") and not os.getenv("BOOM_ROOM_KEY"):
        parser.error("Set BOOM_ROOM_KEY to protect TURN credentials.")
    ice_servers()
    with Server(args.port) as server:
        print(f"Boom rooms on http://127.0.0.1:{server.server_port}/join", flush=True)
        server.serve_forever()
