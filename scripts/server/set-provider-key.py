#!/usr/bin/env python3
"""Receive provider key via encrypted SSH stdin; never print credentials."""
import os
from pathlib import Path
import re
import subprocess
import sys
import tempfile

if os.geteuid() != 0:
    sys.exit("Root is required to update this service's credentials.")
key = sys.stdin.readline(512).strip()
if not re.fullmatch(r"[A-Za-z0-9_-]{16,256}", key):
    sys.exit("Invalid provider key format.")
target = Path("/etc/aurora-gateway/credentials.env")
lines = target.read_text().splitlines()
lines = [line for line in lines if not line.startswith("DEEPSEEK_API_KEY=")]
lines.append("DEEPSEEK_API_KEY=" + key)
descriptor, name = tempfile.mkstemp(dir=target.parent, prefix="credentials.")
try:
    with os.fdopen(descriptor, "w") as output:
        os.fchmod(output.fileno(), 0o600)
        output.write("\n".join(lines) + "\n")
        output.flush()
        os.fsync(output.fileno())
    os.replace(name, target)
finally:
    if os.path.exists(name):
        os.unlink(name)
subprocess.run(["systemctl", "restart", "aurora-gateway.service"], check=True)
print("DeepSeek key saved on the server; Aurora gateway restarted.")
