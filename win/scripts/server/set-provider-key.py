#!/usr/bin/env python3
"""Legacy SSH input helper; update the same store as the admin website."""
import os
from pathlib import Path
import re
import sys
import json
import urllib.request

if os.geteuid() != 0:
    sys.exit("Root is required to read this service's admin credential.")
key = sys.stdin.readline(512).strip()
if not re.fullmatch(r"[A-Za-z0-9_-]{16,256}", key):
    sys.exit("Invalid provider key format.")
admin = next(line.split("=", 1)[1] for line in Path("/etc/aurora-gateway/credentials.env").read_text().splitlines() if line.startswith("AURORA_GATEWAY_ADMIN_KEY="))
headers = {"Authorization": "Bearer " + admin, "Content-Type": "application/json"}
url = "http://127.0.0.1:5284/admin/provider"
try:
    with urllib.request.urlopen(urllib.request.Request(url, headers=headers), timeout=10) as response:
        status = json.load(response)
    body = json.dumps({"key": key, "light_model": status["light_model"], "pro_model": status["pro_model"]}).encode()
    with urllib.request.urlopen(urllib.request.Request(url, data=body, headers=headers, method="PUT"), timeout=10) as response:
        response.read()
except Exception:
    sys.exit("Provider update failed; no credential details were printed.")
print("DeepSeek key saved on the server; new requests use it immediately.")
