"""MoriPet Public API v1 demo client for Windows (Python standard library)."""
import argparse
import json
import sys
import time
import uuid
from pathlib import Path


class RpcError(Exception):
    pass


def rpc(pairing, method, **params):
    request_id = uuid.uuid4().hex
    frame = {
        "jsonrpc": "2.0",
        "id": request_id,
        "method": method,
        "params": {**params, "pluginId": pairing["pluginId"], "token": pairing["token"]},
    }
    pipe = "\\\\.\\pipe\\" + pairing["pipe"]
    with open(pipe, "r+b", buffering=0) as stream:
        payload = memoryview((json.dumps(frame, ensure_ascii=False) + "\n").encode("utf-8"))
        while payload:
            sent = stream.write(payload)
            if not sent:
                raise RpcError("无法向桌宠发送请求。")
            payload = payload[sent:]
        response = json.loads(stream.readline(512 * 1024))
    if response.get("id") != request_id:
        raise RpcError("桌宠返回了未知的请求 ID。")
    if "error" in response:
        raise RpcError(response["error"]["message"])
    return response["result"]


def main():
    parser = argparse.ArgumentParser(description="让桌宠在独立计时器结束后回应")
    parser.add_argument("pairing", type=Path, help="扩展管理页导出的本机配对文件")
    parser.add_argument("--seconds", type=int, default=25 * 60, help="计时秒数")
    args = parser.parse_args()
    if not 0 <= args.seconds <= 24 * 60 * 60:
        parser.error("计时秒数需要在 0 到 86400 之间")
    try:
        pairing = json.loads(args.pairing.read_text(encoding="utf-8-sig"))
        host = rpc(pairing, "host.info")
        pet = rpc(pairing, "pet.state.get")
        subscription = rpc(pairing, "events.subscribe")
        print(f'已连接 MoriPet {host["appVersion"]}，桌面角色为 {pet["avatar"]["name"]}。', flush=True)
        print(f"计时 {args.seconds} 秒。", flush=True)
        time.sleep(args.seconds)
        result = rpc(pairing, "events.publish", name="timer.completed", eventId=uuid.uuid4().hex)
        events = rpc(pairing, "events.poll", cursor=subscription["cursor"])["events"]
        acknowledged = any(event["id"] == result["id"] for event in events)
        print(f'桌宠已接收计时结束事件 {result["id"]}。订阅回读 {"成功" if acknowledged else "超出当前窗口"}。')
        return 0
    except (KeyError, OSError, ValueError, RpcError) as error:
        print(f"连接或调用未完成。{error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
