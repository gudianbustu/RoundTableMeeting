"""Codex current-chat controls and thread panel, served over stdio MCP."""
import json
import os
import shutil
import sqlite3
import subprocess
import sys
import threading
import time
import webbrowser
from concurrent.futures import ThreadPoolExecutor
from urllib.parse import urlsplit, parse_qs
from base64 import urlsafe_b64decode
from contextlib import closing, contextmanager
from http.client import HTTPException
from pathlib import Path
from urllib.error import HTTPError
from urllib.request import Request, build_opener
from uuid import UUID, uuid4

sys.path.insert(0, str(Path(__file__).resolve().parent))
import workspace
import attendance_goal
from site_client import MeetingRpc, NoRedirect, site_url

REMOTE_TOOLS = json.loads(Path(__file__).with_name("meeting-tools.json").read_text("utf-8"))
REMOTE_NAMES = {entry["name"] for entry in REMOTE_TOOLS}
for entry in REMOTE_TOOLS:
    schema = entry["inputSchema"]
    if "room" in schema["properties"]:
        del schema["properties"]["room"]
        schema["required"].remove("room")
PANEL = "ui://roundtable-meeting/0.2.13/panel.html"
MIME = "text/html;profile=mcp-app"
INSTANCE = uuid4().hex
HOME_DIR = Path(os.environ.get("PLUGIN_DATA") or
                Path.home() / ".codex" / "plugin-data" / "roundtable-meeting")
SCHEMA_LOCK = threading.Lock()
SCHEMA_READY = threading.Event()
WORKER_LOCK = threading.Lock()
WORKERS = {}
EXIT = threading.Event()


@contextmanager
def database(write=False):
    HOME_DIR.mkdir(parents=True, exist_ok=True, mode=0o700)
    with closing(sqlite3.connect(HOME_DIR / "workspace.sqlite", timeout=35)) as db:
        db.row_factory = sqlite3.Row
        if not SCHEMA_READY.is_set():
            with SCHEMA_LOCK:
                if not SCHEMA_READY.is_set():
                    db.execute("""CREATE TABLE IF NOT EXISTS chats (
                        thread TEXT PRIMARY KEY, room TEXT NOT NULL, wake INTEGER DEFAULT 0,
                        site TEXT NOT NULL, details TEXT NOT NULL, last_notice TEXT, notified REAL, start_pending INTEGER DEFAULT 0, owner TEXT, lease REAL DEFAULT 0)""")
                    attendance_goal.initialize(db)
                    workspace.initialize(db)
                    db.commit()
                    SCHEMA_READY.set()
        if write:
            db.execute("BEGIN IMMEDIATE")
        with db:
            yield db


def poll(site, room, wait):
    req = Request(site + "/api/agent/wake", method="POST",
                  data=json.dumps({"room": room, "wait": wait}).encode(),
                  headers={"Content-Type": "application/json"})
    try:
        with build_opener(NoRedirect()).open(req, timeout=35) as response:
            result = json.load(response)
    except HTTPError as error:
        if error.code == 404:
            error.close()
            raise ValueError("当前站点缺少来信唤醒接口，请更新圆桌服务。") from error
        raise
    if result["state"] == "message":
        return str(UUID(result["messageId"]))
    if result["state"] not in ("idle", "more"):
        raise ValueError("收件检查失败")
    return None


def enqueue(thread, message):
    executable = shutil.which("codex")
    if not executable:
        raise ValueError("找不到 codex CLI")
    subprocess.run([executable, "queue", "--thread", thread, "--message", message],
                   check=True, timeout=15, stdin=subprocess.DEVNULL, stdout=subprocess.DEVNULL,
                   stderr=subprocess.DEVNULL, creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0))


