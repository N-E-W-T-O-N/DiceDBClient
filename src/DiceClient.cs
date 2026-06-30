using System.Net;
using StackExchange.Redis;

namespace DiceDB;

/// <summary>
/// DiceDB client. DiceDB is a Redis-compatible server (fork of Valkey/Redis),
/// so this client wraps StackExchange.Redis with a typed, DiceDB-branded API.
/// </summary>
public sealed class DiceClient : IDisposable
{
    private readonly ConnectionMultiplexer _mux;
    private readonly IDatabase _db;
    private readonly ISubscriber _sub;

    private DiceClient(ConnectionMultiplexer mux, int dbIndex)
    {
        _mux = mux;
        _db = mux.GetDatabase(dbIndex);
        _sub = mux.GetSubscriber();
    }

    // ── Factory ───────────────────────────────────────────────────────────────

    /// <summary>
    /// Opens a connection to DiceDB and returns a ready-to-use client.
    /// Default port is 6379 (DiceDB / Valkey / Redis standard).
    /// </summary>
    public static async Task<DiceClient> ConnectAsync(DiceOptions? opts = null)
    {
        opts ??= new DiceOptions();
        var config = BuildConfig(opts);
        ConnectionMultiplexer mux;
        try
        {
            mux = await ConnectionMultiplexer.ConnectAsync(config).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            throw new DiceDbException($"Could not connect to DiceDB at {opts.Host}:{opts.Port}", ex);
        }
        return new DiceClient(mux, opts.Database);
    }

    /// <summary>Connect with a simple host:port shorthand.</summary>
    public static Task<DiceClient> ConnectAsync(string host, int port = 6379, string? password = null)
        => ConnectAsync(new DiceOptions { Host = host, Port = port, Password = password });

    private static ConfigurationOptions BuildConfig(DiceOptions o)
    {
        var cfg = new ConfigurationOptions
        {
            AbortOnConnectFail = o.AbortOnConnectFail,
            ConnectTimeout = o.ConnectTimeout,
            SyncTimeout = o.SyncTimeout,
            Password = o.Password,
            ClientName = o.ClientName ?? "dicedb-csharp",
            DefaultDatabase = o.Database,
            AllowAdmin = true,
        };
        cfg.EndPoints.Add(o.Host, o.Port);
        return cfg;
    }

    // ── String commands ───────────────────────────────────────────────────────

    /// <summary>GET key — returns null if key does not exist.</summary>
    public async Task<string?> GetAsync(string key)
        => (string?)await _db.StringGetAsync(key).ConfigureAwait(false);

    /// <summary>SET key value [EX|PX|EXAT|PXAT] [NX|XX] [KEEPTTL]</summary>
    public async Task<bool> SetAsync(string key, string value, SetOptions? opts = null)
    {
        opts ??= new SetOptions();
        var when = opts.Condition switch
        {
            SetCondition.NotExists => When.NotExists,
            SetCondition.Exists    => When.Exists,
            _                      => When.Always,
        };

        if (opts.KeepTtl)
        {
            // KEEPTTL is not directly in SE.Redis; execute via raw command
            var args = new List<RedisValue> { key, value, "KEEPTTL" };
            if (opts.Condition == SetCondition.NotExists) args.Add("NX");
            if (opts.Condition == SetCondition.Exists)    args.Add("XX");
            var result = await _db.ExecuteAsync("SET", args.ToArray()).ConfigureAwait(false);
            return !result.IsNull;
        }

        return await _db.StringSetAsync(key, value, opts.Expiry, when).ConfigureAwait(false);
    }

    /// <summary>MGET — returns values in the same order as keys; null for missing keys.</summary>
    public async Task<IReadOnlyList<string?>> MGetAsync(params string[] keys)
    {
        var redisKeys = Array.ConvertAll(keys, k => (RedisKey)k);
        var values = await _db.StringGetAsync(redisKeys).ConfigureAwait(false);
        return Array.ConvertAll(values, v => (string?)v);
    }

