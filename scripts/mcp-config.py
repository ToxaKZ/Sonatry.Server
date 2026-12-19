#!/usr/bin/env python3
"""Write local MCP client connection files containing credential references."""
import argparse
import json
import shutil
from pathlib import Path

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument("--config", required=True, type=Path, help="Host configuration path")
parser.add_argument("--server", default="http://127.0.0.1:18760")
parser.add_argument("--token-credential", default="sonatry-host-read")
parser.add_argument("--output", type=Path)
args = parser.parse_args()
repository = Path(__file__).resolve().parents[1]
destination = (args.output or args.config.resolve().parent / "mcp-clients").resolve()
destination.mkdir(parents=True, exist_ok=True)
bridge = repository / "apps/Sonatry.Mcp/bin/Release/net10.0/Sonatry.Mcp.dll"
if not bridge.is_file():
    parser.error("Build apps/Sonatry.Mcp in Release before generating the connection files.")
command = shutil.which("dotnet")
if not command:
    parser.error("dotnet was not found on PATH.")
arguments = [str(bridge), "--server", args.server, "--config", str(args.config.resolve()), "--token-credential", args.token_credential]
configuration = {"command": command, "args": arguments}
(destination / "claude.json").write_text(json.dumps({"mcpServers": {"sonatry": configuration}}, indent=2) + "\n")
(destination / "codex.toml").write_text("[mcp_servers.sonatry]\ncommand = " + json.dumps(command) + "\nargs = " + json.dumps(arguments) + "\n")
print(destination)
