#!/usr/bin/env python3
"""Small reusable stdio JSON-RPC client for the local TIA MCP server."""

from __future__ import annotations

import argparse
import json
import subprocess
import sys
import threading
from pathlib import Path
from typing import Any


ROOT = Path(__file__).resolve().parents[1]
EXE = ROOT / "src" / "TiaMcpServer" / "bin" / "Release" / "net48" / "TiaMcpServer.exe"


class ToolCallFailure(RuntimeError):
    """Raised when JSON-RPC or an MCP tool reports an unsuccessful call."""


def load_calls(path: Path) -> list[dict[str, Any]]:
    calls = json.loads(path.read_text(encoding="utf-8-sig"))
    if not isinstance(calls, list):
        raise ValueError(f"The call file must contain a JSON list: {path}")
    for index, call in enumerate(calls, start=1):
        if not isinstance(call, dict) or not isinstance(call.get("name"), str):
            raise ValueError(f"Invalid call at position {index} in {path}")
    return calls


def result_summary(tool_name: str, text: str, max_output_chars: int) -> tuple[str, Any]:
    parsed: Any = None
    summary = text
    try:
        parsed = json.loads(text)
        if isinstance(parsed, dict) and "requestedCount" in parsed:
            summary = json.dumps(
                {
                    "screenCreated": parsed.get("screenCreated"),
                    "requestedCount": parsed.get("requestedCount"),
                    "succeededCount": parsed.get("succeededCount"),
                    "failedCount": parsed.get("failedCount"),
                },
                ensure_ascii=False,
            )
        elif isinstance(parsed, list):
            summary = json.dumps(parsed, ensure_ascii=False)
    except json.JSONDecodeError:
        pass

    if tool_name != "InspectUnifiedReferenceScreen" and max_output_chars > 0:
        summary = summary[:max_output_chars]
    return summary, parsed


def validate_batch_result(tool_name: str, parsed: Any) -> None:
    if not isinstance(parsed, dict) or "requestedCount" not in parsed:
        return
    requested = int(parsed.get("requestedCount") or 0)
    succeeded = int(parsed.get("succeededCount") or 0)
    failed = int(parsed.get("failedCount") or 0)
    if failed != 0 or succeeded != requested:
        raise ToolCallFailure(
            f"Tool {tool_name} returned an incomplete batch: "
            f"requested={requested}, succeeded={succeeded}, failed={failed}"
        )


