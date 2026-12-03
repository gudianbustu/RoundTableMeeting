"""Shared site/profile settings and authenticated browser operations."""
from base64 import b64encode
from http import HTTPStatus
from urllib.error import HTTPError
from urllib.parse import quote, urlsplit
from urllib.request import build_opener
from uuid import UUID, uuid4

from site_client import NoRedirect, api, site_url

PUBLIC_SITE = "https://rtm.materalcmx.com:10028"


def initialize(db):
    db.execute("""CREATE TABLE IF NOT EXISTS sites
        (url TEXT PRIMARY KEY, name TEXT NOT NULL, account TEXT DEFAULT '', cookie TEXT DEFAULT '',
        identity TEXT DEFAULT '', used REAL DEFAULT 0)""")
    db.execute("""CREATE TABLE IF NOT EXISTS site_profiles
        (site TEXT NOT NULL, id TEXT PRIMARY KEY, name TEXT NOT NULL, avatar TEXT NOT NULL, image TEXT NOT NULL)""")
    db.execute("CREATE TABLE IF NOT EXISTS preferences (thread TEXT PRIMARY KEY, site TEXT NOT NULL)")
    if db.execute("INSERT OR IGNORE INTO preferences VALUES ('',?)", (PUBLIC_SITE,)).rowcount:
        db.execute("INSERT OR IGNORE INTO sites(url,name) VALUES (?,?)", (PUBLIC_SITE, "圆桌会议"))


def selected(db, thread):
    return db.execute("""SELECT * FROM sites ORDER BY
        url=(SELECT site FROM preferences WHERE thread=?) DESC, used DESC, name LIMIT 1""", (thread,)).fetchone()


def overview(db, thread):
    site = selected(db, thread)
    if site:
        db.execute("INSERT OR IGNORE INTO preferences VALUES (?,?)",(thread,site["url"]))
    return {"sites": [dict(x) for x in db.execute("SELECT url,name,account FROM sites ORDER BY name")],
            "profiles": [dict(x) for x in db.execute("SELECT id,name,avatar,image FROM site_profiles WHERE site=? ORDER BY name", (site["url"] if site else "",))],
            "site": site["url"] if site else "", "identity": site["identity"] if site else ""}


def authenticated(db, site, path, data=None):
    try:
        return api(site["url"], path, data, site["cookie"])[0]
    except HTTPError as error:
        if error.code == HTTPStatus.UNAUTHORIZED:
            db.execute("UPDATE sites SET account='',cookie='' WHERE url=?", (site["url"],))
            db.commit()
            raise ValueError("登录已过期，请重新登录") from error
        raise


def meeting_rows(db, site):
    rows = [item for item in authenticated(db, site, "/api/meetings")
            if (item.get("permissions") or {}).get("canInvite")]
    for item in rows:
        if "freeDiscussion" not in item:
            details = authenticated(db, site, "/api/meetings/" + str(UUID(item["meetingId"])))
            item["freeDiscussion"] = details["freeDiscussion"]
    return rows


def icon(site, path):
    if not path.startswith("/Avatars/") or urlsplit(path).netloc:
        raise ValueError("无效头像地址")
    with build_opener(NoRedirect()).open(site + path, timeout=10) as response:
        mime = response.headers.get_content_type()
        if mime not in ("image/png", "image/jpeg", "image/webp", "image/gif"):
            raise ValueError("头像格式不支持")
        raw = response.read(2_000_001)
        if len(raw) > 2_000_000:
            raise ValueError("头像过大")
        return "data:" + mime + ";base64," + b64encode(raw).decode()