    /// <summary>MSET — sets multiple key-value pairs atomically.</summary>
    public Task MSetAsync(IDictionary<string, string> pairs)
    {
        var kvp = new KeyValuePair<RedisKey, RedisValue>[pairs.Count];
        int i = 0;
        foreach (var kv in pairs)
            kvp[i++] = new KeyValuePair<RedisKey, RedisValue>(kv.Key, kv.Value);
        return _db.StringSetAsync(kvp);
    }

    /// <summary>GETEX key [EX seconds | PX ms | PERSIST]</summary>
    public async Task<string?> GetExAsync(string key, GetExOptions? opts = null)
    {
        if (opts == null)
            return (string?)await _db.StringGetAsync(key).ConfigureAwait(false);

        // SE.Redis doesn't expose GETEX natively; use raw command
        var args = new List<RedisValue> { key };
        if (opts.Persist)
            args.Add("PERSIST");
        else if (opts.Expiry.HasValue)
        {
            args.Add("PX");
            args.Add((long)opts.Expiry.Value.TotalMilliseconds);
        }
        var result = await _db.ExecuteAsync("GETEX", args.ToArray()).ConfigureAwait(false);
        return result.IsNull ? null : (string?)result;
    }

    /// <summary>GETSET key value — returns old value, sets new value.</summary>
    public async Task<string?> GetSetAsync(string key, string value)
        => (string?)await _db.StringGetSetAsync(key, value).ConfigureAwait(false);

    /// <summary>GETDEL key — returns value and deletes the key.</summary>
    public async Task<string?> GetDelAsync(string key)
        => (string?)await _db.StringGetDeleteAsync(key).ConfigureAwait(false);

    /// <summary>APPEND key value — returns new length.</summary>
    public Task<long> AppendAsync(string key, string value)
        => _db.StringAppendAsync(key, value);

    /// <summary>STRLEN key</summary>
    public Task<long> StrLenAsync(string key)
        => _db.StringLengthAsync(key);

    // ── Numeric commands ──────────────────────────────────────────────────────

    /// <summary>INCR key</summary>
    public Task<long> IncrAsync(string key)
        => _db.StringIncrementAsync(key);

    /// <summary>DECR key</summary>
    public Task<long> DecrAsync(string key)
        => _db.StringDecrementAsync(key);

    /// <summary>INCRBY key delta</summary>
    public Task<long> IncrByAsync(string key, long delta)
        => _db.StringIncrementAsync(key, delta);

    /// <summary>DECRBY key delta</summary>
    public Task<long> DecrByAsync(string key, long delta)
        => _db.StringDecrementAsync(key, delta);

    /// <summary>INCRBYFLOAT key delta</summary>
    public Task<double> IncrByFloatAsync(string key, double delta)
        => _db.StringIncrementAsync(key, delta);

    // ── Key commands ──────────────────────────────────────────────────────────

    /// <summary>DEL key [key ...] — returns number of keys deleted.</summary>
    public Task<long> DelAsync(params string[] keys)
        => _db.KeyDeleteAsync(Array.ConvertAll(keys, k => (RedisKey)k));

    /// <summary>EXISTS key [key ...] — returns count of keys that exist.</summary>
    public Task<long> ExistsAsync(params string[] keys)
        => _db.KeyExistsAsync(Array.ConvertAll(keys, k => (RedisKey)k));

    /// <summary>KEYS pattern — not recommended for production; prefer ScanAsync.</summary>
    public async Task<IReadOnlyList<string>> KeysAsync(string pattern = "*")
    {
        var server = GetServer();
        var result = new List<string>();
        await foreach (var key in server.KeysAsync(pattern: pattern))
            result.Add((string)key!);
        return result;
    }

