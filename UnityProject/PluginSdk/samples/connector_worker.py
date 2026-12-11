"""Run read-only connection tools over the MoriPet API v1 named pipe."""
import json
import time
import uuid

try:
    from timer_client import RpcError, rpc
except ModuleNotFoundError:
    from timer.timer_client import RpcError, rpc


def load_pairing(path, plugin_id):
    pairing = json.loads(path.read_text(encoding="utf-8-sig"))
    if (not isinstance(pairing, dict) or pairing.get("pluginId") != plugin_id
            or any(not isinstance(pairing.get(key), str) or not pairing[key]
                   for key in ("pipe", "token"))):
        raise ValueError("请选择对应扩展导出的配对文件。")
    return pairing


def require_host(pairing):
    host = rpc(pairing, "host.info")
    if "capabilities.poll" not in host.get("features", []):
        raise RpcError("当前桌宠版本未支持可调用能力。")


def run_worker(pairing, run_tool, print_results=True):
    worker_id = uuid.uuid4().hex
    completion = None
    failures = 0
    while True:
        try:
            if completion is not None:
                try:
                    rpc(pairing, "capabilities.complete", **completion)
                    if print_results:
                        print(completion["summary"], flush=True)
                except RpcError as error:
                    if "no longer accepting" not in str(error):
                        raise
                completion = None
            job = rpc(pairing, "capabilities.poll", workerId=worker_id)["job"]
            if job:
                ok, summary = run_tool(job["toolId"])
                completion = dict(operationId=job["id"], lease=job["lease"], ok=ok, summary=summary)
            else:
                time.sleep(0.7)
            failures = 0
        except (OSError, RpcError, ValueError):
            failures += 1
            if failures >= 5:
                raise
            time.sleep(1)