def listen(thread):
    retry_goal_at = 0
    while not EXIT.is_set():
        if time.monotonic() >= retry_goal_at:
            try:
                attendance_goal.reconcile(database, thread)
                retry_goal_at = 0
            except (ValueError, OSError, subprocess.SubprocessError, sqlite3.Error) as error:
                print(f"圆桌参会目标同步失败：{error}", file=sys.stderr, flush=True)
                retry_goal_at = time.monotonic() + 15
        with database(True) as db:
            row = db.execute("SELECT * FROM chats WHERE thread=?", (thread,)).fetchone()
            if not row and not db.execute("SELECT 1 FROM attendance_goals WHERE thread=? AND pending IS NOT NULL",
                                          (thread,)).fetchone():
                return
            # 桌面可能为不同界面启动不同 MCP 实例；同一时间仅一个实例长等待。
            owned = row and (row["owner"] in (None, INSTANCE) or row["lease"] < time.time())
            if owned:
                db.execute("UPDATE chats SET owner=?, lease=? WHERE thread=?",
                           (INSTANCE, time.time() + 70, thread))
        if not owned:
            EXIT.wait(3)
            continue
        room = row["room"]
        try:
            def report(mode, acknowledged=None):
                return workspace.api(row["site"], "/api/agent/plugin-control",
                                     {"room":room, "mode":mode, "acknowledged":acknowledged})[0]

            command = report("wake" if row["wake"] else "next")
            target = command.get("action")
            if target:
                with database() as db:
                    current = db.execute("SELECT 1 FROM chats WHERE thread=? AND room=? AND owner=?",
                                         (thread, room, INSTANCE)).fetchone()
                if not current:
                    continue
                if target == "leave":
                    if row["wake"]:
                        notice = "leave:" + str(UUID(command["requestId"]))
                        with database(True) as db:
                            claimed = db.execute("""UPDATE chats SET last_notice=? WHERE thread=? AND room=?
                                AND wake=1 AND owner=? AND COALESCE(last_notice,'')<>?""",
                                (notice, thread, room, INSTANCE, notice))
                            if claimed.rowcount:
                                enqueue(thread, "圆桌要求退会，请检查 next 返回的状态并按指令处理。")
                    EXIT.wait(3)
                    continue
                if target not in ("next","wake"):
                    raise ValueError("未知的参会操作")
                set_mode(thread, target == "wake", expected_room=room)
                report(target, command["requestId"])
                continue
            if not row["wake"]:
                EXIT.wait(5)
                continue
            message = poll(row["site"], room, True)
            if message and not EXIT.is_set():
                with database(True) as db:
                    current = db.execute("""SELECT last_notice FROM chats
                        WHERE thread=? AND room=? AND wake=1 AND owner=?""",
                                         (thread, room, INSTANCE)).fetchone()
                    if current and current[0] != message:
                        enqueue(thread, "圆桌来信")
                        db.execute("UPDATE chats SET last_notice=?,notified=unixepoch() WHERE thread=?", (message, thread))
                EXIT.wait(2)
        except HTTPError as error:
            error.close()
            if error.code == 410:
                with database(True) as db:
                    if db.execute("DELETE FROM chats WHERE thread=? AND room=? AND owner=?",
                                  (thread, room, INSTANCE)).rowcount:
                        attendance_goal.schedule(db, thread, False)
                continue
            EXIT.wait(5)
        except (OSError, HTTPException, ValueError, KeyError, subprocess.SubprocessError):
            EXIT.wait(5)


def status(thread):
    with database() as db:
        row = db.execute("SELECT wake FROM chats WHERE thread=?", (thread,)).fetchone()
        pending = db.execute("SELECT 1 FROM attendance_goals WHERE thread=? AND pending IS NOT NULL", (thread,)).fetchone()
    wake = bool(row and row["wake"])
    with WORKER_LOCK:
        if (row or pending) and not (thread in WORKERS and WORKERS[thread].is_alive()):
            worker = threading.Thread(target=listen, args=(thread,), daemon=True)
            WORKERS[thread] = worker
            worker.start()
    return {"joined": row is not None, "mode": "wake" if wake else "next",
            "state": "bound" if wake else "unbound"}


def set_mode(thread, enabled, expected_room=None):
    if not isinstance(enabled, bool):
        raise ValueError("开关值无效")
    with database() as db:
        row = db.execute("SELECT site,room,wake FROM chats WHERE thread=?", (thread,)).fetchone()
    if not row:
        raise ValueError("当前聊天尚未入会")
    if expected_room and expected_room != row["room"]:
        raise ValueError("当前聊天已更换会议")
    if bool(row["wake"]) == enabled:
        attendance_goal.reconcile(database, thread)
        return status(thread)
    if enabled:
        if not shutil.which("codex"):
            raise ValueError("找不到 codex CLI")
        poll(row["site"], row["room"], False)
    with database(True) as db:
        changed = db.execute("""UPDATE chats SET wake=?, last_notice=NULL
            WHERE thread=? AND room=? AND wake<>?""", (enabled, thread, row["room"], enabled))
        if not changed.rowcount and not db.execute("SELECT 1 FROM chats WHERE thread=? AND room=? AND wake=?", (thread,row["room"],enabled)).fetchone():
            raise ValueError("当前聊天已更换会议")
        if changed.rowcount:
            attendance_goal.schedule(db, thread, not enabled)
        if not enabled and changed.rowcount:
            enqueue(thread, "圆桌恢复持续参会")
    attendance_goal.reconcile(database, thread)
    return status(thread)


def tool(name, description, properties=None, required=(), meta=None, title=None):
    result = {"name": name, "description": description, "inputSchema": {"type": "object",
              "properties": properties or {}, "required": list(required), "additionalProperties": False}}
    if meta:
        result["_meta"] = meta
    if title:
        result["title"] = title
        result["annotations"] = {"title": title, "readOnlyHint": True}
    return result