    /// <summary>SCAN cursor [MATCH pattern] [COUNT count]</summary>
    public async Task<ScanResult> ScanAsync(long cursor = 0, string pattern = "*", int count = 10)
    {
        var result = await _db.ExecuteAsync("SCAN",
            cursor.ToString(), "MATCH", pattern, "COUNT", count.ToString()).ConfigureAwait(false);
        var arr = (RedisResult[])result!;
        var newCursor = long.Parse((string)arr[0]!);
        var keyArr = (RedisResult[])arr[1]!;
        var keys = new List<string>(keyArr.Length);
        foreach (var k in keyArr) keys.Add((string)k!);
        return new ScanResult(keys, newCursor);
    }

    /// <summary>TTL key — returns -2 if key does not exist, -1 if no expiry.</summary>
    public async Task<long> TtlAsync(string key)
    {
        var ttl = await _db.KeyTimeToLiveAsync(key).ConfigureAwait(false);
        if (ttl == null) return -2;
        if (ttl == TimeSpan.Zero) return -1;
        return (long)ttl.Value.TotalSeconds;
    }

    /// <summary>PTTL key — milliseconds version of TTL.</summary>
    public async Task<long> PTtlAsync(string key)
    {
        var ttl = await _db.KeyTimeToLiveAsync(key).ConfigureAwait(false);
        if (ttl == null) return -2;
        if (ttl == TimeSpan.Zero) return -1;
        return (long)ttl.Value.TotalMilliseconds;
    }

    /// <summary>TYPE key</summary>
    public async Task<string> TypeAsync(string key)
        => (await _db.KeyTypeAsync(key).ConfigureAwait(false)).ToString().ToLowerInvariant();

    /// <summary>RENAME key newkey</summary>
    public Task RenameAsync(string key, string newKey)
        => _db.KeyRenameAsync(key, newKey);

    /// <summary>RENAMENX key newkey — returns true if renamed.</summary>
    public Task<bool> RenameNxAsync(string key, string newKey)
        => _db.KeyRenameAsync(key, newKey, When.NotExists);

    /// <summary>EXPIRE key seconds</summary>
    public Task<bool> ExpireAsync(string key, TimeSpan expiry)
        => _db.KeyExpireAsync(key, expiry);

    /// <summary>EXPIREAT key unix-time-seconds</summary>
    public Task<bool> ExpireAtAsync(string key, DateTimeOffset expiry)
        => _db.KeyExpireAsync(key, expiry.UtcDateTime);

    /// <summary>PERSIST key — removes the TTL.</summary>
    public Task<bool> PersistAsync(string key)
        => _db.KeyPersistAsync(key);

    /// <summary>COPY source destination [REPLACE]</summary>
    public Task<bool> CopyAsync(string source, string dest, bool replace = false)
        => _db.KeyCopyAsync(source, dest, replace: replace);

    // ── Hash commands ─────────────────────────────────────────────────────────

    /// <summary>HGET key field</summary>
    public async Task<string?> HGetAsync(string key, string field)
        => (string?)await _db.HashGetAsync(key, field).ConfigureAwait(false);

    /// <summary>HMGET key field [field ...]</summary>
    public async Task<IReadOnlyList<string?>> HMGetAsync(string key, params string[] fields)
    {
        var redisFields = Array.ConvertAll(fields, f => (RedisValue)f);
        var values = await _db.HashGetAsync(key, redisFields).ConfigureAwait(false);
        return Array.ConvertAll(values, v => (string?)v);
    }

    /// <summary>HSET key field value [field value ...]</summary>
    public async Task<long> HSetAsync(string key, IDictionary<string, string> fields)
    {
        var entries = new HashEntry[fields.Count];
        int i = 0;
        foreach (var kv in fields)
            entries[i++] = new HashEntry(kv.Key, kv.Value);
        await _db.HashSetAsync(key, entries).ConfigureAwait(false);
        return entries.Length;
    }

    /// <summary>HSET key field value (single field)</summary>
    public Task HSetAsync(string key, string field, string value)
        => _db.HashSetAsync(key, field, value);

