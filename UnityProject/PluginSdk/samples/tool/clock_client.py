"""A local read-only worker for the MoriPet capability extension."""
import argparse
from datetime import datetime
import json
from pathlib import Path
import time
import uuid

from timer_client import RpcError, rpc


def run(pairing):
    host = rpc(pairing, "host.info")
    if "capabilities.poll" not in host.get("features", []):
        raise RpcError("当前宿主未支持可调用能力。")
    print("本机时间连接器在线。按 Ctrl+C 退出。", flush=True)
    consecutive_errors = 0
    worker_id = uuid.uuid4().hex
    completion = None
    while True:
        try:
            if completion is not None:
                try:
                    rpc(pairing, "capabilities.complete", **completion)
                    print(completion["summary"], flush=True)
                except RpcError as error:
                    if "no longer accepting" not in str(error):
                        raise
                completion = None
            job = rpc(pairing, "capabilities.poll", workerId=worker_id)["job"]
            if job:
                ok = job["toolId"] == "local-time"
                summary = datetime.now().astimezone().strftime("本机时间 %Y-%m-%d %H:%M:%S") if ok else "连接器未实现这项能力。"
                completion = dict(operationId=job["id"], lease=job["lease"], ok=ok, summary=summary)
            consecutive_errors = 0
            time.sleep(0.8)
        except (OSError, RpcError, ValueError):
            consecutive_errors += 1
            if consecutive_errors >= 5:
                raise
            time.sleep(1)


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("pairing", type=Path, help="桌宠导出的本机能力示例配对文件")
    args = parser.parse_args()
    try:
        run(json.loads(args.pairing.read_text(encoding="utf-8-sig")))
    except KeyboardInterrupt:
        return 0
    except (OSError, RpcError, ValueError, KeyError) as error:
        print(f"连接器停止。{error}")
        return 1
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
