"""Same-user client for the running Aurora Windows control API (stdlib only)."""
import argparse
import json
import os
from pathlib import Path
import re
import time
import urllib.error
import urllib.parse
import urllib.request
import uuid


class AuroraApiError(RuntimeError):
    def __init__(self, message, *, status=None, code=None, job=None):
        super().__init__(message)
        self.status, self.code, self.job = status, code, job


def _unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError("Duplicate JSON field: " + key)
        result[key] = value
    return result


class AuroraAPI:
    def __init__(self, connection=None):
        base = Path(os.environ.get("LOCALAPPDATA", str(Path.home() / "AppData" / "Local")))
        path = Path(connection) if connection else base / "ClearDesk" / "control-api" / "connection.json"
        try:
            descriptor = json.loads(path.read_text(encoding="utf-8-sig"), object_pairs_hook=_unique)
        except (OSError, ValueError) as error:
            raise AuroraApiError("请先在 Aurora 的“更多功能 → 本机 API”中启用接口。") from error
        endpoint, token = descriptor.get("endpoint", ""), descriptor.get("token", "")
        parsed = urllib.parse.urlsplit(endpoint)
        if (parsed.scheme != "http" or parsed.hostname != "127.0.0.1" or parsed.port is None
                or parsed.username or parsed.password or parsed.query or parsed.fragment
                or parsed.path not in ("", "/") or not re.fullmatch(r"[0-9a-fA-F]{64}", token)):
            raise AuroraApiError("本机 API 连接信息无效；不会向其他主机发送令牌。")
        self._endpoint, self._token = endpoint.rstrip("/"), token
        self.instance_id = descriptor.get("instance_id")
        info = self.info()
        if info.get("instance_id") != self.instance_id:
            raise AuroraApiError("Aurora API 实例已变化，请重新连接。")

    def _request(self, method, path, data=None, key=None, binary=False):
        if not path.startswith("/v1/") or "://" in path:
            raise ValueError("Only local /v1 routes are supported")
        headers = {"Authorization": "Bearer " + self._token}
        body = None
        if data is not None:
            body = json.dumps(data, ensure_ascii=False, allow_nan=False).encode("utf-8")
            headers["Content-Type"] = "application/json"
        if key is not None:
            headers["Idempotency-Key"] = key
        request = urllib.request.Request(self._endpoint + path, body, headers, method=method)
        # Do not inherit proxy configuration for a credential-bearing loopback request.
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), _NoRedirect())
        try:
            with opener.open(request, timeout=15) as response:
                raw = response.read()
                if binary:
                    return raw
                return json.loads(raw, object_pairs_hook=_unique) if raw else None
        except urllib.error.HTTPError as error:
            try:
                detail = json.loads(error.read()).get("error", {})
            except (ValueError, AttributeError):
                detail = {}
            raise AuroraApiError(detail.get("message", "API 请求未完成。"), status=error.code, code=detail.get("code")) from None
        except (urllib.error.URLError, TimeoutError) as error:
            # Mutations are never automatically replayed after an unknown outcome.
            raise AuroraApiError("连接中断；请查询原 job_id，勿自动重复有副作用的操作。") from error

    @staticmethod
    def _id(value):
        if not isinstance(value, str) or not re.fullmatch(r"[0-9a-f]{32}", value):
            raise ValueError("Expected an ID returned by Aurora")
        return value

    @staticmethod
    def _target(mode=None, conversation_id=None, tool_session_id=None):
        if mode is None:
            if conversation_id or tool_session_id:
                raise ValueError("A target ID requires an explicit mode")
            return None
        if mode not in ("light", "pro"):
            raise ValueError("Mode must be light or pro")
        result = {"mode": mode}
        if conversation_id:
            result["conversation_id"] = AuroraAPI._id(conversation_id)
        if tool_session_id:
            result["tool_session_id"] = AuroraAPI._id(tool_session_id)
        return result

    def info(self):
        return self._request("GET", "/v1/info")

    def capabilities(self, **target):
        fields = self._target(**target)
        return self._request("GET", "/v1/capabilities" + ("?" + urllib.parse.urlencode(fields) if fields else ""))

    def openapi(self, **target):
        fields = self._target(**target)
        return self._request("GET", "/v1/openapi.json" + ("?" + urllib.parse.urlencode(fields) if fields else ""))

    def submit(self, operation, arguments=None, *, mode=None, conversation_id=None, tool_session_id=None, idempotency_key=None):
        target = self._target(mode, conversation_id, tool_session_id)
        payload = {"operation": operation, "arguments": {} if arguments is None else arguments}
        if target:
            payload["target"] = target
        return self._request("POST", "/v1/operations", payload, idempotency_key or uuid.uuid4().hex)

    def job(self, job_id):
        return self._request("GET", "/v1/jobs/" + self._id(job_id))

    def events(self, job_id, after=0):
        if not isinstance(after, int) or after < 0:
            raise ValueError("Invalid cursor")
        return self._request("GET", "/v1/jobs/" + self._id(job_id) + "/events?after=" + str(after))

    def cancel(self, job_id):
        return self._request("POST", "/v1/jobs/" + self._id(job_id) + "/cancel")

    def release(self, job_id):
        return self._request("DELETE", "/v1/jobs/" + self._id(job_id))

    def artifact(self, job_id, artifact_id):
        return self._request("GET", "/v1/jobs/" + self._id(job_id) + "/artifacts/" + self._id(artifact_id), binary=True)

    def wait(self, job_id, *, timeout=None):
        deadline = None if timeout is None else time.monotonic() + timeout
        while True:
            job = self.job(job_id)
            if job["state"] in ("succeeded", "failed", "cancelled"):
                if job["state"] != "succeeded":
                    error = job.get("error") or {}
                    raise AuroraApiError(error.get("message", "操作未完成。"), code=error.get("code"), job=job)
                return job
            if deadline is not None and time.monotonic() >= deadline:
                raise AuroraApiError("等待超时；任务可能仍在运行，可继续查询或显式取消。", job=job)
            time.sleep(0.25)

    def call(self, operation, arguments=None, *, timeout=None, **target):
        submitted = self.submit(operation, arguments, **target)
        return self.wait(submitted["id"], timeout=timeout)


class _NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, fp, code, msg, headers, newurl):
        raise AuroraApiError("本机 API 不接受重定向。")


def main():
    parser = argparse.ArgumentParser(description="Aurora 本机 API 客户端")
    parser.add_argument("operation", nargs="?")
    parser.add_argument("--connection")
    parser.add_argument("--mode", choices=("light", "pro"))
    parser.add_argument("--conversation")
    parser.add_argument("--session")
    parser.add_argument("--args", default="{}")
    parser.add_argument("--list", action="store_true")
    parser.add_argument("--openapi", action="store_true")
    parser.add_argument("--no-wait", action="store_true")
    parser.add_argument("--cancel")
    parser.add_argument("--release")
    options = parser.parse_args()
    try:
        client = AuroraAPI(options.connection)
        target = dict(mode=options.mode, conversation_id=options.conversation, tool_session_id=options.session)
        if options.cancel:
            result = client.cancel(options.cancel)
        elif options.release:
            result = client.release(options.release)
        elif options.list:
            result = client.capabilities(**target)
        elif options.openapi:
            result = client.openapi(**target)
        elif options.operation:
            method = client.submit if options.no_wait else client.call
            result = method(options.operation, json.loads(options.args, object_pairs_hook=_unique), **target)
        else:
            result = client.info()
        print(json.dumps(result, ensure_ascii=False, indent=2))
        return 0
    except (AuroraApiError, ValueError) as error:
        print(str(error))
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
