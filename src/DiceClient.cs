using System.Threading.Channels;
using DiceDB.Generated;

namespace DiceDB;

/// <summary>
/// DiceDB client. Uses two TCP connections: one for commands, one for watch subscriptions.
/// Both connections must be established with HANDSHAKE before use.
/// </summary>
public sealed class DiceClient : IAsyncDisposable
{
    private readonly string _host;
    private readonly int _port;
    private readonly string _id;

    private Wire? _cmdWire;
    private Wire? _watchWire;
    private Channel<WatchResult>? _watchChannel;
    private Task? _watchLoop;
    private CancellationTokenSource? _watchCts;

    // One request at a time on the command wire (same as Go client mutex model)
    private readonly SemaphoreSlim _cmdLock = new(1, 1);

    public DiceClient(string host = "localhost", int port = 7379, string? clientId = null)
    {
        _host = host;
        _port = port;
        _id = clientId ?? Guid.NewGuid().ToString();
    }

    // ── Connection ────────────────────────────────────────────────────────────

    /// <summary>
    /// Establishes the command TCP connection and sends the required HANDSHAKE.
    /// Must be called before any command.
    /// </summary>
    public async Task ConnectAsync(CancellationToken ct = default)
    {
        _cmdWire = await Wire.ConnectAsync(_host, _port, ct).ConfigureAwait(false);

        var handshake = new Command { Cmd = "HANDSHAKE" };
        handshake.Args.Add(_id);
        handshake.Args.Add("command");

        await _cmdWire.SendAsync(handshake, ct).ConfigureAwait(false);
        var result = await _cmdWire.ReceiveAsync(ct).ConfigureAwait(false);

        if (result.Status != Status.Ok)
            throw new DiceDbException($"HANDSHAKE failed: {result.Message}");
    }

    /// <summary>
    /// Closes both connections.
    /// </summary>
    public async Task CloseAsync()
    {
        await DisposeAsync().ConfigureAwait(false);
    }

    // ── Low-level fire ────────────────────────────────────────────────────────

