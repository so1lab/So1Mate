"""Expose MoriPet's paired public API to a local stdio MCP client."""
import argparse
import json
import sys
from pathlib import Path
from typing import Literal

from mcp.server.fastmcp import FastMCP

# In the built player the public client is beside this file.
if not Path(__file__).with_name("timer_client.py").is_file():
    sys.path.insert(0, str(Path(__file__).resolve().parents[1] / "timer"))
from timer_client import RpcError, rpc


def build_server(pairing_path: Path):
    pairing = json.loads(pairing_path.read_text(encoding="utf-8-sig"))
    if pairing.get("pluginId") != "mori.agent" or pairing.get("apiVersion") != 1:
        raise ValueError("请选择「智能体桌宠接口」导出的 v1 配对文件。")
    server = FastMCP("守一桌伴")

    def invoke(method, **params):
        try:
            return rpc(pairing, method, **params)
        except OSError as error:
            raise ValueError("桌宠连接中断。请检查桌宠是否运行，再查询或重试。") from error
        except RpcError as error:
            raise ValueError(str(error)) from error

    @server.tool()
    def pet_state() -> dict:
        """读取当前角色、专注状态和允许自主使用的动作与表情。"""
        return invoke("pet.state.get", includePresentation=True)

    @server.tool()
    def pet_present(request_key: str, intent: Literal["attentive", "wave", "celebrate"] | None = None,
                    action_id: str | None = None, expression_id: str | None = None,
                    bubble: str | None = None, scene: Literal["greeting"] | None = None) -> dict:
        """欢迎用户时单独传 scene=greeting，由桌宠应用本机约定。重试同一请求时沿用 request_key 和参数。intent 与 action_id 二选一，也可只发气泡。返回回执 ID。"""
        values = {"intent": intent, "actionId": action_id, "expressionId": expression_id, "bubble": bubble, "scene": scene}
        return invoke("pet.present", requestKey=request_key, **{k: v for k, v in values.items() if v is not None})

    @server.tool()
    def pet_receipt(operation_id: str) -> dict:
        """根据本连接的回执 ID 查询桌宠实际发起了哪些表现。"""
        return invoke("operations.get", operationId=operation_id)

    return server


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("pairing", type=Path)
    build_server(parser.parse_args().pairing).run(transport="stdio")
