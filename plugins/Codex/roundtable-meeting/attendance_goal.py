"""Reconcile a RoundTable-owned attendance goal with the local Codex app server."""
import json
import shutil
import subprocess
import threading
from uuid import uuid4


def initialize(db):
    db.execute("""CREATE TABLE IF NOT EXISTS attendance_goals (
        thread TEXT PRIMARY KEY, marker TEXT NOT NULL, pending TEXT)""")


def schedule(db, thread, continuous):
    # Store the intent in the same transaction as admission, mode change or leave.
    if continuous:
        db.execute("""INSERT INTO attendance_goals VALUES (?, ?, 'start')
            ON CONFLICT(thread) DO UPDATE SET pending='start'""", (thread, uuid4().hex))
    else:
        db.execute("UPDATE attendance_goals SET pending='clear' WHERE thread=?", (thread,))


def reconcile(database, thread):
    with database() as db:
        if not db.execute("SELECT 1 FROM attendance_goals WHERE thread=? AND pending IS NOT NULL",
                          (thread,)).fetchone():
            return
    # Desktop panels and chats may use separate MCP processes. Serialize the
    # short transition and re-read it after obtaining the writer lock.
    with database(True) as db:
        row = db.execute("SELECT marker,pending FROM attendance_goals WHERE thread=?", (thread,)).fetchone()
        if not row or not row["pending"]:
            return
        objective = ("使用圆桌插件持续 next 参会。退出会议或切换为已绑定的来信唤醒时结束。"
                     f" [圆桌 {row['marker']}]")
        owned = apply(thread, objective, row["pending"])
        if owned:
            db.execute("UPDATE attendance_goals SET pending=NULL WHERE thread=?", (thread,))
        else:
            db.execute("DELETE FROM attendance_goals WHERE thread=?", (thread,))


def apply(thread, objective, action):
    executable = shutil.which("codex")
    if not executable:
        raise ValueError("参会目标需要本机 Codex CLI")
    with subprocess.Popen([executable, "app-server", "--stdio"], stdin=subprocess.PIPE,
                          stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, encoding="utf-8",
                          creationflags=getattr(subprocess, "CREATE_NO_WINDOW", 0)) as process:
        deadline = threading.Timer(10, process.kill)
        deadline.start()

        def request(seq, method, params):
            process.stdin.write(json.dumps({"id":seq, "method":method, "params":params}) + "\n")
            process.stdin.flush()
            for line in process.stdout:
                reply = json.loads(line)
                if reply.get("id") == seq:
                    if "error" in reply:
                        raise ValueError(f"Codex 参会目标操作失败：{reply['error']['message']}")
                    return reply["result"]
            raise ValueError("Codex 参会目标接口没有响应")

        try:
            request(1, "initialize", {"clientInfo":{"name":"roundtable-meeting", "version":"1"},
                                      "capabilities":{"experimentalApi":True}})
            goal = request(2, "thread/goal/get", {"threadId":thread})["goal"]
            owned = goal is not None and goal["objective"] == objective
            params = {"threadId":thread, "origin":"automatic"}
            if action == "start" and goal is None:
                created = request(3, "thread/goal/set", {**params, "objective":objective})
                return created["goal"]["objective"] == objective
            if action == "clear" and owned:
                request(3, "thread/goal/clear", params)
            return action == "start" and owned
        finally:
            deadline.cancel()
            process.kill()
