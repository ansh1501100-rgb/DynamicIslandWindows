using System.Security.Cryptography;
using Windows.Storage.Streams;

namespace DynamicIsland.Integrations;

/// <summary>
/// Bounded in-memory artwork byte cache to avoid repeated stream reads and allocations.
/// </summary>
public sealed class ArtworkCache
{
    private readonly object _gate = new();
    private readonly int _maxEntries;
    private readonly Dictionary<string, (byte[] Bytes, string Hash)> _cache = new(StringComparer.Ordinal);
    private readonly LinkedList<string> _lru = new();

    public ArtworkCache(int maxEntries = 24)
    {
        _maxEntries = Math.Max(4, maxEntries);
    }

    public async Task<(byte[]? Bytes, string? Hash)> LoadOrGetAsync(
        string cacheKey,
        IRandomAccessStreamReference? thumbnailRef,
        CancellationToken cancellationToken)
    {
        if (thumbnailRef is null)
        {
            return (null, null);
        }

        lock (_gate)
        {
            if (_cache.TryGetValue(cacheKey, out var cached))
            {
                _lru.Remove(cacheKey);
                _lru.AddFirst(cacheKey);
                return cached;
            }
        }

        try
        {
            using var stream = await thumbnailRef.OpenReadAsync().AsTask(cancellationToken).ConfigureAwait(false);
            if (stream.Size == 0 || stream.Size > 8 * 1024 * 1024)
            {
                return (null, null);
            }

            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var length = (uint)stream.Size;
            await reader.LoadAsync(length).AsTask(cancellationToken).ConfigureAwait(false);
            var bytes = new byte[length];
            reader.ReadBytes(bytes);

            var hash = Convert.ToHexString(SHA256.HashData(bytes))[..16];

            lock (_gate)
            {
                _cache[cacheKey] = (bytes, hash);
                _lru.Remove(cacheKey);
                _lru.AddFirst(cacheKey);

                while (_cache.Count > _maxEntries && _lru.Last is not null)
                {
                    var tail = _lru.Last.Value;
                    _lru.RemoveLast();
                    _cache.Remove(tail);
                }
            }

            return (bytes, hash);
        }
        catch
        {
            return (null, null);
        }
    }
}