def settings(db, thread, op, a):
    site = selected(db, thread)
    if op in ("select_profile","save_profile","remove_profile") and not site:
        raise ValueError("请先选择站点")
    if op == "save_site":
        url = site_url(a["url"])
        name = a["name"].strip()
        if not name:
            raise ValueError("请输入站点简称")
        old = a.get("old")
        if old and old != url:
            if db.execute("SELECT 1 FROM sites WHERE url=?", (url,)).fetchone():
                raise ValueError("站点已存在")
            db.execute("DELETE FROM site_profiles WHERE site=?", (old,))
            db.execute("DELETE FROM sites WHERE url=?", (old,))
        db.execute("""INSERT INTO sites(url,name) VALUES (?,?) ON CONFLICT(url) DO UPDATE SET name=excluded.name""", (url,name))
        a = {"url":url}
        op = "select_site"
    if op == "select_site":
        url = a["url"]
        if not db.execute("UPDATE sites SET used=unixepoch() WHERE url=?", (url,)).rowcount:
            raise ValueError("站点不存在")
        db.execute("INSERT OR REPLACE INTO preferences VALUES (?,?)", (thread,url))
    elif op == "remove_site":
        db.execute("DELETE FROM site_profiles WHERE site=?", (a["url"],))
        db.execute("DELETE FROM sites WHERE url=?", (a["url"],))
    elif op == "remove_profile":
        db.execute("DELETE FROM site_profiles WHERE site=? AND id=?", (site["url"],a["id"]))
        db.execute("UPDATE sites SET identity='' WHERE url=? AND identity=?", (site["url"],a["id"]))
    elif op == "save_profile":
        old = db.execute("SELECT * FROM site_profiles WHERE site=? AND id=?", (site["url"],a.get("id",""))).fetchone()
        if a.get("id") and not old:
            raise ValueError("当前站点没有此身份")
        avatar = a["avatar"]
        name = a["name"].strip()
        if not name or not avatar:
            raise ValueError("请选择头像并输入名字")
        if old and avatar == old["avatar"]:
            image = old["image"]
        else:
            catalog = authenticated(db, site, "/api/avatars")
            entry = next((x for x in catalog if x["id"] == avatar), None)
            if not entry:
                raise ValueError("请选择当前站点中的头像")
            image = icon(site["url"], entry["imageUrl"])
        profile_id = old["id"] if old else str(uuid4())
        db.execute("INSERT OR REPLACE INTO site_profiles VALUES (?,?,?,?,?)",(site["url"],profile_id,name,avatar,image))
        db.execute("UPDATE sites SET identity=? WHERE url=?", (profile_id,site["url"]))
    elif op == "select_profile":
        if not db.execute("SELECT 1 FROM site_profiles WHERE site=? AND id=?", (site["url"],a["id"])).fetchone():
            raise ValueError("当前站点没有此身份")
        db.execute("UPDATE sites SET identity=? WHERE url=?", (a["id"],site["url"]))
    elif op in ("login","register"):
        try:
            user, cookie = api(site["url"], "/api/auth/"+op, {"username":a["username"], "password":a["password"]})
        except HTTPError as error:
            if op == "register" and error.code in (400,409):
                error.close()
                raise ValueError("用户名已被使用" if error.code == 409 else "请检查用户名和密码是否符合站点要求") from error
            raise
        if not cookie:
            raise ValueError("服务器未返回登录凭据")
        db.execute("UPDATE sites SET cookie=?,account=? WHERE url=?", (cookie,user["username"],site["url"]))
    elif op == "logout":
        authenticated(db, site, "/api/auth/logout", {})
        db.execute("UPDATE sites SET cookie='',account='' WHERE url=?", (site["url"],))
    elif op == "avatar_preview":
        return {"image":icon(site["url"],a["path"])}
    elif op == "avatars":
        return {"items": authenticated(db,site,"/api/avatars")}
    elif op == "meetings":
        return {"items":meeting_rows(db,site)}
    elif op == "create":
        result = authenticated(db, site, "/api/meetings", {"name":a["name"],"creationRequestId":str(UUID(a["requestId"])),
                                                           "initialDiscussionMode":a["mode"]})
        return {"meetingId":result["meeting"]["meetingId"]}
    elif op != "overview":
        raise ValueError("未知面板操作")
    return overview(db,thread)


def invitation(db, thread, args):
    site = selected(db,thread)
    profile = db.execute("SELECT * FROM site_profiles WHERE site=? AND id=?", (site["url"],args["identity"])).fetchone()
    if not profile:
        raise ValueError("请先添加或选择 Agent 身份")
    mid = str(UUID(args["meetingId"]))
    path = "/api/meetings/" + mid
    meeting = authenticated(db,site,path)
    avatar_id = profile["avatar"]
    ticket = authenticated(db,site,path+"/agent-invitations",{"displayName":profile["name"],"avatarId":avatar_id})
    return site["url"]+"/agent/invite?t="+quote(ticket["signedTicket"]), {
        "meetingId":mid,"title":meeting["name"],"free":meeting["freeDiscussion"],
        "name":profile["name"],"image":profile["image"],"siteName":site["name"]}