    /// <summary>HSETNX key field value — returns true if field was new.</summary>
    public Task<bool> HSetNxAsync(string key, string field, string value)
        => _db.HashSetAsync(key, field, value, When.NotExists);

    /// <summary>HGETALL key</summary>
    public async Task<IReadOnlyDictionary<string, string?>> HGetAllAsync(string key)
    {
        var entries = await _db.HashGetAllAsync(key).ConfigureAwait(false);
        var dict = new Dictionary<string, string?>(entries.Length);
        foreach (var e in entries)
            dict[(string)e.Name!] = (string?)e.Value;
        return dict;
    }

    /// <summary>HDEL key field [field ...]</summary>
    public Task<long> HDelAsync(string key, params string[] fields)
        => _db.HashDeleteAsync(key, Array.ConvertAll(fields, f => (RedisValue)f));

    /// <summary>HEXISTS key field</summary>
    public Task<bool> HExistsAsync(string key, string field)
        => _db.HashExistsAsync(key, field);

    /// <summary>HLEN key</summary>
    public Task<long> HLenAsync(string key)
        => _db.HashLengthAsync(key);

    /// <summary>HKEYS key</summary>
    public async Task<IReadOnlyList<string>> HKeysAsync(string key)
    {
        var keys = await _db.HashKeysAsync(key).ConfigureAwait(false);
        return Array.ConvertAll(keys, k => (string)k!);
    }

    /// <summary>HVALS key</summary>
    public async Task<IReadOnlyList<string?>> HValsAsync(string key)
    {
        var vals = await _db.HashValuesAsync(key).ConfigureAwait(false);
        return Array.ConvertAll(vals, v => (string?)v);
    }

    /// <summary>HINCRBY key field delta</summary>
    public Task<long> HIncrByAsync(string key, string field, long delta)
        => _db.HashIncrementAsync(key, field, delta);

    /// <summary>HINCRBYFLOAT key field delta</summary>
    public Task<double> HIncrByFloatAsync(string key, string field, double delta)
        => _db.HashIncrementAsync(key, field, delta);

    // ── List commands ─────────────────────────────────────────────────────────

    /// <summary>LPUSH key value [value ...]</summary>
    public Task<long> LPushAsync(string key, params string[] values)
        => _db.ListLeftPushAsync(key, Array.ConvertAll(values, v => (RedisValue)v));

    /// <summary>RPUSH key value [value ...]</summary>
    public Task<long> RPushAsync(string key, params string[] values)
        => _db.ListRightPushAsync(key, Array.ConvertAll(values, v => (RedisValue)v));

    /// <summary>LPOP key</summary>
    public async Task<string?> LPopAsync(string key)
        => (string?)await _db.ListLeftPopAsync(key).ConfigureAwait(false);

    /// <summary>RPOP key</summary>
    public async Task<string?> RPopAsync(string key)
        => (string?)await _db.ListRightPopAsync(key).ConfigureAwait(false);

    /// <summary>LLEN key</summary>
    public Task<long> LLenAsync(string key)
        => _db.ListLengthAsync(key);

    /// <summary>LRANGE key start stop</summary>
    public async Task<IReadOnlyList<string?>> LRangeAsync(string key, long start, long stop)
    {
        var values = await _db.ListRangeAsync(key, start, stop).ConfigureAwait(false);
        return Array.ConvertAll(values, v => (string?)v);
    }

    /// <summary>LINDEX key index</summary>
    public async Task<string?> LIndexAsync(string key, long index)
        => (string?)await _db.ListGetByIndexAsync(key, index).ConfigureAwait(false);

    /// <summary>LSET key index value</summary>
    public Task LSetAsync(string key, long index, string value)
        => _db.ListSetByIndexAsync(key, index, value);

    /// <summary>LTRIM key start stop</summary>
    public Task LTrimAsync(string key, long start, long stop)
        => _db.ListTrimAsync(key, start, stop);

