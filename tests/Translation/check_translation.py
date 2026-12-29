"""Run the real translation state machines against a local HTTP mock."""
import json
import os
from pathlib import Path
from queue import Queue
import socket
import subprocess
from threading import Event, Thread
from time import sleep
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

HERE = Path(__file__).resolve().parent
DLL = HERE / "bin/Debug/net8.0/Translation.dll"
MODEL = "translategemma:4b"
DOWNLOADS_HEADER = "X-TinyHonyakuRouter-Downloads"
MISSING = {"tinyhonyakurouter-missing", "tinyhonyakurouter-download", "tinyhonyakurouter-stop",
           "tinyhonyakurouter-stop-early", "tinyhonyakurouter-reset"}
OFFERS = [
    {"id": "builtin", "engine": "builtin", "model": "bergamot-en-ja", "source": "Mozilla Remote Settings",
     "size": "49.6 MB after unpacking", "destination": "C:\\models\\bergamot-en-ja"},
    {"id": "ollama", "engine": "ollama", "model": "translategemma:4b", "source": "https://ollama.com/library/translategemma:4b",
     "size": "About 3.3 GB", "destination": "Ollama's model folder"},
]


class Handler(BaseHTTPRequestHandler):
    def reply(self, value, status=200):
        content = json.dumps(value).encode()
        self.send_response(status)
        self.send_header("Content-Length", str(len(content)))
        # Like TinyHonyakuRouter (HTTP/1.0): one request per connection.
        self.send_header("Connection", "close")
        self.end_headers()
        self.wfile.write(content)

    def do_GET(self):
        self.server.calls.append((self.path, None))
        if self.path == "/download":
            assert self.headers.get(DOWNLOADS_HEADER) == "en"
            state = self.server.download
            if state["state"] == "running" and self.server.mode == "tinyhonyakurouter-download":
                self.server.polls += 1
                if self.server.polls >= 2:
                    state = self.server.download = {**state, "state": "ok", "message": "bergamot-en-ja has been downloaded."}
                    self.server.installed = True
            self.reply(state)
            return
        if self.server.delay_first_listing and len(self.server.calls) == 1:
            assert self.server.release_listing.wait(12)
            self.send_error(503)
            return
        self.reply({"models": [{"name": MODEL}] if self.server.installed else []})

    def do_POST(self):
        length = int(self.headers["Content-Length"] or 0)
        body = json.loads(self.rfile.read(length)) if length else None
        self.server.calls.append((self.path, body))
        if self.path == "/api/pull":
            self.send_response(200)
            self.end_headers()
            if self.server.fail:
                self.wfile.write(b'{"error":"mock pull error"}\n')
                return
            self.wfile.write(b'{"status":"pulling","total":4,"completed":2}\n')
            self.wfile.flush()
            sleep(0.25)
            self.server.installed = True
            self.wfile.write(b'{"status":"success"}\n')
        elif self.path == "/download":
            assert self.headers.get(DOWNLOADS_HEADER) == "en"
            self.server.download = {"state": "running", "id": body["id"], "model": "bergamot-en-ja",
                                    "done": 2, "total": 4, "message": None}
            self.reply(self.server.download, 202)
        elif self.path == "/download/cancel":
            assert self.headers.get(DOWNLOADS_HEADER) == "en"
            # Like TinyHonyakuRouter: only a running download can be stopped.
            if self.server.download["state"] == "running":
                self.server.download = {**self.server.download, "state": "stopped", "message": "Stopped."}
            self.reply(self.server.download)
        elif self.path == "/translate":
            if "target" in body:
                # MapMemo asks about downloads in the game: TinyHonyakuRouter must not show its Windows dialog.
                assert self.headers.get(DOWNLOADS_HEADER) == "en"
                if self.server.mode in MISSING and not self.server.installed:
                    self.reply({"error": "No available engine for en to ja", "downloads": OFFERS}, 409)
                else:
                    self.reply({"translation": "Translated"})
            else:
                self.reply({"result": "Translated"})
        else:
            if self.server.fail_first_chat and paths(self.server).count("/api/chat") == 1:
                self.send_error(503)
                return
            self.reply({"message": {"content": "Translated"}})

    def log_message(self, *args):
        pass


