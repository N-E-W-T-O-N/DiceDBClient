using DiceDB.Generated;

namespace DiceDB;

internal static class ResultMapper
{
    // ── Helpers ───────────────────────────────────────────────────────────────

    private static void EnsureOk(Result r)
    {
        if (r.Status != Status.Ok)
            throw new DiceDbException(r.Message ?? "Unknown error from server");
    }

    private static T Expect<T>(Result r, Result.ResponseOneofCase expected, Func<Result, T> extract)
    {
        EnsureOk(r);
        if (r.ResponseCase != expected)
            throw new DiceDbException($"Expected {expected} but got {r.ResponseCase}");
        return extract(r);
    }

    private static Response Base(Result r) => new()
    {
        Success = true,
        Message = r.Message,
        Fingerprint64 = r.Fingerprint64
    };

    // ── String ────────────────────────────────────────────────────────────────

    public static ResponseGet MapGet(Result r) => Expect(r, Result.ResponseOneofCase.GETRes, x =>
        new ResponseGet { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.GETRes.Value });

    public static ResponseSet MapSet(Result r) => Expect(r, Result.ResponseOneofCase.SETRes, x =>
        new ResponseSet { Message = x.Message, Fingerprint64 = x.Fingerprint64 });

    public static ResponseGetEx MapGetEx(Result r) => Expect(r, Result.ResponseOneofCase.GETEXRes, x =>
        new ResponseGetEx { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.GETEXRes.Value });

    public static ResponseGetSet MapGetSet(Result r) => Expect(r, Result.ResponseOneofCase.GETSETRes, x =>
        new ResponseGetSet { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.GETSETRes.Value });

    public static ResponseGetDel MapGetDel(Result r) => Expect(r, Result.ResponseOneofCase.GETDELRes, x =>
        new ResponseGetDel { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.GETDELRes.Value });

    // ── Key ───────────────────────────────────────────────────────────────────

    public static ResponseDel MapDel(Result r) => Expect(r, Result.ResponseOneofCase.DELRes, x =>
        new ResponseDel { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.DELRes.Count });

    public static ResponseExists MapExists(Result r) => Expect(r, Result.ResponseOneofCase.EXISTSRes, x =>
        new ResponseExists { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.EXISTSRes.Count });

    public static ResponseKeys MapKeys(Result r) => Expect(r, Result.ResponseOneofCase.KEYSRes, x =>
        new ResponseKeys { Message = x.Message, Fingerprint64 = x.Fingerprint64, Keys = x.KEYSRes.Keys });

    public static ResponseTTL MapTTL(Result r) => Expect(r, Result.ResponseOneofCase.TTLRes, x =>
        new ResponseTTL { Message = x.Message, Fingerprint64 = x.Fingerprint64, Seconds = x.TTLRes.Seconds });

    public static ResponseType MapType(Result r) => Expect(r, Result.ResponseOneofCase.TYPERes, x =>
        new ResponseType { Message = x.Message, Fingerprint64 = x.Fingerprint64, TypeName = x.TYPERes.Type });

    // ── Expiry ────────────────────────────────────────────────────────────────

    public static ResponseExpire MapExpire(Result r) => Expect(r, Result.ResponseOneofCase.EXPIRERes, x =>
        new ResponseExpire { Message = x.Message, Fingerprint64 = x.Fingerprint64, IsChanged = x.EXPIRERes.IsChanged });

    public static ResponseExpireAt MapExpireAt(Result r) => Expect(r, Result.ResponseOneofCase.EXPIREATRes, x =>
        new ResponseExpireAt { Message = x.Message, Fingerprint64 = x.Fingerprint64, IsChanged = x.EXPIREATRes.IsChanged });

    public static ResponseExpireTime MapExpireTime(Result r) => Expect(r, Result.ResponseOneofCase.EXPIRETIMERes, x =>
        new ResponseExpireTime { Message = x.Message, Fingerprint64 = x.Fingerprint64, UnixSeconds = x.EXPIRETIMERes.UnixSec });

    // ── Numeric ───────────────────────────────────────────────────────────────

    public static ResponseIncr MapIncr(Result r) => Expect(r, Result.ResponseOneofCase.INCRRes, x =>
        new ResponseIncr { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.INCRRes.Value });

    public static ResponseDecr MapDecr(Result r) => Expect(r, Result.ResponseOneofCase.DECRRes, x =>
        new ResponseDecr { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.DECRRes.Value });

    public static ResponseIncrBy MapIncrBy(Result r) => Expect(r, Result.ResponseOneofCase.INCRBYRes, x =>
        new ResponseIncrBy { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.INCRBYRes.Value });

    public static ResponseDecrBy MapDecrBy(Result r) => Expect(r, Result.ResponseOneofCase.DECRBYRes, x =>
        new ResponseDecrBy { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.DECRBYRes.Value });

    // ── Hash ──────────────────────────────────────────────────────────────────

    public static ResponseHGet MapHGet(Result r) => Expect(r, Result.ResponseOneofCase.HGETRes, x =>
        new ResponseHGet { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.HGETRes.Value });

    public static ResponseHSet MapHSet(Result r) => Expect(r, Result.ResponseOneofCase.HSETRes, x =>
        new ResponseHSet { Message = x.Message, Fingerprint64 = x.Fingerprint64, FieldsAdded = x.HSETRes.Count });

    public static ResponseHGetAll MapHGetAll(Result r) => Expect(r, Result.ResponseOneofCase.HGETALLRes, x =>
    {
        var dict = new Dictionary<string, string>();
        foreach (var e in x.HGETALLRes.Elements)
            dict[e.Key] = e.Value;
        return new ResponseHGetAll { Message = x.Message, Fingerprint64 = x.Fingerprint64, Fields = dict };
    });