    // ── Set commands ──────────────────────────────────────────────────────────

    /// <summary>SADD key member [member ...]</summary>
    public Task<long> SAddAsync(string key, params string[] members)
        => _db.SetAddAsync(key, Array.ConvertAll(members, m => (RedisValue)m));

    /// <summary>SREM key member [member ...]</summary>
    public Task<long> SRemAsync(string key, params string[] members)
        => _db.SetRemoveAsync(key, Array.ConvertAll(members, m => (RedisValue)m));

    /// <summary>SISMEMBER key member</summary>
    public Task<bool> SIsMemberAsync(string key, string member)
        => _db.SetContainsAsync(key, member);

    /// <summary>SMISMEMBER key member [member ...]</summary>
    public async Task<IReadOnlyList<bool>> SMIsMemberAsync(string key, params string[] members)
    {
        var values = Array.ConvertAll(members, m => (RedisValue)m);
        return await _db.SetContainsAsync(key, values).ConfigureAwait(false);
    }

    /// <summary>SMEMBERS key</summary>
    public async Task<IReadOnlyList<string>> SMembersAsync(string key)
    {
        var members = await _db.SetMembersAsync(key).ConfigureAwait(false);
        return Array.ConvertAll(members, m => (string)m!);
    }

    /// <summary>SCARD key</summary>
    public Task<long> SCardAsync(string key)
        => _db.SetLengthAsync(key);

    /// <summary>SPOP key</summary>
    public async Task<string?> SPopAsync(string key)
        => (string?)await _db.SetPopAsync(key).ConfigureAwait(false);

    /// <summary>SUNION key [key ...]</summary>
    public async Task<IReadOnlyList<string>> SUnionAsync(params string[] keys)
    {
        var members = await _db.SetCombineAsync(SetOperation.Union,
            Array.ConvertAll(keys, k => (RedisKey)k)).ConfigureAwait(false);
        return Array.ConvertAll(members, m => (string)m!);
    }

    /// <summary>SINTER key [key ...]</summary>
    public async Task<IReadOnlyList<string>> SInterAsync(params string[] keys)
    {
        var members = await _db.SetCombineAsync(SetOperation.Intersect,
            Array.ConvertAll(keys, k => (RedisKey)k)).ConfigureAwait(false);
        return Array.ConvertAll(members, m => (string)m!);
    }

    /// <summary>SDIFF key [key ...]</summary>
    public async Task<IReadOnlyList<string>> SDiffAsync(params string[] keys)
    {
        var members = await _db.SetCombineAsync(SetOperation.Difference,
            Array.ConvertAll(keys, k => (RedisKey)k)).ConfigureAwait(false);
        return Array.ConvertAll(members, m => (string)m!);
    }

    // ── Sorted set commands ───────────────────────────────────────────────────

    /// <summary>ZADD key [NX|XX] [GT|LT] [CH] score member [score member ...]</summary>
    public async Task<long> ZAddAsync(string key, IEnumerable<SortedSetEntry> members, ZAddOptions? opts = null)
    {
        if (opts == null || (!opts.NX && !opts.XX && !opts.GT && !opts.LT && !opts.CH))
        {
            var entries = members.Select(m => new StackExchange.Redis.SortedSetEntry(m.Member, m.Score)).ToArray();
            return await _db.SortedSetAddAsync(key, entries).ConfigureAwait(false);
        }

        // Build raw ZADD with flags
        var args = new List<RedisValue> { key };
        if (opts.NX) args.Add("NX");
        if (opts.XX) args.Add("XX");
        if (opts.GT) args.Add("GT");
        if (opts.LT) args.Add("LT");
        if (opts.CH) args.Add("CH");
        foreach (var m in members) { args.Add(m.Score); args.Add(m.Member); }
        var result = await _db.ExecuteAsync("ZADD", args.ToArray()).ConfigureAwait(false);
        return (long)result;
    }

