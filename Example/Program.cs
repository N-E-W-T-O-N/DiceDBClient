using DiceDB;

// ── Connect ───────────────────────────────────────────────────────────────────
// DiceDB is Redis-compatible. Default port: 6379.
// Pull the image: docker run --name dicedb -p 6379:6379 dicedb/dicedb

var host = Environment.GetEnvironmentVariable("DICEDB_HOST") ?? "localhost";
var port = int.TryParse(Environment.GetEnvironmentVariable("DICEDB_PORT"), out var p) ? p : 6379;
var db = await DiceClient.ConnectAsync(host, port);
Console.WriteLine("Connected to DiceDB");

// ── Ping ──────────────────────────────────────────────────────────────────────
Console.WriteLine(await db.PingAsync());               // PONG
Console.WriteLine(await db.PingAsync("hello dice"));   // hello dice

// ── String commands ───────────────────────────────────────────────────────────
await db.SetAsync("greeting", "world");
Console.WriteLine($"GET greeting  → {await db.GetAsync("greeting")}");

await db.SetAsync("expiring", "bye", new SetOptions { Expiry = TimeSpan.FromSeconds(30) });
Console.WriteLine($"TTL expiring  → {await db.TtlAsync("expiring")}s");

await db.SetAsync("nx-key", "first",  new SetOptions { Condition = SetCondition.NotExists });
await db.SetAsync("nx-key", "second", new SetOptions { Condition = SetCondition.NotExists });
Console.WriteLine($"NX key        → {await db.GetAsync("nx-key")}"); // "first"

// ── Numeric ───────────────────────────────────────────────────────────────────
await db.SetAsync("counter", "0");
Console.WriteLine($"INCR          → {await db.IncrAsync("counter")}");   // 1
Console.WriteLine($"INCRBY 9      → {await db.IncrByAsync("counter", 9)}"); // 10
Console.WriteLine($"INCRBYFLOAT   → {await db.IncrByFloatAsync("counter", 0.5)}"); // 10.5

// ── MGET / MSET ──────────────────────────────────────────────────────────────
await db.MSetAsync(new Dictionary<string, string>
{
    ["k1"] = "v1", ["k2"] = "v2", ["k3"] = "v3"
});
var multi = await db.MGetAsync("k1", "k2", "k3", "missing");
Console.WriteLine($"MGET          → [{string.Join(", ", multi)}]");

// ── Key commands ──────────────────────────────────────────────────────────────
Console.WriteLine($"EXISTS        → {await db.ExistsAsync("greeting", "counter", "nope")}");
Console.WriteLine($"TYPE greeting → {await db.TypeAsync("greeting")}");

// ── Hash commands ─────────────────────────────────────────────────────────────
await db.HSetAsync("user:1", new Dictionary<string, string>
{
    ["name"] = "Alice", ["email"] = "alice@dice.db", ["age"] = "30"
});
Console.WriteLine($"HGET          → {await db.HGetAsync("user:1", "name")}");
Console.WriteLine($"HLEN          → {await db.HLenAsync("user:1")}");
var all = await db.HGetAllAsync("user:1");
Console.WriteLine("HGETALL →");
foreach (var kv in all)
    Console.WriteLine($"  {kv.Key}: {kv.Value}");

// ── List commands ─────────────────────────────────────────────────────────────
await db.RPushAsync("queue", "task1", "task2", "task3");
Console.WriteLine($"LLEN          → {await db.LLenAsync("queue")}");
Console.WriteLine($"LPOP          → {await db.LPopAsync("queue")}");
var range = await db.LRangeAsync("queue", 0, -1);
Console.WriteLine($"LRANGE        → [{string.Join(", ", range)}]");

// ── Set commands ──────────────────────────────────────────────────────────────
await db.SAddAsync("tags", "go", "csharp", "redis", "dicedb");
Console.WriteLine($"SCARD         → {await db.SCardAsync("tags")}");
Console.WriteLine($"SISMEMBER     → {await db.SIsMemberAsync("tags", "dicedb")}");

// ── Sorted set ────────────────────────────────────────────────────────────────
await db.ZAddAsync("leaderboard", new[]
{
    new SortedSetEntry("alice", 100),
    new SortedSetEntry("bob",    85),
    new SortedSetEntry("carol", 120),
});
Console.WriteLine($"ZCARD         → {await db.ZCardAsync("leaderboard")}");
Console.WriteLine($"ZSCORE alice  → {await db.ZScoreAsync("leaderboard", "alice")}");
var top = await db.ZRangeAsync("leaderboard", 0, -1, SortedSetOrder.Descending);
Console.WriteLine("ZRANGE DESC →");
foreach (var e in top)
    Console.WriteLine($"  {e.Member} ({e.Score})");

// ── Cleanup ───────────────────────────────────────────────────────────────────
await db.FlushDbAsync();
Console.WriteLine("\nFLUSHDB — done");
db.Dispose();
