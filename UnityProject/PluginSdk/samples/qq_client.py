"""Receive official QQ Bot events and expose a local notification count."""
import argparse
from collections import OrderedDict
from functools import partial
from getpass import getpass
import hashlib
from http.server import BaseHTTPRequestHandler, HTTPServer
import json
import os
from pathlib import Path
import re
import secrets
import sys
from threading import Lock, Thread
import time

from connector_worker import RpcError, load_pairing, require_host, rpc, run_worker


EVENTS = {
    "C2C_MESSAGE_CREATE": "QQ 机器人收到一条私聊消息。",
    "GROUP_AT_MESSAGE_CREATE": "QQ 群里有人提到了机器人。",
    "AT_MESSAGE_CREATE": "QQ 频道里有人提到了机器人。",
}
ACK = {"op": 12}
MAX_BODY = 64 * 1024


class RecentEvents:
    def __init__(self, pairing, simulated, report=None):
        self.pairing = pairing
        self.simulated = simulated
        self.report = report
        self.items = OrderedDict()
        self.lock = Lock()

    def notify(self, name, event_id, summary):
        with self.lock:
            self.expire()
            if event_id in self.items:
                return
            receipt = rpc(self.pairing, "events.publish", name=name, eventId=event_id, summary=summary)
            self.items[event_id] = time.monotonic()
            if len(self.items) > 512:
                self.items.popitem(last=False)
            if not receipt["duplicate"]:
                if self.report is not None:
                    self.report("receiving")
                else:
                    print(summary, flush=True)

    def expire(self):
        cutoff = time.monotonic() - 30 * 60
        while self.items and next(iter(self.items.values())) < cutoff:
            self.items.popitem(last=False)

    def run_tool(self, tool_id):
        if tool_id != "recent-messages":
            return False, "QQ 连接器未实现这项能力。"
        with self.lock:
            self.expire()
            count = len(self.items)
        source = "模拟 QQ 机器人" if self.simulated else "QQ 机器人连接器"
        if not self.simulated and not count:
            return True, "QQ 连接器当前没有收到可统计的通知。请确认 QQ 后台已配置回调并已订阅事件。"
        if count == 512:
            return True, f"{source}最近 30 分钟至少收到 512 条通知。"
        return True, f"{source}最近 30 分钟收到 {count} 条通知。"


def fresh_timestamp(value):
    return (isinstance(value, str) and re.fullmatch(r"[0-9]{9,12}", value)
            and abs(time.time() - int(value)) <= 300)


class CallbackServer(HTTPServer):
    def get_request(self):
        connection, address = super().get_request()
        connection.settimeout(3)
        return connection, address


class CallbackHandler(BaseHTTPRequestHandler):
    def __init__(self, *args, path, app_id, private_key, invalid_signature, recent, **kwargs):
        self.callback_path = path
        self.app_id = app_id
        self.private_key = private_key
        self.public_key = private_key.public_key()
        self.invalid_signature = invalid_signature
        self.recent = recent
        super().__init__(*args, **kwargs)

    def log_message(self, *args):
        pass

    def reply(self, status, payload=None):
        body = b"" if payload is None else json.dumps(payload).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_POST(self):
        if self.path != self.callback_path:
            return self.reply(404)
        if self.headers.get_all("X-Bot-Appid") != [self.app_id]:
            return self.reply(403)
        sizes = self.headers.get_all("Content-Length", [])
        if (len(sizes) != 1 or not re.fullmatch(r"[0-9]{1,6}", sizes[0])
                or self.headers.get("Transfer-Encoding") is not None):
            return self.reply(400)
        length = int(sizes[0])
        if not 0 < length <= MAX_BODY:
            return self.reply(413)
        raw = self.rfile.read(length)
        try:
            event = json.loads(raw.decode("utf-8"))
        except (ValueError, RecursionError):
            return self.reply(400)
        if not isinstance(event, dict) or type(event.get("op")) is not int:
            return self.reply(400)
        if event["op"] == 13:
            return self.challenge(event.get("d"))
        if not self.verify_signature(raw):
            return self.reply(403)
        if event["op"] != 0:
            return self.reply(400)
        category = event.get("t")
        if not isinstance(category, str) or category not in EVENTS:
            return self.reply(200, ACK)
        event_data = event.get("d")
        event_id = event.get("id") or (event_data.get("id") if isinstance(event_data, dict) else None)
        if not isinstance(event_id, str) or not re.fullmatch(r"[\x21-\x7e]{1,256}", event_id):
            return self.reply(400)
        key = hashlib.sha256(f"{self.app_id}:{category}:{event_id}".encode("ascii")).hexdigest()
        try:
            self.recent.notify("message.received", key, EVENTS[category])
        except (OSError, ValueError, RpcError):
            return self.reply(503)
        return self.reply(200, ACK)

    def challenge(self, data):
        if not isinstance(data, dict):
            return self.reply(400)
        token, timestamp = data.get("plain_token"), data.get("event_ts")
        if (not isinstance(token, str) or not re.fullmatch(r"[a-zA-Z0-9_-]{1,128}", token)
                or not fresh_timestamp(timestamp)):
            return self.reply(403)
        signature = self.private_key.sign((timestamp + token).encode("ascii"))
        self.reply(200, {"plain_token": token, "signature": signature.hex()})
        if self.recent.report is not None:
            self.recent.report("callback")

    def verify_signature(self, raw):
        timestamps = self.headers.get_all("X-Signature-Timestamp", [])
        signatures = self.headers.get_all("X-Signature-Ed25519", [])
        if (len(timestamps) != 1 or not fresh_timestamp(timestamps[0])
                or len(signatures) != 1 or not re.fullmatch(r"[a-fA-F0-9]{128}", signatures[0])):
            return False
        try:
            self.public_key.verify(bytes.fromhex(signatures[0]), timestamps[0].encode("ascii") + raw)
        except self.invalid_signature:
            return False
        return True


