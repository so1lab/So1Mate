"""Account probes and workers packaged with the Windows desktop application."""
import argparse
import json
import os
import sys
from threading import Thread
from urllib.error import HTTPError, URLError
from urllib.request import HTTPRedirectHandler, Request, build_opener

from connector_worker import RpcError, require_host, run_worker
from mail_client import unread_count
from qq_client import RecentEvents, make_server

QQ_TOKEN_URL = "https://bots.qq.com/app/getAppAccessToken"


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def verify_qq(account, secret, url=QQ_TOKEN_URL):
    request = Request(url, data=json.dumps({"appId": account, "clientSecret": secret}).encode(),
                      headers={"Content-Type": "application/json"}, method="POST")
    try:
        with build_opener(NoRedirect).open(request, timeout=8) as reply:
            payload = json.loads(reply.read(16 * 1024))
    except HTTPError as error:
        if error.code in (400, 401, 403):
            return False, "QQ 开放平台拒绝验证。请核对机器人的 AppID、AppSecret 和平台访问设置。"
        return False, f"QQ 开放平台暂未完成验证（HTTP {error.code}）。"
    except (URLError, OSError):
        return False, "未能连接 QQ 开放平台。请检查网络和 TLS 后重试。"
    except ValueError:
        return False, "QQ 开放平台返回了无法解析的结果。"
    if isinstance(payload, dict) and isinstance(payload.get("access_token"), str) and payload["access_token"]:
        return True, "QQ 开放平台已验证机器人凭据。"
    return False, "QQ 开放平台未签发凭证。请核对 AppID、AppSecret 和平台访问设置。"


def emit(phase, detail=None, ok=False):
    print(json.dumps({"phase": phase, "detail": detail, "ok": ok}), flush=True)


def run_probe(plugin_id, binding):
    if plugin_id == "mori.mail":
        ok, summary = unread_count(binding["host"], binding["port"], binding["account"], binding["secret"])
    else:
        ok, summary = verify_qq(binding["account"], binding["secret"])
    emit("probe", summary, ok)


def run_connection(plugin_id, binding, pairing):
    require_host(pairing)
    if plugin_id == "mori.mail":
        def handle(tool_id):
            if tool_id != "unread-count":
                return False, "邮箱连接器未实现此能力。"
            ok, detail = unread_count(binding["host"], binding["port"], binding["account"], binding["secret"])
            emit("ready", detail, ok)
            return ok, detail

        emit("ready", "邮箱连接器已启动，等待桌宠查询。", True)
        run_worker(pairing, handle, print_results=False)
        return

    recent = RecentEvents(pairing, False, report=emit)
    path = "/qq/callback/" + binding["route"]
    try:
        server = make_server(binding["port"], path, binding["account"], binding["secret"], recent)
    except OSError:
        emit("error", "本机回调端口无法监听。请确认端口空闲并重新绑定。")
        return
    with server:
        thread = Thread(target=server.serve_forever, daemon=True)
        thread.start()
        try:
            emit("waiting_callback", "本机回调已监听，等待 QQ 平台验证或首条已签名的消息。", True)
            run_worker(pairing, recent.run_tool, print_results=False)
        finally:
            server.shutdown()


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("mode", choices=("probe", "worker"))
    parser.add_argument("plugin", choices=("mori.qq", "mori.mail"))
    args = parser.parse_args()
    try:
        data = json.loads(sys.stdin.readline(16 * 1024))

        def watch_parent():
            sys.stdin.read()
            os._exit(0)

        if args.mode == "probe":
            run_probe(args.plugin, data["binding"])
        else:
            Thread(target=watch_parent, daemon=True).start()
            run_connection(args.plugin, data["binding"], data["pairing"])
    except (OSError, ValueError, KeyError, RpcError):
        emit("error", "连接器已停止，请检查扩展状态后重试。")
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
