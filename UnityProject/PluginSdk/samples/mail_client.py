"""Read only the IMAP inbox unread count for MoriPet."""
import argparse
from getpass import getpass
import imaplib
import os
from pathlib import Path
import re
import ssl
import sys

from connector_worker import RpcError, load_pairing, require_host, run_worker


def unread_count(host, port, username, password):
    try:
        with imaplib.IMAP4_SSL(host, port, ssl_context=ssl.create_default_context(), timeout=5) as inbox:
            try:
                inbox.login(username, password)
            except imaplib.IMAP4.abort:
                raise
            except imaplib.IMAP4.error:
                return False, "邮箱拒绝登录。请检查邮箱地址、IMAP 设置和应用授权码。"
            status, rows = inbox.status("INBOX", "(UNSEEN)")
            response = b" ".join(row for row in rows if isinstance(row, bytes))
            match = re.search(rb"\bUNSEEN\s+([0-9]{1,10})\b", response, re.IGNORECASE)
            if status == "OK" and match:
                return True, f"收件箱有 {int(match[1])} 封未读邮件。"
    except ssl.SSLCertVerificationError:
        return False, "邮箱的 TLS 证书验证失败。"
    except (OSError, imaplib.IMAP4.error):
        return False, "邮箱连接或 IMAP 查询失败。请检查服务器地址、端口和网络。"
    return False, "邮箱没有返回可用的未读统计。"


def main():
    parser = argparse.ArgumentParser(description="守一桌伴 · 邮箱未读查询")
    parser.add_argument("pairing", type=Path, help="邮箱扩展的配对文件")
    parser.add_argument("--user", help="完整邮箱地址")
    parser.add_argument("--host", default="imap.qq.com", help="IMAP 服务器，默认 imap.qq.com")
    parser.add_argument("--port", type=int, default=993, help="IMAP TLS 端口，默认 993")
    parser.add_argument("--simulate-unread", type=int, help="离线测试时返回的未读数量")
    args = parser.parse_args()
    if not 1 <= args.port <= 65535:
        parser.error("IMAP 端口超出范围。")
    if args.simulate_unread is not None and not 0 <= args.simulate_unread <= 9_999_999:
        parser.error("模拟未读数超出范围。")
    if args.simulate_unread is None and not args.user:
        parser.error("连接真实邮箱需要 --user。")

    try:
        pairing = load_pairing(args.pairing, "mori.mail")
        require_host(pairing)
        password = None
        if args.simulate_unread is None:
            password = os.environ.get("MORIPET_IMAP_APP_PASSWORD") or getpass("邮箱应用授权码：")
            values = (args.user, password)
            if any(not value or not value.isascii() or any(ord(char) < 32 or ord(char) == 127 for char in value)
                   for value in values):
                parser.error("邮箱地址和授权码须为可打印 ASCII 字符。")

        def run_tool(tool_id):
            if tool_id != "unread-count":
                return False, "邮箱连接器未实现这项能力。"
            if args.simulate_unread is not None:
                return True, f"模拟收件箱有 {args.simulate_unread} 封未读邮件。"
            return unread_count(args.host, args.port, args.user, password)

        print("邮箱连接器在线，等待桌宠查询。" if args.simulate_unread is None else
              "邮箱连接器在线（离线模拟）。", flush=True)
        run_worker(pairing, run_tool)
    except KeyboardInterrupt:
        return 0
    except (OSError, ValueError, RpcError):
        print("邮箱连接器停止。请确认桌宠正在运行、扩展已启用且配对文件有效。", file=sys.stderr)
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
