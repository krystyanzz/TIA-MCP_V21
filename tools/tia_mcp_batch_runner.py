#!/usr/bin/env python3
"""Run ordered MCP call batches through one server with durable checkpoints."""

from __future__ import annotations

import argparse
import hashlib
import json
import sys
from datetime import datetime, timezone
from pathlib import Path
from typing import Any

from tia_mcp_client import EXE, TiaMcpClient, ToolCallFailure, load_calls


def now_utc() -> str:
    return datetime.now(timezone.utc).isoformat()


def manifest_hash(paths: list[Path]) -> str:
    digest = hashlib.sha256()
    for path in paths:
        digest.update(path.name.encode("utf-8"))
        digest.update(b"\0")
        digest.update(path.read_bytes())
        digest.update(b"\0")
    return digest.hexdigest()


def write_state(path: Path, state: dict[str, Any]) -> None:
    path.parent.mkdir(parents=True, exist_ok=True)
    temporary = path.with_suffix(path.suffix + ".tmp")
    temporary.write_text(
        json.dumps(state, ensure_ascii=False, indent=2) + "\n",
        encoding="utf-8",
        newline="\r\n",
    )
    temporary.replace(path)


def batch_calls(path: Path) -> tuple[list[dict[str, Any]], list[dict[str, Any]]]:
    calls = load_calls(path)
    connect = [call for call in calls if call["name"] == "ConnectToProject"]
    work = [call for call in calls if call["name"] != "ConnectToProject"]
    if len(connect) != 1:
        raise ValueError(f"Expected exactly one ConnectToProject call in {path}")
    if not work:
        raise ValueError(f"No work calls found in {path}")
    return connect, work


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("batch_directory", type=Path)
    parser.add_argument("--pattern", default="[0-9][0-9]_create.json")
    parser.add_argument("--state-file", type=Path)
    parser.add_argument("--exe", type=Path, default=EXE)
    parser.add_argument("--plan-only", action="store_true")
    parser.add_argument("--reset-state", action="store_true")
    parser.add_argument(
        "--resolve-inflight",
        choices=("complete", "retry"),
        help="Resolve a previously interrupted batch only after inspecting the screen.",
    )
    arguments = parser.parse_args()

    batch_directory = arguments.batch_directory.resolve()
    batch_paths = sorted(batch_directory.glob(arguments.pattern))
    if not batch_paths:
        raise SystemExit(f"No batch files matched {arguments.pattern!r} in {batch_directory}")

    loaded = [(path, *batch_calls(path)) for path in batch_paths]
    project_paths = {
        str(connect[0].get("arguments", {}).get("projectPath", ""))
        for _, connect, _ in loaded
    }
    if len(project_paths) != 1 or not next(iter(project_paths)):
        raise SystemExit("All batches must use the same non-empty projectPath")

    fingerprint = manifest_hash(batch_paths)
    state_path = (
        arguments.state_file.resolve()
        if arguments.state_file
        else batch_directory / "batch-runner-state.json"
    )
    if arguments.plan_only:
        print(
            json.dumps(
                {
                    "batchDirectory": str(batch_directory),
                    "projectPath": next(iter(project_paths)),
                    "batchCount": len(batch_paths),
                    "batches": [path.name for path in batch_paths],
                    "manifestSha256": fingerprint,
                    "stateFile": str(state_path),
                },
                ensure_ascii=False,
                indent=2,
            )
        )
        return

    if arguments.reset_state and state_path.exists():
        state_path.unlink()

    if state_path.exists():
        state = json.loads(state_path.read_text(encoding="utf-8-sig"))
        if state.get("manifestSha256") != fingerprint:
            raise SystemExit(
                "The batch manifest changed after the checkpoint was created. "
                "Inspect/clean the target screen before using --reset-state."
            )
    else:
        state = {
            "version": 1,
            "manifestSha256": fingerprint,
            "projectPath": next(iter(project_paths)),
            "createdAtUtc": now_utc(),
            "updatedAtUtc": now_utc(),
            "status": "ready",
            "inFlight": None,
            "completedFiles": [],
        }
        write_state(state_path, state)

    in_flight = state.get("inFlight")
    if in_flight:
        if arguments.resolve_inflight is None:
            raise SystemExit(
                f"Batch {in_flight!r} was interrupted and its project state is uncertain. "
                "Inspect the screen, then rerun with --resolve-inflight complete or retry."
            )
        if arguments.resolve_inflight == "complete":
            if in_flight not in state["completedFiles"]:
                state["completedFiles"].append(in_flight)
        state["inFlight"] = None
        state["updatedAtUtc"] = now_utc()
        state["status"] = "ready"
        state.pop("lastError", None)
        write_state(state_path, state)

    completed = set(state.get("completedFiles", []))
    connect_arguments = loaded[0][1][0].get("arguments", {})

    try:
        with TiaMcpClient(
            exe=arguments.exe,
            client_name="tia-mcp-batch-runner",
            max_output_chars=4000,
        ) as client:
            client.call_tool("ConnectToProject", connect_arguments)
            for path, _, work_calls in loaded:
                if path.name in completed:
                    print(f"BATCH {path.name}: SKIP (checkpoint complete)", flush=True)
                    continue

                state["status"] = "running"
                state["inFlight"] = path.name
                state["updatedAtUtc"] = now_utc()
                write_state(state_path, state)
                print(f"BATCH {path.name}: START", flush=True)
                for call in work_calls:
                    client.call_tool(call["name"], call.get("arguments", {}))
                print(f"BATCH {path.name}: DONE", flush=True)

                state["completedFiles"].append(path.name)
                completed.add(path.name)
                state["inFlight"] = None
                state["updatedAtUtc"] = now_utc()
                write_state(state_path, state)

        state["status"] = "complete"
        state.pop("lastError", None)
        state["completedAtUtc"] = now_utc()
        state["updatedAtUtc"] = now_utc()
        write_state(state_path, state)
        print("ALL_BATCHES_DONE", flush=True)
    except (OSError, ValueError, ToolCallFailure, RuntimeError) as error:
        state["status"] = "interrupted"
        state["updatedAtUtc"] = now_utc()
        state["lastError"] = str(error)
        write_state(state_path, state)
        print(f"BATCH_RUNNER: ERROR {error}", file=sys.stderr, flush=True)
        raise SystemExit(1) from error


if __name__ == "__main__":
    main()