    // ── Sorted Set ────────────────────────────────────────────────────────────

    public static ResponseZAdd MapZAdd(Result r) => Expect(r, Result.ResponseOneofCase.ZADDRes, x =>
        new ResponseZAdd { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.ZADDRes.Count });

    public static ResponseZCount MapZCount(Result r) => Expect(r, Result.ResponseOneofCase.ZCOUNTRes, x =>
        new ResponseZCount { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.ZCOUNTRes.Count });

    public static ResponseZRange MapZRange(Result r) => Expect(r, Result.ResponseOneofCase.ZRANGERes, x =>
    {
        var list = new List<ZMember>(x.ZRANGERes.Elements.Count);
        foreach (var e in x.ZRANGERes.Elements)
            list.Add(new ZMember(e.Member, e.Score));
        return new ResponseZRange { Message = x.Message, Fingerprint64 = x.Fingerprint64, Elements = list };
    });

    public static ResponseZPopMax MapZPopMax(Result r) => Expect(r, Result.ResponseOneofCase.ZPOPMAXRes, x =>
    {
        var list = new List<ZMember>(x.ZPOPMAXRes.Elements.Count);
        foreach (var e in x.ZPOPMAXRes.Elements)
            list.Add(new ZMember(e.Member, e.Score));
        return new ResponseZPopMax { Message = x.Message, Fingerprint64 = x.Fingerprint64, Elements = list };
    });

    public static ResponseZPopMin MapZPopMin(Result r) => Expect(r, Result.ResponseOneofCase.ZPOPMINRes, x =>
    {
        var list = new List<ZMember>(x.ZPOPMINRes.Elements.Count);
        foreach (var e in x.ZPOPMINRes.Elements)
            list.Add(new ZMember(e.Member, e.Score));
        return new ResponseZPopMin { Message = x.Message, Fingerprint64 = x.Fingerprint64, Elements = list };
    });

    public static ResponseZRank MapZRank(Result r) => Expect(r, Result.ResponseOneofCase.ZRANKRes, x =>
        new ResponseZRank { Message = x.Message, Fingerprint64 = x.Fingerprint64, Rank = x.ZRANKRes.Element?.Score ?? -1 });

    public static ResponseZCard MapZCard(Result r) => Expect(r, Result.ResponseOneofCase.ZCARDRes, x =>
        new ResponseZCard { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.ZCARDRes.Count });

    public static ResponseZRem MapZRem(Result r) => Expect(r, Result.ResponseOneofCase.ZREMRes, x =>
        new ResponseZRem { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.ZREMRes.Count });

    // ── Geo ───────────────────────────────────────────────────────────────────

    public static ResponseGeoAdd MapGeoAdd(Result r) => Expect(r, Result.ResponseOneofCase.GEOADDRes, x =>
        new ResponseGeoAdd { Message = x.Message, Fingerprint64 = x.Fingerprint64, Count = x.GEOADDRes.Count });

    public static ResponseGeoDist MapGeoDist(Result r) => Expect(r, Result.ResponseOneofCase.GEODISTRes, x =>
        new ResponseGeoDist { Message = x.Message, Fingerprint64 = x.Fingerprint64, Distance = x.GEODISTRes.Distance });

    public static ResponseGeoSearch MapGeoSearch(Result r) => Expect(r, Result.ResponseOneofCase.GEOSEARCHRes, x =>
    {
        var list = new List<string>(x.GEOSEARCHRes.Elements.Count);
        foreach (var e in x.GEOSEARCHRes.Elements)
            list.Add(e.Member);
        return new ResponseGeoSearch { Message = x.Message, Fingerprint64 = x.Fingerprint64, Members = list };
    });

    public static ResponseGeoHash MapGeoHash(Result r) => Expect(r, Result.ResponseOneofCase.GEOHASHRes, x =>
        new ResponseGeoHash { Message = x.Message, Fingerprint64 = x.Fingerprint64, Hashes = x.GEOHASHRes.Hashes });

    public static ResponseGeoPos MapGeoPos(Result r) => Expect(r, Result.ResponseOneofCase.GEOPOSRes, x =>
    {
        var list = new List<GeoCoords>(x.GEOPOSRes.Coords.Count);
        foreach (var c in x.GEOPOSRes.Coords)
            list.Add(new GeoCoords(c.Longitude, c.Latitude));
        return new ResponseGeoPos { Message = x.Message, Fingerprint64 = x.Fingerprint64, Coords = list };
    });

    // ── Utility ───────────────────────────────────────────────────────────────

    public static ResponsePing MapPing(Result r) => Expect(r, Result.ResponseOneofCase.PINGRes, x =>
        new ResponsePing { Message = x.Message, Fingerprint64 = x.Fingerprint64, Pong = x.PINGRes.Message });

    public static ResponseEcho MapEcho(Result r) => Expect(r, Result.ResponseOneofCase.ECHORes, x =>
        new ResponseEcho { Message = x.Message, Fingerprint64 = x.Fingerprint64, Value = x.ECHORes.Message });

    public static ResponseHandshake MapHandshake(Result r) => Expect(r, Result.ResponseOneofCase.HANDSHAKERes, x =>
        new ResponseHandshake { Message = x.Message, Fingerprint64 = x.Fingerprint64 });

    public static ResponseFlushDb MapFlushDb(Result r) => Expect(r, Result.ResponseOneofCase.FLUSHDBRes, x =>
        new ResponseFlushDb { Message = x.Message, Fingerprint64 = x.Fingerprint64 });

    public static ResponseUnwatch MapUnwatch(Result r) => Expect(r, Result.ResponseOneofCase.UNWATCHRes, x =>
        new ResponseUnwatch { Message = x.Message, Fingerprint64 = x.Fingerprint64 });
}
