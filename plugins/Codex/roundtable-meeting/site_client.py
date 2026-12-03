"""HTTP and MCP transport for a configured RoundTable site."""
import json
from http.cookies import SimpleCookie
from urllib.parse import urlsplit
from urllib.request import HTTPRedirectHandler, Request, build_opener


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def site_url(value):
    parsed = urlsplit(value.strip())
    if (not parsed.hostname or parsed.username or parsed.password or parsed.query or parsed.fragment
            or parsed.path.strip("/") or parsed.scheme not in ("https", "http")):
        raise ValueError("请输入完整的圆桌站点地址")
    return f"{parsed.scheme}://{parsed.netloc.lower()}"


def post_request(url, data, headers):
    return Request(url, data=json.dumps(data).encode() if data is not None else None,
                   headers={"Content-Type": "application/json", **headers})


def api(site, path, data=None, cookie=""):
    req = post_request(site + path, data, {"Origin": site, "Cookie": cookie})
    with build_opener(NoRedirect()).open(req, timeout=30) as response:
        jar = SimpleCookie()
        for line in response.headers.get_all("Set-Cookie", []):
            jar.load(line)
        session = "; ".join(f"{key}={v.value}" for key, v in jar.items())
        raw = response.read()
        return json.loads(raw) if raw else None, session


class MeetingRpc:
    def __init__(self, site):
        self.url = site + "/mcp"
        self.headers = {"Accept": "application/json, text/event-stream", "X-RoundTable-Mode": "rooms"}
        self.seq = 0
        result = self.request("initialize", {"protocolVersion": "2025-06-18", "capabilities": {},
                                          "clientInfo": {"name": "roundtable-meeting", "version": "0.2.13"}})
        self.headers["MCP-Protocol-Version"] = result["protocolVersion"]
        self.request("notifications/initialized", {}, True)

    def request(self, method, params, notification=False):
        self.seq += 1
        packet = {"jsonrpc": "2.0", "method": method, "params": params}
        if not notification:
            packet["id"] = self.seq
        req = post_request(self.url, packet, self.headers)
        with build_opener(NoRedirect()).open(req, timeout=45) as response:
            if response.headers.get("Mcp-Session-Id"):
                self.headers["Mcp-Session-Id"] = response.headers["Mcp-Session-Id"]
            if notification:
                return
            if "text/event-stream" in response.headers.get("Content-Type", ""):
                lines = []
                for raw in response:
                    line = raw.decode().rstrip("\r\n")
                    if line.startswith("data:"):
                        lines.append(line[5:].lstrip())
                    elif not line and lines:
                        message = json.loads("\n".join(lines))
                        lines = []
                        if message.get("id") == self.seq:
                            break
                else:
                    raise ValueError("圆桌响应中断")
            else:
                message = json.load(response)
            if "error" in message:
                raise ValueError(message["error"]["message"])
            return message["result"]

    def close(self):
        if "Mcp-Session-Id" in self.headers:
            req = Request(self.url, headers=self.headers, method="DELETE")
            try:
                with build_opener(NoRedirect()).open(req, timeout=3):
                    pass
            except OSError:
                pass