    /// <summary>
    /// Sends a raw command and returns the raw Result. Internal — use typed methods instead.
    /// Thread-safe: only one in-flight request at a time.
    /// </summary>
    internal async Task<Result> FireAsync(Command cmd, CancellationToken ct = default)
    {
        EnsureConnected();
        await _cmdLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _cmdWire!.SendAsync(cmd, ct).ConfigureAwait(false);
            return await _cmdWire.ReceiveAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _cmdLock.Release();
        }
    }

    /// <summary>
    /// Sends a free-form command by name + args and returns the server message.
    /// Useful for commands not yet covered by typed methods.
    /// </summary>
    public async Task<string> FireStringAsync(string command, CancellationToken ct = default, params string[] args)
    {
        var result = await FireAsync(Cmd(command, args), ct).ConfigureAwait(false);
        return result.Message ?? "";
    }

    // ── Watch ─────────────────────────────────────────────────────────────────

    /// <summary>
    /// Returns the channel on which all watch push notifications arrive.
    /// Lazily opens a second TCP connection the first time it is called.
    /// Subscribe using GET.WATCH, HGET.WATCH, etc. on this client.
    /// Unsubscribe with <see cref="UnwatchAsync"/>.
    /// </summary>
    public async Task<ChannelReader<WatchResult>> GetWatchChannelAsync(CancellationToken ct = default)
    {
        if (_watchChannel != null)
            return _watchChannel.Reader;

        _watchChannel = Channel.CreateUnbounded<WatchResult>(new UnboundedChannelOptions
        {
            SingleReader = false,
            SingleWriter = true
        });

        _watchWire = await Wire.ConnectAsync(_host, _port, ct).ConfigureAwait(false);

        var handshake = new Command { Cmd = "HANDSHAKE" };
        handshake.Args.Add(_id);
        handshake.Args.Add("watch");

        await _watchWire.SendAsync(handshake, ct).ConfigureAwait(false);
        var result = await _watchWire.ReceiveAsync(ct).ConfigureAwait(false);
        if (result.Status != Status.Ok)
            throw new DiceDbException($"Watch HANDSHAKE failed: {result.Message}");

        _watchCts = new CancellationTokenSource();
        _watchLoop = Task.Run(() => RunWatchLoopAsync(_watchCts.Token));

        return _watchChannel.Reader;
    }

    private async Task RunWatchLoopAsync(CancellationToken ct)
    {
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var result = await _watchWire!.ReceiveAsync(ct).ConfigureAwait(false);
                _watchChannel!.Writer.TryWrite(ToWatchResult(result));
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex)
        {
            _watchChannel?.Writer.TryComplete(ex);
            return;
        }
        _watchChannel?.Writer.TryComplete();
    }

    // ── String commands ───────────────────────────────────────────────────────

    public async Task<ResponseGet> GetAsync(string key, CancellationToken ct = default)
    {
        var cmd = Cmd("GET", key);
        return ResultMapper.MapGet(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseSet> SetAsync(string key, string value, SetOptions? opts = null, CancellationToken ct = default)
    {
        var cmd = Cmd("SET", key, value);
        if (opts != null)
            foreach (var arg in opts.ToArgs())
                cmd.Args.Add(arg);
        return ResultMapper.MapSet(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseGetEx> GetExAsync(string key, SetOptions? opts = null, CancellationToken ct = default)
    {
        var cmd = Cmd("GETEX", key);
        if (opts != null)
            foreach (var arg in opts.ToArgs())
                cmd.Args.Add(arg);
        return ResultMapper.MapGetEx(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseGetSet> GetSetAsync(string key, string value, CancellationToken ct = default)
        => ResultMapper.MapGetSet(await FireAsync(Cmd("GETSET", key, value), ct).ConfigureAwait(false));

    public async Task<ResponseGetDel> GetDelAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapGetDel(await FireAsync(Cmd("GETDEL", key), ct).ConfigureAwait(false));

    // ── Key commands ──────────────────────────────────────────────────────────

    public async Task<ResponseDel> DelAsync(CancellationToken ct = default, params string[] keys)
        => ResultMapper.MapDel(await FireAsync(Cmd("DEL", keys), ct).ConfigureAwait(false));

    public async Task<ResponseExists> ExistsAsync(CancellationToken ct = default, params string[] keys)
        => ResultMapper.MapExists(await FireAsync(Cmd("EXISTS", keys), ct).ConfigureAwait(false));

    public async Task<ResponseKeys> KeysAsync(string pattern = "*", CancellationToken ct = default)
        => ResultMapper.MapKeys(await FireAsync(Cmd("KEYS", pattern), ct).ConfigureAwait(false));

    public async Task<ResponseTTL> TtlAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapTTL(await FireAsync(Cmd("TTL", key), ct).ConfigureAwait(false));

    public async Task<ResponseType> TypeAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapType(await FireAsync(Cmd("TYPE", key), ct).ConfigureAwait(false));

    // ── Expiry commands ───────────────────────────────────────────────────────

    public async Task<ResponseExpire> ExpireAsync(string key, long seconds, CancellationToken ct = default)
        => ResultMapper.MapExpire(await FireAsync(Cmd("EXPIRE", key, seconds.ToString()), ct).ConfigureAwait(false));

    public async Task<ResponseExpireAt> ExpireAtAsync(string key, long unixTimestamp, CancellationToken ct = default)
        => ResultMapper.MapExpireAt(await FireAsync(Cmd("EXPIREAT", key, unixTimestamp.ToString()), ct).ConfigureAwait(false));

    public async Task<ResponseExpireTime> ExpireTimeAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapExpireTime(await FireAsync(Cmd("EXPIRETIME", key), ct).ConfigureAwait(false));

    // ── Numeric commands ──────────────────────────────────────────────────────

    public async Task<ResponseIncr> IncrAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapIncr(await FireAsync(Cmd("INCR", key), ct).ConfigureAwait(false));

    public async Task<ResponseDecr> DecrAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapDecr(await FireAsync(Cmd("DECR", key), ct).ConfigureAwait(false));

    public async Task<ResponseIncrBy> IncrByAsync(string key, long delta, CancellationToken ct = default)
        => ResultMapper.MapIncrBy(await FireAsync(Cmd("INCRBY", key, delta.ToString()), ct).ConfigureAwait(false));

    public async Task<ResponseDecrBy> DecrByAsync(string key, long delta, CancellationToken ct = default)
        => ResultMapper.MapDecrBy(await FireAsync(Cmd("DECRBY", key, delta.ToString()), ct).ConfigureAwait(false));

    // ── Hash commands ─────────────────────────────────────────────────────────

    public async Task<ResponseHGet> HGetAsync(string key, string field, CancellationToken ct = default)
        => ResultMapper.MapHGet(await FireAsync(Cmd("HGET", key, field), ct).ConfigureAwait(false));

    public async Task<ResponseHSet> HSetAsync(string key, IDictionary<string, string> fields, CancellationToken ct = default)
    {
        var cmd = Cmd("HSET", key);
        foreach (var kv in fields)
        {
            cmd.Args.Add(kv.Key);
            cmd.Args.Add(kv.Value);
        }
        return ResultMapper.MapHSet(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseHGetAll> HGetAllAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapHGetAll(await FireAsync(Cmd("HGETALL", key), ct).ConfigureAwait(false));

    // ── Sorted-set commands ───────────────────────────────────────────────────

    public async Task<ResponseZAdd> ZAddAsync(
        string key,
        IEnumerable<ZMember> members,
        ZAddOptions? opts = null,
        CancellationToken ct = default)
    {
        var cmd = Cmd("ZADD", key);
        if (opts != null)
            foreach (var arg in opts.ToArgs())
                cmd.Args.Add(arg);
        foreach (var m in members)
        {
            cmd.Args.Add(m.Score.ToString());
            cmd.Args.Add(m.Member);
        }
        return ResultMapper.MapZAdd(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseZCount> ZCountAsync(string key, string min, string max, CancellationToken ct = default)
        => ResultMapper.MapZCount(await FireAsync(Cmd("ZCOUNT", key, min, max), ct).ConfigureAwait(false));

    public async Task<ResponseZRange> ZRangeAsync(string key, string start, string stop, CancellationToken ct = default)
        => ResultMapper.MapZRange(await FireAsync(Cmd("ZRANGE", key, start, stop), ct).ConfigureAwait(false));

    public async Task<ResponseZPopMax> ZPopMaxAsync(string key, int count = 1, CancellationToken ct = default)
        => ResultMapper.MapZPopMax(await FireAsync(Cmd("ZPOPMAX", key, count.ToString()), ct).ConfigureAwait(false));

    public async Task<ResponseZPopMin> ZPopMinAsync(string key, int count = 1, CancellationToken ct = default)
        => ResultMapper.MapZPopMin(await FireAsync(Cmd("ZPOPMIN", key, count.ToString()), ct).ConfigureAwait(false));

    public async Task<ResponseZRank> ZRankAsync(string key, string member, CancellationToken ct = default)
        => ResultMapper.MapZRank(await FireAsync(Cmd("ZRANK", key, member), ct).ConfigureAwait(false));

    public async Task<ResponseZCard> ZCardAsync(string key, CancellationToken ct = default)
        => ResultMapper.MapZCard(await FireAsync(Cmd("ZCARD", key), ct).ConfigureAwait(false));

    public async Task<ResponseZRem> ZRemAsync(string key, CancellationToken ct = default, params string[] members)
    {
        var cmd = Cmd("ZREM", key);
        foreach (var m in members) cmd.Args.Add(m);
        return ResultMapper.MapZRem(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    // ── Geo commands ──────────────────────────────────────────────────────────

    public async Task<ResponseGeoAdd> GeoAddAsync(string key, IEnumerable<GeoMember> members, CancellationToken ct = default)
    {
        var cmd = Cmd("GEOADD", key);
        foreach (var m in members)
        {
            cmd.Args.Add(m.Longitude.ToString("G17"));
            cmd.Args.Add(m.Latitude.ToString("G17"));
            cmd.Args.Add(m.Member);
        }
        return ResultMapper.MapGeoAdd(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseGeoDist> GeoDistAsync(string key, string member1, string member2, string unit = "m", CancellationToken ct = default)
        => ResultMapper.MapGeoDist(await FireAsync(Cmd("GEODIST", key, member1, member2, unit), ct).ConfigureAwait(false));

    public async Task<ResponseGeoSearch> GeoSearchAsync(string key, string frommember, string byradius, string unit, CancellationToken ct = default)
    {
        var cmd = Cmd("GEOSEARCH", key, "FROMMEMBER", frommember, "BYRADIUS", byradius, unit);
        return ResultMapper.MapGeoSearch(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseGeoHash> GeoHashAsync(string key, CancellationToken ct = default, params string[] members)
    {
        var cmd = Cmd("GEOHASH", key);
        foreach (var m in members) cmd.Args.Add(m);
        return ResultMapper.MapGeoHash(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseGeoPos> GeoPosAsync(string key, CancellationToken ct = default, params string[] members)
    {
        var cmd = Cmd("GEOPOS", key);
        foreach (var m in members) cmd.Args.Add(m);
        return ResultMapper.MapGeoPos(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    // ── Utility commands ──────────────────────────────────────────────────────

    public async Task<ResponsePing> PingAsync(string? message = null, CancellationToken ct = default)
    {
        var cmd = message is null ? Cmd("PING") : Cmd("PING", message);
        return ResultMapper.MapPing(await FireAsync(cmd, ct).ConfigureAwait(false));
    }

    public async Task<ResponseEcho> EchoAsync(string message, CancellationToken ct = default)
        => ResultMapper.MapEcho(await FireAsync(Cmd("ECHO", message), ct).ConfigureAwait(false));

    public async Task<ResponseFlushDb> FlushDbAsync(CancellationToken ct = default)
        => ResultMapper.MapFlushDb(await FireAsync(Cmd("FLUSHDB"), ct).ConfigureAwait(false));

    // ── Watch commands ────────────────────────────────────────────────────────

    /// <summary>
    /// Subscribes to changes on a key via GET.WATCH.
    /// Returns the fingerprint used to identify updates on <see cref="GetWatchChannelAsync"/>.
    /// </summary>
    public async Task<ulong> GetWatchAsync(string key, CancellationToken ct = default)
    {
        await EnsureWatchConnectionAsync(ct).ConfigureAwait(false);
        var cmd = Cmd("GET.WATCH", key);
        // WATCH commands are sent on the watch wire, response arrives on watch channel
        await _watchWire!.SendAsync(cmd, ct).ConfigureAwait(false);
        // First response is the initial value (also pushed to channel)
        var initial = await _watchWire.ReceiveAsync(ct).ConfigureAwait(false);
        if (initial.Status != Status.Ok)
            throw new DiceDbException($"GET.WATCH failed: {initial.Message}");
        _watchChannel!.Writer.TryWrite(ToWatchResult(initial));
        return initial.Fingerprint64;
    }

    public async Task<ResponseUnwatch> UnwatchAsync(ulong fingerprint, CancellationToken ct = default)
        => ResultMapper.MapUnwatch(await FireAsync(Cmd("UNWATCH", fingerprint.ToString()), ct).ConfigureAwait(false));

    // ── Internals ─────────────────────────────────────────────────────────────

    private void EnsureConnected()
    {
        if (_cmdWire is null)
            throw new InvalidOperationException("Call ConnectAsync() first.");
    }

    private async Task EnsureWatchConnectionAsync(CancellationToken ct)
    {
        if (_watchWire is null)
            await GetWatchChannelAsync(ct).ConfigureAwait(false);
    }

    private static Command Cmd(string name, params string[] args)
    {
        var cmd = new Command { Cmd = name };
        foreach (var a in args) cmd.Args.Add(a);
        return cmd;
    }

    private static WatchResult ToWatchResult(Result r)
    {
        // Watch res types carry no fields themselves — data is in r.Message / r.Fingerprint64
        string? value = null;
        return new WatchResult
        {
            Fingerprint64 = r.Fingerprint64,
            Success = r.Status == Status.Ok,
            Message = r.Message,
            Value = value
        };
    }

    public async ValueTask DisposeAsync()
    {
        _watchCts?.Cancel();
        if (_watchLoop != null)
        {
            try { await _watchLoop.ConfigureAwait(false); }
            catch { /* ignore */ }
        }

        _watchWire?.Dispose();
        _cmdWire?.Dispose();
        _cmdLock.Dispose();
        _watchCts?.Dispose();
    }
}