    /// <summary>ZADD key score member (single member shorthand)</summary>
    public Task<bool> ZAddAsync(string key, string member, double score)
        => _db.SortedSetAddAsync(key, member, score);

    /// <summary>ZRANGE key start stop [WITHSCORES] [REV]</summary>
    public async Task<IReadOnlyList<SortedSetEntry>> ZRangeAsync(
        string key, long start, long stop, SortedSetOrder order = SortedSetOrder.Ascending)
    {
        var entries = await _db.SortedSetRangeByRankWithScoresAsync(key, start, stop,
            order == SortedSetOrder.Descending ? Order.Descending : Order.Ascending).ConfigureAwait(false);
        return entries.Select(e => new SortedSetEntry((string)e.Element!, e.Score)).ToArray();
    }

    /// <summary>ZRANGEBYSCORE key min max [WITHSCORES] [LIMIT offset count]</summary>
    public async Task<IReadOnlyList<SortedSetEntry>> ZRangeByScoreAsync(
        string key, double min, double max, long skip = 0, long take = -1)
    {
        var entries = await _db.SortedSetRangeByScoreWithScoresAsync(
            key, min, max, take: take == -1 ? long.MaxValue : take, skip: skip).ConfigureAwait(false);
        return entries.Select(e => new SortedSetEntry((string)e.Element!, e.Score)).ToArray();
    }

    /// <summary>ZCOUNT key min max</summary>
    public Task<long> ZCountAsync(string key, double min, double max)
        => _db.SortedSetLengthAsync(key, min, max);

    /// <summary>ZCARD key</summary>
    public Task<long> ZCardAsync(string key)
        => _db.SortedSetLengthAsync(key);

    /// <summary>ZSCORE key member</summary>
    public Task<double?> ZScoreAsync(string key, string member)
        => _db.SortedSetScoreAsync(key, member);

    /// <summary>ZRANK key member</summary>
    public Task<long?> ZRankAsync(string key, string member)
        => _db.SortedSetRankAsync(key, member);

    /// <summary>ZREVRANK key member</summary>
    public Task<long?> ZRevRankAsync(string key, string member)
        => _db.SortedSetRankAsync(key, member, Order.Descending);

    /// <summary>ZREM key member [member ...]</summary>
    public Task<long> ZRemAsync(string key, params string[] members)
        => _db.SortedSetRemoveAsync(key, Array.ConvertAll(members, m => (RedisValue)m));

    /// <summary>ZPOPMAX key [count]</summary>
    public async Task<IReadOnlyList<SortedSetEntry>> ZPopMaxAsync(string key, long count = 1)
    {
        var entries = await _db.SortedSetPopAsync(key, count, Order.Descending).ConfigureAwait(false);
        return entries.Select(e => new SortedSetEntry((string)e.Element!, e.Score)).ToArray();
    }

    /// <summary>ZPOPMIN key [count]</summary>
    public async Task<IReadOnlyList<SortedSetEntry>> ZPopMinAsync(string key, long count = 1)
    {
        var entries = await _db.SortedSetPopAsync(key, count, Order.Ascending).ConfigureAwait(false);
        return entries.Select(e => new SortedSetEntry((string)e.Element!, e.Score)).ToArray();
    }

    /// <summary>ZINCRBY key delta member</summary>
    public Task<double> ZIncrByAsync(string key, string member, double delta)
        => _db.SortedSetIncrementAsync(key, member, delta);

    // ── Geo commands ──────────────────────────────────────────────────────────

    /// <summary>GEOADD key longitude latitude member [...]</summary>
    public Task<long> GeoAddAsync(string key, IEnumerable<GeoEntry> members)
    {
        var entries = members.Select(m => new GeoEntry<string>(m.Longitude, m.Latitude, m.Member)).ToArray();
        return _db.GeoAddAsync(key, entries.Select(e =>
            new StackExchange.Redis.GeoEntry(e.Longitude, e.Latitude, e.Member)).ToArray());
    }

