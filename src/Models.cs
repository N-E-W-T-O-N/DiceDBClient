using StackExchange.Redis;

namespace DiceDB;

// ── Connection options ────────────────────────────────────────────────────────

public sealed class DiceOptions
{
    public string Host { get; set; } = "localhost";
    public int Port { get; set; } = 6379;
    public string? Password { get; set; }
    public int Database { get; set; } = 0;
    public int ConnectTimeout { get; set; } = 5000;
    public int SyncTimeout { get; set; } = 5000;
    public bool AbortOnConnectFail { get; set; } = false;
    public string? ClientName { get; set; }
}

// ── SET options ───────────────────────────────────────────────────────────────

public sealed class SetOptions
{
    /// <summary>Optional expiry.</summary>
    public TimeSpan? Expiry { get; set; }

    /// <summary>NX = only set if key does not exist. XX = only set if key exists.</summary>
    public SetCondition Condition { get; set; } = SetCondition.Always;

    /// <summary>Keep the existing TTL when updating a value (KEEPTTL).</summary>
    public bool KeepTtl { get; set; }
}

public enum SetCondition { Always, NotExists, Exists }

// ── GET.EX options ────────────────────────────────────────────────────────────

public sealed class GetExOptions
{
    public TimeSpan? Expiry { get; set; }
    /// <summary>Remove any existing TTL.</summary>
    public bool Persist { get; set; }
}

// ── Sorted set ────────────────────────────────────────────────────────────────

public readonly struct SortedSetEntry
{
    public string Member { get; }
    public double Score { get; }
    public SortedSetEntry(string member, double score) { Member = member; Score = score; }
    public override string ToString() => $"{Member}={Score}";
}

public sealed class ZAddOptions
{
    public bool NX { get; set; }
    public bool XX { get; set; }
    public bool GT { get; set; }
    public bool LT { get; set; }
    public bool CH { get; set; }
}

public enum SortedSetOrder { Ascending, Descending }

// ── Geo ───────────────────────────────────────────────────────────────────────

public readonly struct GeoEntry
{
    public string Member { get; }
    public double Longitude { get; }
    public double Latitude { get; }
    public GeoEntry(string member, double longitude, double latitude)
    {
        Member = member; Longitude = longitude; Latitude = latitude;
    }
}

public readonly struct GeoPosition
{
    public double Longitude { get; }
    public double Latitude { get; }
    public GeoPosition(double longitude, double latitude) { Longitude = longitude; Latitude = latitude; }
}

public enum GeoUnit { Meters, Kilometers, Miles, Feet }

// ── Scan cursor ───────────────────────────────────────────────────────────────

public sealed class ScanResult
{
    public IReadOnlyList<string> Keys { get; }
    public long Cursor { get; }
    public bool IsDone => Cursor == 0;
    public ScanResult(IReadOnlyList<string> keys, long cursor) { Keys = keys; Cursor = cursor; }
}

// ── Pub/Sub ───────────────────────────────────────────────────────────────────

public sealed class PubSubMessage
{
    public string Channel { get; }
    public string? Message { get; }
    public PubSubMessage(string channel, string? message) { Channel = channel; Message = message; }
}
