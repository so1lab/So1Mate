"""So1Mate 本机模拟观众。只发送测试数据，不连接直播平台。"""
import getpass
import sys
import json
import socket
import time
import uuid


def run(code):
    port, token = code.strip().split(".", 1)
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as client:
        client.connect(("127.0.0.1", int(port)))
        client.settimeout(1)

        def send(kind, **fields):
            mid = uuid.uuid4().hex
            payload = dict(version=1, token=token, id=mid, kind=kind,
                           at=int(time.time() * 1000), **fields)
            client.send(json.dumps(payload, ensure_ascii=False).encode("utf-8"))
            reply = json.loads(client.recv(2048))
            if reply["id"] != mid:
                raise ValueError("响应不匹配，请重新连接")
            return reply

        returning = "--returning" in sys.argv
        arrived = False
        def identity(i):
            fields = {"actor": f"viewer{i}"}
            if returning and state.get("allowFans"):
                # Synthetic identities solely for local testing.
                fields.update(room="713634558fee4677b33579881dcb827e",
                              fan=uuid.uuid5(uuid.NAMESPACE_URL, f"so1mate-demo-guest-{i}").hex)
            return fields

        last_round = last_poll = None
        while True:
            state = send("ping")
            current = state.get("round")
            poll = state.get("poll")
            if current and state["playing"] and not state["paused"]:
                if returning and state.get("allowFans") and not arrived and not poll:
                    arrived = True
                    for i in range(5):
                        print("模拟进场", send("enter", round=current, **identity(i))["result"])
                elif poll and poll != last_poll:
                    last_poll = poll
                    for i, key in enumerate("BABBA"):
                        print("模拟选票", key, send("comment", round=current,
                              poll=poll, text=key, **identity(i))["result"])
                elif (not poll and state["allowText"] and current != last_round
                      and state["revision"] >= 1):
                    last_round = current
                    for i, msg in enumerate(["今天给自己起个什么称号？", "加油呀",
                                             "你更相信运气还是直觉？", "加油呀",
                                             "要是翻车了你准备怪谁？"]):
                        print("模拟评论", send("comment", round=current,
                              text=msg, **identity(i))["result"])
            time.sleep(0.6)


if __name__ == "__main__":
    try:
        run(getpass.getpass("仅供本机试播。请输入配对码，Ctrl+C 停止："))
    except KeyboardInterrupt:
        pass
    except (OSError, ValueError, KeyError):
        print("连接已失效，请重新开启本机入口并核对配对码。")
