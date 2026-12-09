using System.Text.Json;

namespace GasPos.Pts2Connector;

public sealed class QueueStore
{
    private readonly string _path;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public QueueStore(string path)
    {
        _path = Path.GetFullPath(path);
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
    }

    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { return (await ReadAsync(ct)).Count; }
        finally { _gate.Release(); }
    }

    public async Task<bool> EnqueueAsync(NormalizedEvent input, Pts2AdapterV1 adapter, CancellationToken ct = default)
    {
        var item = adapter.Validate(input);
        await _gate.WaitAsync(ct);
        try
        {
            var queue = await ReadAsync(ct);
            if (queue.Any(x => x.Event.EventKey == item.EventKey)) return false;
            if (queue.Count >= 50_000) throw new InvalidOperationException("The durable connector queue is full; stop the controller adapter and free disk space.");
            queue.Add(new QueueItem { Event = item, NextAttemptAt = DateTime.UtcNow });
            await WriteAsync(queue, ct);
            return true;
        }
        finally { _gate.Release(); }
    }

    public async Task<QueueItem?> FirstReadyAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try { return (await ReadAsync(ct)).FirstOrDefault(x => x.NextAttemptAt <= DateTime.UtcNow); }
        finally { _gate.Release(); }
    }

    public async Task AcknowledgeAsync(string eventKey, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var queue = await ReadAsync(ct);
            if (queue.RemoveAll(x => x.Event.EventKey == eventKey) > 0) await WriteAsync(queue, ct);
        }
        finally { _gate.Release(); }
    }

    public async Task RetryAsync(string eventKey, string error, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var queue = await ReadAsync(ct);
            var item = queue.FirstOrDefault(x => x.Event.EventKey == eventKey);
            if (item is null) return;
            item.Attempts++;
            item.LastError = error.Length > 600 ? error[..600] : error;
            var seconds = Math.Min(300, Math.Pow(2, Math.Min(item.Attempts, 8)));
            item.NextAttemptAt = DateTime.UtcNow.AddSeconds(seconds);
            await WriteAsync(queue, ct);
        }
        finally { _gate.Release(); }
    }

    private async Task<List<QueueItem>> ReadAsync(CancellationToken ct)
    {
        if (!File.Exists(_path)) return [];
        await using var stream = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.Asynchronous | FileOptions.SequentialScan);
        return await JsonSerializer.DeserializeAsync<List<QueueItem>>(stream, JsonOptions, ct) ?? [];
    }

    private async Task WriteAsync(List<QueueItem> queue, CancellationToken ct)
    {
        var temp = $"{_path}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.Asynchronous | FileOptions.WriteThrough))
                await JsonSerializer.SerializeAsync(stream, queue, JsonOptions, ct);
            File.Move(temp, _path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }
}