class TiaMcpClient:
    def __init__(
        self,
        exe: Path = EXE,
        client_name: str = "tia-mcp-adhoc",
        max_output_chars: int = 4000,
    ) -> None:
        self.exe = exe
        self.client_name = client_name
        self.max_output_chars = max_output_chars
        self.proc: subprocess.Popen[bytes] | None = None
        self.next_request_id = 100

    def __enter__(self) -> "TiaMcpClient":
        self.start()
        return self

    def __exit__(self, exc_type: object, exc: object, traceback: object) -> None:
        self.close()

    def start(self) -> None:
        if self.proc is not None:
            raise RuntimeError("The MCP client is already started")
        if not self.exe.is_file():
            raise FileNotFoundError(f"MCP server executable not found: {self.exe}")

        try:
            self.proc = subprocess.Popen(
                [str(self.exe), "--tia-major-version", "21", "--logging", "1"],
                stdin=subprocess.PIPE,
                stdout=subprocess.PIPE,
                stderr=subprocess.PIPE,
            )
            assert self.proc.stdin is not None
            assert self.proc.stdout is not None
            assert self.proc.stderr is not None

            stderr = self.proc.stderr

            def drain_stderr() -> None:
                for raw_line in iter(stderr.readline, b""):
                    line = raw_line.decode("utf-8", errors="replace").rstrip()
                    if line:
                        print(f"SERVER: {line}", file=sys.stderr, flush=True)

            threading.Thread(target=drain_stderr, daemon=True).start()
            self._send(
                {
                    "jsonrpc": "2.0",
                    "id": 1,
                    "method": "initialize",
                    "params": {
                        "protocolVersion": "2024-11-05",
                        "capabilities": {},
                        "clientInfo": {"name": self.client_name, "version": "1.1"},
                    },
                }
            )
            init = self._read_response(1)
            if "error" in init:
                raise ToolCallFailure(str(init["error"]))
            print("INIT: OK", flush=True)
            self._send({"jsonrpc": "2.0", "method": "notifications/initialized"})
        except Exception:
            self.close()
            raise

    def list_tools(self) -> list[dict[str, Any]]:
        tools = []
        params = {}
        seen = set()
        while True:
            request_id = self.next_request_id
            self.next_request_id += 1
            self._send({"jsonrpc": "2.0", "id": request_id, "method": "tools/list", "params": params})
            response = self._read_response(request_id)
            if "error" in response:
                raise ToolCallFailure(str(response["error"]))
            result = response["result"]
            tools.extend(result["tools"])
            cursor = result.get("nextCursor")
            if not cursor:
                return tools
            if cursor in seen:
                raise ToolCallFailure("Repeated tools/list cursor")
            seen.add(cursor)
            params = {"cursor": cursor}

    def call_tool(self, tool_name: str, arguments: dict[str, Any] | None = None) -> Any:
        if self.proc is None:
            raise RuntimeError("The MCP client has not been started")

        request_id = self.next_request_id
        self.next_request_id += 1
        print(f"CALL {tool_name}: START", flush=True)
        self._send(
            {
                "jsonrpc": "2.0",
                "id": request_id,
                "method": "tools/call",
                "params": {"name": tool_name, "arguments": arguments or {}},
            }
        )
        response = self._read_response(request_id)
        if "error" in response:
            error = json.dumps(response["error"], ensure_ascii=False)
            print(f"CALL {tool_name}: ERROR {error}", flush=True)
            raise ToolCallFailure(error)

        result = response.get("result", {})
        content = result.get("content", [])
        text = content[0].get("text", "") if content else ""
        summary, parsed = result_summary(tool_name, text, self.max_output_chars)
        print(f"CALL {tool_name}: DONE {summary}", flush=True)

        if result.get("isError"):
            raise ToolCallFailure(f"Tool {tool_name} returned isError")
        validate_batch_result(tool_name, parsed)
        return parsed if parsed is not None else text

    def _send(self, message: dict[str, Any]) -> None:
        assert self.proc is not None and self.proc.stdin is not None
        self.proc.stdin.write(
            (json.dumps(message, separators=(",", ":")) + "\n").encode("utf-8")
        )
        self.proc.stdin.flush()

    def _read_response(self, expected_id: int) -> dict[str, Any]:
        assert self.proc is not None and self.proc.stdout is not None
        while True:
            raw_line = self.proc.stdout.readline()
            if not raw_line:
                raise ToolCallFailure(
                    f"MCP server closed while waiting for response {expected_id}"
                )
            try:
                message = json.loads(raw_line.decode("utf-8"))
            except json.JSONDecodeError:
                continue
            if message.get("id") == expected_id:
                return message

    def close(self) -> None:
        if self.proc is None:
            return
        proc = self.proc
        self.proc = None
        try:
            if proc.stdin is not None:
                proc.stdin.close()
            if proc.poll() is None:
                proc.terminate()
                try:
                    proc.wait(timeout=10)
                except subprocess.TimeoutExpired:
                    proc.kill()
                    proc.wait(timeout=5)
        finally:
            if proc.stdout is not None:
                proc.stdout.close()
            if proc.stderr is not None:
                proc.stderr.close()


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("calls_file", type=Path, nargs="?")
    parser.add_argument("--list-tools", action="store_true", help="Print the server tool names and schemas")
    parser.add_argument("--exe", type=Path, default=EXE)
    parser.add_argument("--client-name", default="tia-mcp-adhoc")
    parser.add_argument("--max-output-chars", type=int, default=4000)
    arguments = parser.parse_args()

    try:
        if not arguments.calls_file and not arguments.list_tools:
            parser.error("provide a calls file or --list-tools")
        calls = load_calls(arguments.calls_file) if arguments.calls_file else []
        with TiaMcpClient(
            exe=arguments.exe,
            client_name=arguments.client_name,
            max_output_chars=arguments.max_output_chars,
        ) as client:
            if arguments.list_tools:
                print(json.dumps(client.list_tools(), indent=2))
            for call in calls:
                client.call_tool(call["name"], call.get("arguments", {}))
    except (OSError, ValueError, ToolCallFailure, RuntimeError) as error:
        print(f"CLIENT: ERROR {error}", file=sys.stderr, flush=True)
        raise SystemExit(1) from error


if __name__ == "__main__":
    main()
