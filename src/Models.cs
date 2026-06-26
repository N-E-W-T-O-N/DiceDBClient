namespace DiceDB;

// ── Base ──────────────────────────────────────────────────────────────────────

public record Response
{
    public bool Success { get; init; } = true;
    public string? Message { get; init; }
    public ulong Fingerprint64 { get; init; }
}

// ── String commands ───────────────────────────────────────────────────────────

public record ResponseGet : Response    { public string Value { get; init; } = ""; }
public record ResponseSet : Response    { }
public record ResponseGetEx : Response  { public string Value { get; init; } = ""; }
public record ResponseGetSet : Response { public string Value { get; init; } = ""; }
public record ResponseGetDel : Response { public string Value { get; init; } = ""; }

// ── Key commands ──────────────────────────────────────────────────────────────

public record ResponseDel : Response      { public long Count { get; init; } }
public record ResponseExists : Response   { public long Count { get; init; } }
public record ResponseKeys : Response     { public IReadOnlyList<string> Keys { get; init; } = Array.Empty<string>(); }
public record ResponseTTL : Response      { public long Seconds { get; init; } }
public record ResponseType : Response     { public string TypeName { get; init; } = ""; }

// ── Expiry commands ───────────────────────────────────────────────────────────

public record ResponseExpire : Response     { public bool IsChanged { get; init; } }
public record ResponseExpireAt : Response   { public bool IsChanged { get; init; } }
public record ResponseExpireTime : Response { public long UnixSeconds { get; init; } }

// ── Numeric commands ──────────────────────────────────────────────────────────

public record ResponseIncr : Response   { public long Value { get; init; } }
public record ResponseDecr : Response   { public long Value { get; init; } }
public record ResponseIncrBy : Response { public long Value { get; init; } }
public record ResponseDecrBy : Response { public long Value { get; init; } }

// ── Hash commands ─────────────────────────────────────────────────────────────

public record ResponseHGet : Response   { public string Value { get; init; } = ""; }
public record ResponseHSet : Response   { public long FieldsAdded { get; init; } }
public record ResponseHGetAll : Response
{
    public IReadOnlyDictionary<string, string> Fields { get; init; }
        = new Dictionary<string, string>();
}

// ── Sorted-set commands ───────────────────────────────────────────────────────

public record ZMember(string Member, long Score);

public record ResponseZAdd : Response   { public long Count { get; init; } }
public record ResponseZCount : Response { public long Count { get; init; } }
public record ResponseZRange : Response { public IReadOnlyList<ZMember> Elements { get; init; } = Array.Empty<ZMember>(); }
public record ResponseZPopMax : Response { public IReadOnlyList<ZMember> Elements { get; init; } = Array.Empty<ZMember>(); }
public record ResponseZPopMin : Response { public IReadOnlyList<ZMember> Elements { get; init; } = Array.Empty<ZMember>(); }
public record ResponseZRank : Response  { public long Rank { get; init; } }
public record ResponseZCard : Response  { public long Count { get; init; } }
public record ResponseZRem : Response   { public long Count { get; init; } }

// ── Geo commands ──────────────────────────────────────────────────────────────

public record GeoMember(string Member, double Longitude, double Latitude);
public record GeoCoords(double Longitude, double Latitude);

public record ResponseGeoAdd : Response    { public long Count { get; init; } }
public record ResponseGeoDist : Response   { public double Distance { get; init; } }
public record ResponseGeoSearch : Response { public IReadOnlyList<string> Members { get; init; } = Array.Empty<string>(); }
public record ResponseGeoHash : Response   { public IReadOnlyList<string> Hashes { get; init; } = Array.Empty<string>(); }
public record ResponseGeoPos : Response    { public IReadOnlyList<GeoCoords> Coords { get; init; } = Array.Empty<GeoCoords>(); }

// ── Utility commands ──────────────────────────────────────────────────────────

public record ResponsePing : Response    { public string Pong { get; init; } = "PONG"; }
public record ResponseEcho : Response    { public string Value { get; init; } = ""; }
public record ResponseFlushDb : Response { }
public record ResponseHandshake : Response { }
public record ResponseUnwatch : Response { }

// ── Watch ─────────────────────────────────────────────────────────────────────

/// <summary>
/// A push notification arriving on the watch connection.
/// Check <see cref="Fingerprint64"/> to match against the value returned by GetWatchAsync.
/// </summary>
public record WatchResult
{
    public ulong Fingerprint64 { get; init; }
    public bool Success { get; init; }
    public string? Message { get; init; }
    public string? Value { get; init; }
}

// ── Options ───────────────────────────────────────────────────────────────────

public enum SetExpiry { Seconds, Milliseconds, UnixSeconds, UnixMilliseconds }

public sealed class SetOptions
{
    public long? Expiry { get; set; }
    public SetExpiry ExpiryUnit { get; set; } = SetExpiry.Seconds;
    public bool NX { get; set; }
    public bool XX { get; set; }
    public bool KeepTTL { get; set; }

    internal IEnumerable<string> ToArgs()
    {
        if (Expiry.HasValue)
        {
            yield return ExpiryUnit switch
            {
                SetExpiry.Seconds           => "EX",
                SetExpiry.Milliseconds      => "PX",
                SetExpiry.UnixSeconds       => "EXAT",
                SetExpiry.UnixMilliseconds  => "PXAT",
                _ => "EX"
            };
            yield return Expiry.Value.ToString();
        }
        if (NX) yield return "NX";
        if (XX) yield return "XX";
        if (KeepTTL) yield return "KEEPTTL";
    }
}

public sealed class ZAddOptions
{
    public bool NX { get; set; }
    public bool XX { get; set; }
    public bool GT { get; set; }
    public bool LT { get; set; }
    public bool CH { get; set; }
    public bool Incr { get; set; }

    internal IEnumerable<string> ToArgs()
    {
        if (NX) yield return "NX";
        if (XX) yield return "XX";
        if (GT) yield return "GT";
        if (LT) yield return "LT";
        if (CH) yield return "CH";
        if (Incr) yield return "INCR";
    }
}
