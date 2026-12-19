using System.Collections.Concurrent;

namespace SkillUp.Server.Services;

/// <summary>
/// Простое ограничение частоты запросов (sliding window) по IP и категории.
/// Защищает вход и регистрацию от перебора паролей и массового создания аккаунтов.
/// </summary>
public sealed class AuthRateLimiter
{
    private sealed class Bucket
    {
        public readonly Queue<DateTime> Hits = new();
    }

    private readonly ConcurrentDictionary<string, Bucket> _buckets = new(StringComparer.Ordinal);

    public bool IsAllowed(string category, string? clientIp, int limit, TimeSpan window, out int retryAfterSeconds)
    {
        retryAfterSeconds = 0;
        var key = $"{category}|{clientIp ?? "unknown"}";
        var bucket = _buckets.GetOrAdd(key, _ => new Bucket());
        var now = DateTime.UtcNow;

        lock (bucket)
        {
            while (bucket.Hits.Count > 0 && now - bucket.Hits.Peek() >= window)
                bucket.Hits.Dequeue();

            if (bucket.Hits.Count >= limit)
            {
                var oldest = bucket.Hits.Peek();
                retryAfterSeconds = Math.Max(1, (int)Math.Ceiling((window - (now - oldest)).TotalSeconds));
                return false;
            }

            bucket.Hits.Enqueue(now);
        }

        // Периодическая уборка старых записей, чтобы словарь не рос бесконечно.
        if (_buckets.Count > 2048)
        {
            foreach (var pair in _buckets)
            {
                if (pair.Value.Hits.Count == 0)
                    _buckets.TryRemove(pair.Key, out _);
            }
        }

        return true;
    }
}