def make_server(port, path, app_id, secret, recent):
    from cryptography.exceptions import InvalidSignature
    from cryptography.hazmat.primitives.asymmetric.ed25519 import Ed25519PrivateKey

    seed = secret.encode("utf-8")
    seed = (seed * ((32 + len(seed) - 1) // len(seed)))[:32]
    handler = partial(CallbackHandler, path=path, app_id=app_id, recent=recent,
                      private_key=Ed25519PrivateKey.from_private_bytes(seed), invalid_signature=InvalidSignature)
    return CallbackServer(("127.0.0.1", port), handler)


def main():
    parser = argparse.ArgumentParser(description="守一桌伴 · QQ 机器人通知")
    parser.add_argument("pairing", type=Path, help="QQ 扩展的配对文件")
    parser.add_argument("--app-id", help="QQ 开放平台的机器人 AppID")
    parser.add_argument("--port", type=int, default=18765, help="本机回调端口，默认 18765")
    parser.add_argument("--route-id", help="公开代理所使用的随机回调路径标识")
    parser.add_argument("--simulate", action="store_true", help="发布一条本机模拟通知")
    args = parser.parse_args()
    if not args.simulate and not re.fullmatch(r"[0-9]{1,32}", args.app_id or ""):
        parser.error("连接真实机器人需要数字格式的 --app-id。")
    if not 1 <= args.port <= 65535:
        parser.error("回调端口超出范围。")
    route_id = args.route_id or secrets.token_urlsafe(24)
    if not re.fullmatch(r"[a-zA-Z0-9_-]{20,80}", route_id):
        parser.error("回调路径标识须为 20 至 80 位字母、数字、下划线或连字符。")

    try:
        pairing = load_pairing(args.pairing, "mori.qq")
        require_host(pairing)
        recent = RecentEvents(pairing, args.simulate)
        if args.simulate:
            recent.notify("message.sample", secrets.token_hex(16), "这是一条 QQ 连接测试通知。")
            run_worker(pairing, recent.run_tool)
        else:
            secret = os.environ.get("MORIPET_QQ_BOT_SECRET") or getpass("QQ 机器人 Bot Secret：")
            if not secret:
                parser.error("Bot Secret 不能为空。")
            path = f"/qq/callback/{route_id}"
            with make_server(args.port, path, args.app_id, secret, recent) as server:
                thread = Thread(target=server.serve_forever, daemon=True)
                thread.start()
                try:
                    print(f"QQ 本机回调 http://127.0.0.1:{args.port}{path} 已启动，等待 QQ 平台通知。", flush=True)
                    run_worker(pairing, recent.run_tool)
                finally:
                    server.shutdown()
    except KeyboardInterrupt:
        return 0
    except ImportError:
        print("接收平台回调需要先安装 cryptography。", file=sys.stderr)
        return 1
    except (OSError, ValueError, RpcError):
        print("QQ 连接器停止。请确认桌宠正在运行、扩展已启用、配对有效且回调端口空闲。", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
