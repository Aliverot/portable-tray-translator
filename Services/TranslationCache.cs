using TraductorRapido.Models;

namespace TraductorRapido.Services;

/// <summary>
/// Caché LRU thread-safe en memoria para resultados exitosos de traducción.
/// </summary>
internal sealed class TranslationCache
{
    public readonly record struct CacheKey(
        ProviderMode Mode,
        string SourceLanguage,
        string TargetLanguage,
        string PreferredFallbackTarget,
        string Text);

    private readonly record struct CacheEntry(CacheKey Key, TranslationResult Result);

    private readonly int _capacity;
    private readonly object _sync = new();
    private readonly Dictionary<CacheKey, LinkedListNode<CacheEntry>> _map;
    private readonly LinkedList<CacheEntry> _lru = new();

    public TranslationCache(int capacity = 64)
    {
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(capacity, 0);
        _capacity = capacity;
        _map = new Dictionary<CacheKey, LinkedListNode<CacheEntry>>(capacity);
    }

    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _map.Count;
            }
        }
    }

    public static CacheKey CreateKey(ProviderMode mode, TranslationRequest request)
    {
        return new CacheKey(
            mode,
            (request.SourceLanguage ?? string.Empty).Trim().ToLowerInvariant(),
            (request.TargetLanguage ?? string.Empty).Trim().ToLowerInvariant(),
            (request.PreferredFallbackTargetLanguage ?? string.Empty).Trim().ToLowerInvariant(),
            (request.Text ?? string.Empty).Trim());
    }

    public bool TryGet(CacheKey key, out TranslationResult result)
    {
        lock (_sync)
        {
            if (_map.TryGetValue(key, out LinkedListNode<CacheEntry>? node))
            {
                _lru.Remove(node);
                _lru.AddFirst(node);
                result = node.Value.Result;
                return true;
            }
        }

        result = default!;
        return false;
    }

    public void Set(CacheKey key, TranslationResult result)
    {
        lock (_sync)
        {
            if (_map.TryGetValue(key, out LinkedListNode<CacheEntry>? existing))
            {
                _lru.Remove(existing);
                existing.Value = new CacheEntry(key, result);
                _lru.AddFirst(existing);
                return;
            }

            if (_map.Count >= _capacity && _lru.Last is not null)
            {
                LinkedListNode<CacheEntry> oldest = _lru.Last;
                _lru.RemoveLast();
                _map.Remove(oldest.Value.Key);
            }

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(key, result));
            _lru.AddFirst(node);
            _map[key] = node;
        }
    }

    public void Clear()
    {
        lock (_sync)
        {
            _map.Clear();
            _lru.Clear();
        }
    }
}