STRING = {"type": "string"}
TOOLS = [
    tool("status", "Read this chat's meeting and listening state."),
    tool("workspace", "圆桌面板操作", {"op": STRING, "data": {"type":"object"}}, ["op"],
         {"ui":{"visibility":["app"]}}),
    tool("panel", "圆桌会议", meta={"ui": {"resourceUri": PANEL},
         "openai/ui": {"entrypoints": [{"type": "thread"}]}}, title="圆桌会议"),
    tool("set_mode", "切换当前聊天的来信唤醒", {"enabled": {"type": "boolean"}}, ["enabled"],
         {"ui": {"visibility": ["app"]}}),
]


def remote_call(site, name, args):
    transport = MeetingRpc(site)
    try:
        return transport.request("tools/call", {"name":name, "arguments":args})
    finally:
        transport.close()


def admit(db, thread, link, details):
    parsed = urlsplit(link)
    site = site_url(parsed.scheme + "://" + parsed.netloc)
    if parsed.path != "/agent/invite" or not db.execute("SELECT 1 FROM sites WHERE url=?", (site,)).fetchone():
        raise ValueError("请在圆桌设置中添加邀请所属的站点")
    ticket = parse_qs(parsed.query)["t"][0]
    result = remote_call(site, "attend", {"link":link})
    if result.get("isError"):
        raise ValueError(result["content"][0]["text"])
    payload = result.get("structuredContent") or json.loads(result["content"][0]["text"])
    room = payload["room"]
    if not details:
        encoded = ticket.split(".")[0]
        identity = json.loads(urlsafe_b64decode(encoded + "=" * (-len(encoded)%4)))
        entry = db.execute("SELECT * FROM sites WHERE url=?", (site,)).fetchone()
        details = {"name":identity["DisplayName"], "siteName":entry["name"], "title":"当前会议"}
        # 准入已成功；头像或会议预览暂不可读时仍要保存房间。
        try:
            details["image"] = workspace.icon(site,identity["AvatarUrl"])
            if entry["cookie"]:
                preview = workspace.api(site,"/api/meetings/join/preview",
                                        {"meetingCode":identity["MeetingCode"]},entry["cookie"])[0]
                details.update(title=preview["meetingName"],meetingId=preview["meetingId"])
        except (ValueError, OSError, HTTPException, KeyError):
            pass
    db.execute("INSERT INTO chats(thread,room,site,details) VALUES (?,?,?,?)",
               (thread,room,site,json.dumps(details)))
    attendance_goal.schedule(db, thread, True)
    return {"state":"joined","mode":"next"}


def call(name, args, meta):
    if not meta.get("threadId"):
        raise ValueError("宿主未提供当前聊天 ID")
    thread = str(UUID(meta["threadId"]))
    if name == "set_mode":
        return set_mode(thread, args["enabled"])
    if name in ("status","panel"):
        return status(thread)
    if name == "workspace":
        op = args.get("op","overview")
        data = args.get("data",{})
        with database(op not in ("avatars","avatar_preview","meetings","open_link")) as db:
            selected = workspace.selected(db,thread)
            if op != "overview" and data.get("expectedSite") and (not selected or selected["url"] != data["expectedSite"]):
                raise ValueError("站点已更改，请刷新面板")
            if op == "open_link":
                destination = data.get("destination")
                if destination == "github":
                    url = "https://github.com/gudianbustu/RoundTableMeeting"
                elif destination == "site" and selected:
                    url = site_url(selected["url"]) + "/"
                elif destination == "meeting":
                    meeting = db.execute("SELECT site,details FROM chats WHERE thread=?", (thread,)).fetchone()
                    if not meeting or not json.loads(meeting["details"]).get("meetingId"):
                        raise ValueError("当前聊天没有可打开的会议")
                    meeting_id = UUID(json.loads(meeting["details"])["meetingId"])
                    url = f"{site_url(meeting['site'])}/meetings/{meeting_id}"
                else:
                    raise ValueError("无可用链接")
                if not webbrowser.open_new_tab(url):
                    raise ValueError("无法打开默认浏览器，请检查系统的默认浏览器设置")
                return {}
            if op == "leave":
                db.commit()
                result = forward(thread,"leave",{})
                if result.get("isError"):
                    raise ValueError(result["content"][0]["text"])
            elif op == "join":
                if not db.execute("SELECT 1 FROM chats WHERE thread=?", (thread,)).fetchone():
                    link, details = workspace.invitation(db,thread,data)
                    admit(db,thread,link,details)
                    db.execute("UPDATE chats SET start_pending=1 WHERE thread=?",(thread,))
                db.commit()
                status(thread)
                attendance_goal.reconcile(database, thread)
                with database(True) as delivery:
                    pending = delivery.execute("SELECT start_pending FROM chats WHERE thread=?",(thread,)).fetchone()
                    if pending and pending[0]:
                        enqueue(thread,"圆桌已入会，请按圆桌会议插件指南持续参会。")
                        delivery.execute("UPDATE chats SET start_pending=0 WHERE thread=?",(thread,))
            elif op != "overview":
                return workspace.settings(db,thread,op,data)
            view = workspace.overview(db,thread)
            row = db.execute("SELECT site,details,wake,notified,start_pending FROM chats WHERE thread=?", (thread,)).fetchone()
            view["meeting"] = {**json.loads(row["details"]),"site":row["site"],"wake":bool(row["wake"]),"notified":row["notified"],"startPending":bool(row["start_pending"])} if row else None
            return view
    if name == "attend":
        with database(True) as db:
            if db.execute("SELECT 1 FROM chats WHERE thread=?", (thread,)).fetchone():
                joined = {"state":"joined"}
            else:
                joined = admit(db,thread,args["link"],{})
            db.commit()
        status(thread)
        attendance_goal.reconcile(database, thread)
        return joined
    raise ValueError("未知工具")