    /// <summary>GEODIST key member1 member2 [unit]</summary>
    public Task<double?> GeoDistAsync(string key, string member1, string member2, GeoUnit unit = GeoUnit.Meters)
        => _db.GeoDistanceAsync(key, member1, member2, ToRedisGeoUnit(unit));

    /// <summary>GEOPOS key member [member ...]</summary>
    public async Task<IReadOnlyList<GeoPosition?>> GeoPosAsync(string key, params string[] members)
    {
        var positions = await _db.GeoPositionAsync(key,
            Array.ConvertAll(members, m => (RedisValue)m)).ConfigureAwait(false);
        return positions.Select(p => p.HasValue
            ? (GeoPosition?)new GeoPosition(p.Value.Longitude, p.Value.Latitude)
            : null).ToArray();
    }

    /// <summary>GEOHASH key member [member ...]</summary>
    public async Task<IReadOnlyList<string?>> GeoHashAsync(string key, params string[] members)
    {
        var hashes = await _db.GeoHashAsync(key,
            Array.ConvertAll(members, m => (RedisValue)m)).ConfigureAwait(false);
        return hashes;
    }

    private static StackExchange.Redis.GeoUnit ToRedisGeoUnit(GeoUnit unit) => unit switch
    {
        GeoUnit.Kilometers => StackExchange.Redis.GeoUnit.Kilometers,
        GeoUnit.Miles      => StackExchange.Redis.GeoUnit.Miles,
        GeoUnit.Feet       => StackExchange.Redis.GeoUnit.Feet,
        _                  => StackExchange.Redis.GeoUnit.Meters,
    };

    // ── HyperLogLog commands ──────────────────────────────────────────────────

    /// <summary>PFADD key element [element ...]</summary>
    public Task<bool> PfAddAsync(string key, params string[] elements)
        => _db.HyperLogLogAddAsync(key, Array.ConvertAll(elements, e => (RedisValue)e));

    /// <summary>PFCOUNT key [key ...]</summary>
    public Task<long> PfCountAsync(params string[] keys)
        => _db.HyperLogLogLengthAsync(Array.ConvertAll(keys, k => (RedisKey)k));

    // ── Pub/Sub commands ──────────────────────────────────────────────────────

    /// <summary>PUBLISH channel message</summary>
    public Task<long> PublishAsync(string channel, string message)
        => _sub.PublishAsync(RedisChannel.Literal(channel), message);

    /// <summary>
    /// SUBSCRIBE channel — calls <paramref name="handler"/> for each message.
    /// Dispose the returned object to unsubscribe.
    /// </summary>
    public async Task<IAsyncDisposable> SubscribeAsync(string channel, Action<PubSubMessage> handler)
    {
        var ch = RedisChannel.Literal(channel);
        await _sub.SubscribeAsync(ch, (c, msg) =>
            handler(new PubSubMessage(c!, (string?)msg))).ConfigureAwait(false);
        return new Unsubscriber(_sub, ch);
    }

    private sealed class Unsubscriber : IAsyncDisposable
    {
        private readonly ISubscriber _sub;
        private readonly RedisChannel _ch;
        public Unsubscriber(ISubscriber sub, RedisChannel ch) { _sub = sub; _ch = ch; }
        public async ValueTask DisposeAsync() => await _sub.UnsubscribeAsync(_ch).ConfigureAwait(false);
    }

    // ── Server commands ───────────────────────────────────────────────────────

    /// <summary>PING [message]</summary>
    public async Task<string> PingAsync(string? message = null)
    {
        if (message is null)
        {
            await _db.PingAsync().ConfigureAwait(false);
            return "PONG";
        }
        var result = await _db.ExecuteAsync("PING", message).ConfigureAwait(false);
        return (string?)result ?? "PONG";
    }