def paths(server):
    return [path for path, _ in server.calls]


def run_case(mode):
    with ThreadingHTTPServer(("127.0.0.1", 0), Handler) as server, socket.socket() as reservation:
        server.mode = mode
        server.calls = []
        server.installed = mode in {"installed", "settings-before-failure", "settings-after-failure"}
        server.fail = mode == "failed"
        server.delay_first_listing = mode == "settings-before-failure"
        server.fail_first_chat = mode == "settings-after-failure"
        server.release_listing = Event()
        server.download = {"state": "idle", "id": None, "model": None, "done": 0, "total": None, "message": None}
        server.polls = 0
        server_port = server.server_port
        if mode in {"offline", "tinyhonyakurouter-offline"}:
            reservation.bind(("127.0.0.1", 0))
            server_port = reservation.getsockname()[1]
        Thread(target=server.serve_forever, daemon=True).start()
        try:
            run_driver(mode, server, server_port)
        finally:
            server.shutdown()


def run_driver(mode, server, port):
    env = {**os.environ, "MAPMEMO_TEST_PORT": str(port)}
    args = ["dotnet", str(DLL), mode, f"http://127.0.0.1:{port}"]
    with subprocess.Popen(args, env=env, text=True, encoding="utf-8", stdin=subprocess.PIPE, stdout=subprocess.PIPE) as process:
        lines = Queue()

        def read():
            for line in process.stdout:
                lines.put(line.strip())

        Thread(target=read, daemon=True).start()

        def respond(expected, requests):
            assert lines.get(timeout=12) == expected
            assert paths(server) == requests
            process.stdin.write("continue\n")
            process.stdin.flush()

        try:
            if mode == "settings-before-failure":
                assert lines.get(timeout=12) == "listing started"
                process.stdin.write("continue\n")
                process.stdin.flush()
                assert lines.get(timeout=12) == "settings changed"
                server.release_listing.set()
            if mode in {"cancel", "download", "failed", "shared"}:
                if mode == "shared":
                    assert lines.get(timeout=12) == "approval pending"
                    assert paths(server) == ["/api/tags"]
                    server.installed = True
                    process.stdin.write("continue\n")
                    process.stdin.flush()
                else:
                    respond("approval pending", ["/api/tags"])
            if mode == "failed":
                assert lines.get(timeout=12) == "retry pending"
                prior = ["/api/tags", "/api/tags", "/api/pull"]
                assert paths(server) == prior
                server.fail = False
                process.stdin.write("continue\n")
                process.stdin.flush()
                respond("approval pending", prior + ["/api/tags"])
            assert process.wait(timeout=12) == 0
        finally:
            if process.poll() is None:
                process.stdin.close()
                process.wait(timeout=12)

    first_pull = ["/api/tags", "/api/tags", "/api/pull"]
    assert paths(server) == {
        "installed": ["/api/tags", "/api/chat"],
        "cancel": ["/api/tags"],
        "download": first_pull + ["/api/tags", "/api/chat"],
        "failed": first_pull + first_pull + ["/api/tags", "/api/chat"],
        "shared": ["/api/tags", "/api/tags", "/api/chat"],
        "offline": [],
        "mtran": ["/translate"],
        "tinyhonyakurouter-ready": ["/translate"],
        "tinyhonyakurouter-missing": ["/translate"],
        "tinyhonyakurouter-download": ["/translate", "/download", "/download", "/download", "/translate"],
        "tinyhonyakurouter-stop": None,
        "tinyhonyakurouter-stop-early": None,
        "tinyhonyakurouter-reset": ["/translate", "/translate"],
        "tinyhonyakurouter-offline": [],
        "settings-after-failure": ["/api/tags", "/api/chat", "/api/tags", "/api/chat"],
        "settings-before-failure": ["/api/tags", "/api/tags", "/api/chat"],
    }[mode] or paths(server)
    if mode in {"tinyhonyakurouter-stop", "tinyhonyakurouter-stop-early"}:
        calls = paths(server)
        if mode == "tinyhonyakurouter-stop-early":
            # An early stop is sent once the download has started.
            assert calls.index("/download") < len(calls) - 1 - calls[::-1].index("/download/cancel"), calls
        assert calls[0] == "/translate" and "/download" in calls and calls.count("/download/cancel") >= 1 and calls.count("/translate") == 1, calls
    for index, (path, body) in enumerate(server.calls):
        if path == "/api/chat":
            assert body["model"] == MODEL and body["stream"] is False
            assert body["messages"][0]["role"] == "user"
            prompt = body["messages"][0]["content"]
            source = "French (fr)" if mode.startswith("settings-") and index > 1 else "English (en)"
            assert f"{source} to Japanese (ja)" in prompt and prompt.endswith("\n\n\nHello")
        elif path == "/api/pull":
            assert body == {"model": MODEL, "stream": True}
        elif path == "/download" and body is not None:
            assert body == {"id": "builtin"}
        elif path == "/translate":
            if mode.startswith("tinyhonyakurouter-"):
                assert body == {"source": "auto", "target": "ja", "text": "Hello"}
                continue
            assert body == {"from": "auto", "to": "ja", "text": "Hello", "html": False}
    print(f"{mode}: OK")


