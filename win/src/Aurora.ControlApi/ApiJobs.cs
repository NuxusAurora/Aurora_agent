using System.Collections.Concurrent;

namespace Aurora.ControlApi;

internal sealed class ApiJobs(IControlApiBackend backend) : IAsyncDisposable
{
    internal sealed class Job(string operation, CancellationToken closing)
    {
        private readonly object _sync = new();
        internal readonly CancellationTokenSource Cancellation = CancellationTokenSource.CreateLinkedTokenSource(closing);
        internal readonly ConcurrentDictionary<string, ApiArtifact> Artifacts = new();
        internal readonly string Id = Guid.NewGuid().ToString("N");
        internal Task Running = Task.CompletedTask;
        private readonly List<ApiEvent> _events = [];
        private string _state = "queued";
        private object? _result;
        private object? _error;
        private long _cursor;
        private bool Done => _state is "succeeded" or "failed" or "cancelled";
        internal void Report(string state, string message)
        {
            lock (_sync)
            {
                if (Done) return;
                _state = state; _events.Add(new(++_cursor, state, message, DateTimeOffset.UtcNow));
                if (_events.Count > 256) _events.RemoveAt(0);
            }
        }
        internal void Finish(string state, object? result, object? error = null)
        {
            lock (_sync) { Report(state, state); _result = result; _error = error; }
        }
        internal object Snapshot() { lock (_sync) return new { id = Id, operation, state = _state, cursor = _cursor, result = _result, error = _error }; }
        internal void CancelRequest() { lock (_sync) { if (!Done) Cancellation.Cancel(); } }
        internal bool Terminal { get { lock (_sync) return Done; } }
        internal object Events(long after)
        {
            lock (_sync)
            {
                if (after < 0 || after > _cursor) throw new ApiException("invalid_cursor", "事件游标无效。");
                if (_events.Count > 0 && after < _events[0].Cursor - 1) throw new ApiException("cursor_expired", "事件游标已过期，请读取当前状态。", 410);
                return new { cursor = _cursor, events = _events.Where(e => e.Cursor > after).ToArray() };
            }
        }
        internal string Artifact(string mediaType, byte[] bytes)
        {
            if (bytes.Length > 20 * 1024 * 1024 || mediaType is not ("image/png" or "image/jpeg" or "application/pdf" or "application/octet-stream"))
                throw new ApiException("invalid_artifact", "输出附件不受支持。");
            var id = Guid.NewGuid().ToString("N"); Artifacts[id] = new(id, mediaType, bytes.ToArray()); return id;
        }
    }
    private readonly object _sync = new();
    private readonly Dictionary<string, (string Digest, string Id)> _keys = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, Job> _jobs = new();
    private readonly ConcurrentDictionary<string, byte> _expired = new();
    private readonly Queue<(string Id, long Bytes)> _completed = new();
    private long _artifactBytes;
    private readonly CancellationTokenSource _closing = new();
    internal void Cancel() => _closing.Cancel();
    internal Job Get(string id) => _jobs.TryGetValue(id, out var job) ? job : throw new ApiException(_expired.ContainsKey(id) ? "job_expired" : "not_found", "任务记录不存在或已过期。", _expired.ContainsKey(id) ? 410 : 404);
    internal Job? Existing(string digest, string? key)
    {
        lock (_sync)
            return key is not null && _keys.TryGetValue(key, out var previous)
                ? previous.Digest == digest ? Get(previous.Id) : throw new ApiException("idempotency_conflict", "同一幂等键已用于不同请求。", 409)
                : null;
    }
    internal Job Submit(ApiRequest request, string digest, string? key)
    {
        lock (_sync)
        {
            _closing.Token.ThrowIfCancellationRequested();
            if (key is not null && _keys.TryGetValue(key, out var previous))
                return previous.Digest == digest ? Get(previous.Id) : throw new ApiException("idempotency_conflict", "同一幂等键已用于不同请求。", 409);
            if (_jobs.Values.Count(job => !job.Terminal) >= 64) throw new ApiException("busy", "并发请求较多，请稍后提交。", 429);
            var job = new Job(request.Operation, _closing.Token); _jobs[job.Id] = job;
            if (key is not null) _keys[key] = (digest, job.Id);
            job.Report("queued", "已接受，尚未执行");
            job.Running = Task.Run(async () =>
            {
                try
                {
                    job.Cancellation.Token.ThrowIfCancellationRequested(); job.Report("running", "正在执行");
                    var result = await backend.ExecuteAsync(request, new(job.Report, job.Artifact), job.Cancellation.Token);
                    var outcome = result as ApiOutcome;
                    var success = outcome?.Success ?? true;
                    job.Finish(job.Cancellation.IsCancellationRequested ? "cancelled" : success ? "succeeded" : "failed",
                        ApiJson.Element(outcome is null ? result : outcome.Result),
                        !success ? new { code = outcome!.FailureCode, message = "有操作未完成，请核对实际结果；已完成的影响可能保留。" } : null);
                }
                catch (OperationCanceledException) { job.Finish("cancelled", null, new { code = "cancelled", message = "已停止剩余操作；已产生的影响可能保留。" }); }
                catch (ApiException error) { job.Finish("failed", null, new { code = error.Code, message = error.Message }); }
                catch (Exception) { job.Finish("failed", null, new { code = "execution_failed", message = "操作未完成，请检查 Aurora 中的状态。", correlation_id = job.Id }); }
                finally { Completed(job); }
            });
            return job;
        }
    }
    private void Completed(Job job)
    {
        lock (_sync)
        {
            if (!_jobs.ContainsKey(job.Id)) return;
            var bytes = job.Artifacts.Values.Sum(artifact => (long)artifact.Bytes.Length);
            _completed.Enqueue((job.Id, bytes)); _artifactBytes += bytes;
            while (_completed.Count > 256 || _artifactBytes > 64L * 1024 * 1024)
            {
                var old = _completed.Dequeue(); _artifactBytes -= old.Bytes;
                Expire(old.Id);
            }
        }
    }
    private void Expire(string id)
    {
        if (_jobs.TryRemove(id, out var old)) { _expired[id] = 0; old.Cancellation.Dispose(); }
    }
    internal void Release(string id)
    {
        lock (_sync)
        {
            var job = Get(id);
            if (!job.Terminal) throw new ApiException("busy", "请先取消并等待任务停止。", 409);
            var keep = _completed.Where(item => item.Id != id).ToArray();
            _artifactBytes -= _completed.Where(item => item.Id == id).Sum(item => item.Bytes);
            _completed.Clear(); foreach (var item in keep) _completed.Enqueue(item);
            Expire(id);
        }
    }
    public async ValueTask DisposeAsync()
    {
        _closing.Cancel();
        await Task.WhenAll(_jobs.Values.Select(job => job.Running));
        foreach (var job in _jobs.Values) job.Cancellation.Dispose();
        _closing.Dispose();
    }
}
