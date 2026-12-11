import json, os, re, threading, time
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

DATA = "/var/lib/cryptrap-stats/ids.json"
ONLINE_SECONDS = 300
MAX_IDS = 500000
ID_RE = re.compile(r"^[0-9a-f]{32}$")
lock = threading.Lock()
seen = {}
last_save = 0.0

def load():
    global seen
    try:
        with open(DATA) as f:
            seen = json.load(f)
    except Exception:
        seen = {}

def save():
    tmp = DATA + ".tmp"
    with open(tmp, "w") as f:
        json.dump(seen, f)
    os.replace(tmp, DATA)

class H(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def reply(self, code, obj):
        body = json.dumps(obj).encode()
        self.send_response(code)
        self.send_header("Content-Type", "application/json")
        self.send_header("Cache-Control", "no-store")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path != "/stats":
            return self.reply(404, {})
        now = time.time()
        with lock:
            online = sum(1 for t in seen.values() if now - t < ONLINE_SECONDS)
            total = len(seen)
        self.reply(200, {"online": online, "total": total})

    def do_POST(self):
        global last_save
        if self.path != "/ping":
            return self.reply(404, {})
        try:
            n = int(self.headers.get("Content-Length", "0"))
            if n <= 0 or n > 200:
                return self.reply(400, {})
            uid = json.loads(self.rfile.read(n)).get("id", "")
        except Exception:
            return self.reply(400, {})
        if not isinstance(uid, str) or not ID_RE.match(uid):
            return self.reply(400, {})
        now = time.time()
        with lock:
            if uid not in seen and len(seen) >= MAX_IDS:
                return self.reply(429, {})
            seen[uid] = now
            if now - last_save > 60:
                last_save = now
                save()
        self.reply(200, {"ok": True})

if __name__ == "__main__":
    os.makedirs(os.path.dirname(DATA), exist_ok=True)
    load()
    ThreadingHTTPServer(("127.0.0.1", 8090), H).serve_forever()