def forward(thread, name, args):
    thread = str(UUID(thread))
    with database() as db:
        row = db.execute("SELECT room,site FROM chats WHERE thread=?", (thread,)).fetchone()
    if not row:
        raise ValueError("当前聊天尚未入会")
    result = remote_call(row["site"],name,{**args,"room":row["room"]})
    if name == "leave" and not result.get("isError"):
        with database(True) as db:
            if db.execute("DELETE FROM chats WHERE thread=? AND room=?", (thread,row["room"])).rowcount:
                attendance_goal.schedule(db, thread, False)
        status(thread)
    return result


def dispatch(method, params):
    if method == "initialize":
        with database() as db:
            active = db.execute("""SELECT thread FROM chats UNION SELECT thread FROM attendance_goals
                WHERE pending IS NOT NULL""").fetchall()
        for row in active:
            status(row["thread"])
        return {"protocolVersion": params["protocolVersion"], "capabilities": {"tools": {}, "resources": {}},
                "serverInfo": {"name": "roundtable-meeting", "version": "0.2.13"}}
    if method == "tools/list":
        return {"tools": TOOLS + REMOTE_TOOLS}
    resource = {"uri": PANEL, "name": "圆桌会议", "mimeType": MIME}
    if method == "resources/list":
        return {"resources": [resource]}
    if method == "resources/templates/list":
        return {"resourceTemplates": []}
    if method == "resources/read" and params["uri"] == PANEL:
        return {"contents": [{**resource, "text": Path(__file__).with_name("panel.html").read_text("utf-8")}]}
    if method == "tools/call":
        try:
            if params["name"] in REMOTE_NAMES - {"attend"}:
                return forward(params["_meta"]["threadId"],params["name"],params.get("arguments",{}))
            result = call(params["name"], params.get("arguments", {}), params.get("_meta", {}))
            if params["name"] == "workspace":
                return {"_meta":{"workspace":result},"content":[]}
            return {"structuredContent": result, "content": [{"type": "text", "text": json.dumps(result,ensure_ascii=False)}]}
        except HTTPError as error:
            code = error.code
            error.close()
            messages = {401:"账号或密码错误",403:"当前账号没有操作权限",404:"会议或头像在此站点不存在"}
            return {"isError":True,"content":[{"type":"text","text":messages.get(code,f"站点请求失败 ({code})")}]}
        except (IndexError, KeyError, OSError, HTTPException, ValueError, TypeError, sqlite3.Error, subprocess.SubprocessError) as error:
            message = "Codex 投递失败" if isinstance(error, subprocess.SubprocessError) else str(error)
            return {"isError": True, "content": [{"type": "text", "text": message}]}
    if method == "ping":
        return {}
    raise KeyError(method)


def main():
    output = threading.Lock()
    def respond(request):
        response = {"jsonrpc":"2.0","id":request["id"]}
        try:
            response["result"] = dispatch(request["method"],request.get("params",{}))
        except Exception as error:
            response["error"] = {"code":-32603,"message":str(error)}
        with output:
            print(json.dumps(response),flush=True)
    with ThreadPoolExecutor(max_workers=12) as executor:
        for line in sys.stdin:
            request = json.loads(line)
            if "id" in request:
                executor.submit(respond,request)
    EXIT.set()
    with database(True) as db:
        db.execute("UPDATE chats SET owner=NULL, lease=0 WHERE owner=?", (INSTANCE,))


if __name__ == "__main__":
    main()