def model_matrix():
    # A complete client round trip for every engine, without downloading multi-GB files.
    class Matrix(Handler):
        def do_GET(self):
            assert self.path == "/download"
            self.reply(state)

        def do_POST(self):
            assert self.headers.get(DOWNLOADS_HEADER) == "en"
            body = json.loads(self.rfile.read(int(self.headers["Content-Length"])) or b"{}")
            calls.append((self.path, body))
            if self.path == "/translate":
                if scenario == "ready" or state.get("state") == "ok":
                    self.reply({"translation": "Translated"})
                else:
                    self.reply({"downloads": [offer, OFFERS[1]]}, 409)
            elif self.path == "/download/cancel":
                state.update(state="stopped", message="stop")
                self.reply(state)
            else:
                state.update(state={"ok": "ok", "fail": "failed", "stop": "running"}[scenario], message=scenario)
                self.reply(dict(state, state="running", percent=50), 202)

    with ThreadingHTTPServer(("127.0.0.1", 0), Matrix) as server:
        Thread(target=server.serve_forever, daemon=True).start()
        for engine, key in [("builtin", "builtin"), ("ctranslate2", "opus-mt-en-ja"),
                            ("mtran", "mtran:en_ja"), ("ollama", "ollama"),
                            ("libretranslate", "libre:en:ja"), ("chrome", "browser:chrome:en:ja"),
                            ("edge", "browser:edge:en:ja")]:
            offer = dict(OFFERS[0], engine=engine, id=key, background=True)
            for scenario in ("ready", "ok", "stop", "fail"):
                calls, state = [], {"id": key}
                subprocess.run(["dotnet", str(DLL), "tinyhonyakurouter-matrix",
                                f"http://127.0.0.1:{server.server_port}", scenario], timeout=25, check=True)
                expected = {"text": "Hello", "source": "auto", "target": "ja"}
                assert calls[0] == ("/translate", expected)
                if scenario != "ready":
                    assert calls[1] == ("/download", {"id": key})
                if scenario == "ok" and key.startswith(("libre:", "browser:")):
                    expected.update(engine=engine, model="default")
                if scenario in ("ready", "ok"):
                    assert calls[-1] == ("/translate", expected)
                else:
                    assert sum(path == "/translate" for path, _ in calls) == 1
            print(engine, "ready / approval + retry / cancelled / failed: OK")
        server.shutdown()


if __name__ == "__main__":
    subprocess.run(["dotnet", "build", str(HERE / "Translation.csproj"), "-v:q"], check=True)
    model_matrix()
    for case in ("tinyhonyakurouter-ready", "tinyhonyakurouter-offline", "tinyhonyakurouter-missing", "tinyhonyakurouter-download",
                 "tinyhonyakurouter-stop", "tinyhonyakurouter-stop-early", "tinyhonyakurouter-reset", "installed", "cancel", "download", "failed", "shared", "offline", "mtran",
                 "settings-after-failure", "settings-before-failure"):
        run_case(case)

