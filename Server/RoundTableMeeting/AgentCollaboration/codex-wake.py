"""Local stdio MCP for a Codex desktop chat. Python 3.9+, standard library only."""
import json
import re
import shutil
import subprocess
import sys
import threading
from http.client import HTTPException
from urllib.error import HTTPError
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener
from uuid import UUID


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def check_room(room):
    if not isinstance(room, str) or not re.fullmatch(r"[A-Za-z0-9_-]{22}", room):
        raise ValueError("invalid_room")
    return room


def poll(site, room, wait):
    request = Request(site + "/api/agent/codex-wake", method="POST",
                      data=json.dumps({"room": room, "wait": wait}).encode(),
                      headers={"Content-Type": "application/json", "Accept": "application/json"})
    with build_opener(NoRedirect()).open(request, timeout=40) as response:
        value = json.load(response)
    if value.get("state") == "message":
        return str(UUID(value["messageId"]))
    if value.get("state") not in ("idle", "more"):
        raise ValueError("unexpected_poll_result")
    return None


class Listener:
    def __init__(self, site, room, session, executable):
        self.site = site
        self.room = room
        self.session = session
        self.executable = executable
        self.stopped = threading.Event()
        self.state = "starting"

    def start(self):
        # 先用真实 room 验证收件箱可读，再向 Agent 确认绑定。
        pending = poll(self.site, self.room, False)
        self.state = "bound"
        threading.Thread(target=self.run, args=(pending,), daemon=True).start()

    def run(self, pending):
        notified = None
        while not self.stopped.is_set():
            try:
                if pending and pending != notified:
                    subprocess.run([self.executable, "queue", "--thread", self.session, "--message",
                                    "圆桌来信"],
                                   check=True, timeout=30, stdin=subprocess.DEVNULL,
                                   stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL)
                    notified = pending
                # reply/skip 之前服务端会重复返回同一条待处理消息，只投递一次。
                if pending and self.stopped.wait(2):
                    break
                pending = poll(self.site, self.room, True)
                self.state = "bound"
            except HTTPError as error:
                error.close()
                if error.code == 410:
                    self.state = "ended"
                    break
                self.state = "retrying"
                pending = None
                self.stopped.wait(5)
            except (OSError, HTTPException, ValueError, KeyError, subprocess.SubprocessError):
                self.state = "retrying"
                pending = None
                self.stopped.wait(5)


def tool(name, description, properties):
    return {"name": name, "description": description, "inputSchema": {
        "type": "object", "properties": properties, "required": list(properties), "additionalProperties": False}}


STRING = {"type": "string"}
TOOLS = [
    tool("bind", "Codex PostToolUse callback for attend. Only the trusted hook invokes this tool.",
         {"session": STRING, "response": {"type": "object"}}),
    tool("status", "Confirm this room is bound to the local Codex wake listener.", {"room": STRING}),
    tool("stop", "Stop listening to this room before switching to next.", {"room": STRING}),
]


class Bridge:
    def __init__(self, site):
        parsed = urlsplit(site)
        if parsed.scheme not in ("https", "http") or not parsed.hostname or parsed.username is not None or parsed.query or parsed.fragment:
            raise ValueError("invalid_gateway")
        self.site = site.rstrip("/")
        self.listeners = {}

    def call(self, name, args):
        if name == "bind":
            response = args["response"]
            if response.get("isError"):
                return {}
            value = json.loads(response["content"][0]["text"])
            if value.get("state") != "joined":
                return {}
            if not value.get("wakeSite"):
                previous = self.listeners.pop(value.get("room"), None)
                if previous:
                    previous.stopped.set()
                return {}
            if value["wakeSite"].rstrip("/") != self.site:
                raise ValueError("configured_gateway_mismatch")
            room = check_room(value["room"])
            session = str(UUID(args["session"]))
            self.listeners = {key: item for key, item in self.listeners.items() if item.state != "ended"}
            previous = self.listeners.get(room)
            if previous and previous.session == session and previous.state == "bound":
                return {}
            if previous and previous.session != session:
                raise ValueError("room_bound_to_another_session")
            if any(item.session == session and item.room != room for item in self.listeners.values()):
                raise ValueError("stop_previous_binding_first")
            executable = shutil.which("codex")
            if not executable:
                raise ValueError("codex_cli_unavailable")
            if previous:
                previous.stopped.set()
                del self.listeners[room]
            listener = Listener(self.site, room, session, executable)
            listener.start()
            self.listeners[room] = listener
            return {}

        room = check_room(args["room"])
        listener = self.listeners.get(room)
        if name not in ("stop", "status"):
            raise ValueError("unknown_tool")
        if not listener:
            return {"state": "unbound"}
        if name == "stop":
            listener.stopped.set()
            del self.listeners[room]
            return {"state": "unbound"}
        return {"state": listener.state}


def serve(bridge):
    for line in sys.stdin:
        request = json.loads(line)
        if "id" not in request:
            continue
        reply = {"jsonrpc": "2.0", "id": request["id"]}
        try:
            method = request["method"]
            if method == "initialize":
                result = {"protocolVersion": "2025-06-18", "capabilities": {"tools": {}},
                          "serverInfo": {"name": "roundtable_wake", "version": "1"}}
            elif method == "tools/list":
                result = {"tools": TOOLS}
            elif method == "tools/call":
                params = request["params"]
                try:
                    value = bridge.call(params["name"], params["arguments"])
                    result = {"content": [{"type": "text", "text": json.dumps(value)}]}
                except (ValueError, KeyError, OSError, HTTPException, IndexError, TypeError) as exc:
                    result = {"isError": True, "content": [{"type": "text", "text": str(exc)}]}
            elif method == "ping":
                result = {}
            else:
                raise KeyError(method)
            reply["result"] = result
        except KeyError:
            reply["error"] = {"code": -32601, "message": "Unknown method or missing parameter"}
        print(json.dumps(reply), flush=True)


if __name__ == "__main__":
    serve(Bridge(sys.argv[1]))