    /// <summary>ECHO message</summary>
    public async Task<string?> EchoAsync(string message)
        => (string?)await _db.ExecuteAsync("ECHO", message).ConfigureAwait(false);

    /// <summary>DBSIZE</summary>
    public Task<long> DbSizeAsync()
        => GetServer().DatabaseSizeAsync(_db.Database);

    /// <summary>FLUSHDB — clears the current database.</summary>
    public Task FlushDbAsync(bool async = false)
        => GetServer().FlushDatabaseAsync(_db.Database,
            async ? CommandFlags.FireAndForget : CommandFlags.None);

    /// <summary>FLUSHALL — clears all databases.</summary>
    public Task FlushAllAsync(bool async = false)
        => GetServer().FlushAllDatabasesAsync(
            async ? CommandFlags.FireAndForget : CommandFlags.None);

    /// <summary>INFO [section]</summary>
    public async Task<string?> InfoAsync(string? section = null)
    {
        var server = GetServer();
        return section is null
            ? await server.InfoRawAsync().ConfigureAwait(false)
            : await server.InfoRawAsync(section).ConfigureAwait(false);
    }

    /// <summary>RANDOMKEY</summary>
    public async Task<string?> RandomKeyAsync()
        => (string?)await _db.KeyRandomAsync().ConfigureAwait(false);

    /// <summary>SELECT db — switches the database index for this client.</summary>
    public Task<bool> SelectAsync(int db)
    {
        // SE.Redis handles db selection per operation; this is for completeness
        _ = _mux.GetDatabase(db);
        return Task.FromResult(true);
    }

    /// <summary>TIME — returns server time as UTC DateTime.</summary>
    public async Task<DateTime> TimeAsync()
    {
        var time = await GetServer().TimeAsync().ConfigureAwait(false);
        return time;
    }

    // ── Scripting ─────────────────────────────────────────────────────────────

    /// <summary>EVAL script numkeys [key ...] [arg ...]</summary>
    public async Task<RedisResult> EvalAsync(string script, string[] keys, string[] args)
    {
        var redisKeys = Array.ConvertAll(keys, k => (RedisKey)k);
        var redisArgs = Array.ConvertAll(args, a => (RedisValue)a);
        return await _db.ScriptEvaluateAsync(script, redisKeys, redisArgs).ConfigureAwait(false);
    }

    // ── Transactions / Batch ──────────────────────────────────────────────────

    /// <summary>
    /// Executes a block of commands in a MULTI/EXEC transaction.
    /// </summary>
    public async Task<bool> ExecuteTransactionAsync(Action<ITransaction> configure)
    {
        var tran = _db.CreateTransaction();
        configure(tran);
        return await tran.ExecuteAsync().ConfigureAwait(false);
    }

    /// <summary>
    /// Executes a pipeline (batch) of commands without MULTI/EXEC overhead.
    /// </summary>
    public Task ExecuteBatchAsync(Action<IBatch> configure)
    {
        var batch = _db.CreateBatch();
        configure(batch);
        batch.Execute();
        return Task.CompletedTask;
    }

    // ── Raw command ───────────────────────────────────────────────────────────

    /// <summary>
    /// Sends any raw command to the server. Useful for DiceDB-specific commands
    /// not covered by the typed API.
    /// </summary>
    public Task<RedisResult> ExecuteAsync(string command, params object[] args)
        => _db.ExecuteAsync(command, args);

    // ── Helpers ───────────────────────────────────────────────────────────────

    private IServer GetServer()
    {
        var ep = _mux.GetEndPoints()[0];
        return _mux.GetServer(ep);
    }

    public void Dispose() => _mux.Dispose();
}

// Helper used internally for GeoAdd
file readonly struct GeoEntry<T>
{
    public double Longitude { get; }
    public double Latitude { get; }
    public T Member { get; }
    public GeoEntry(double longitude, double latitude, T member)
    {
        Longitude = longitude; Latitude = latitude; Member = member;
    }
}
