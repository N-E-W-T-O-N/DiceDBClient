using DiceDB;

// ── Connect ───────────────────────────────────────────────────────────────────

var client = new DiceClient(host: "localhost", port: 7379);
await client.ConnectAsync();
Console.WriteLine("Connected to DiceDB");

// ── Utility ───────────────────────────────────────────────────────────────────

var ping = await client.PingAsync();
Console.WriteLine($"PING → {ping.Pong}");

// ── String commands ───────────────────────────────────────────────────────────

await client.SetAsync("hello", "world");
var get = await client.GetAsync("hello");
Console.WriteLine($"GET hello → {get.Value}");

await client.SetAsync("counter", "0");
var incr = await client.IncrAsync("counter");
Console.WriteLine($"INCR counter → {incr.Value}");

var incrBy = await client.IncrByAsync("counter", 9);
Console.WriteLine($"INCRBY counter 9 → {incrBy.Value}");

// ── SET with TTL ──────────────────────────────────────────────────────────────

await client.SetAsync("temp", "bye", new SetOptions { Expiry = 10, ExpiryUnit = SetExpiry.Seconds });
var ttl = await client.TtlAsync("temp");
Console.WriteLine($"TTL temp → {ttl.Seconds}s");

// ── Key commands ──────────────────────────────────────────────────────────────

var exists = await client.ExistsAsync(default, "hello", "counter", "nonexistent");
Console.WriteLine($"EXISTS hello counter nonexistent → {exists.Count}");

var keys = await client.KeysAsync("*");
Console.WriteLine($"KEYS * → [{string.Join(", ", keys.Keys)}]");

// ── Hash commands ─────────────────────────────────────────────────────────────

await client.HSetAsync("user:1", new Dictionary<string, string>
{
    ["name"]  = "Alice",
    ["email"] = "alice@example.com",
    ["age"]   = "30"
});

var hget = await client.HGetAsync("user:1", "name");
Console.WriteLine($"HGET user:1 name → {hget.Value}");

var hgetall = await client.HGetAllAsync("user:1");
Console.WriteLine("HGETALL user:1 →");
foreach (var kv in hgetall.Fields)
    Console.WriteLine($"  {kv.Key}: {kv.Value}");

// ── Sorted set commands ───────────────────────────────────────────────────────

await client.ZAddAsync("leaderboard", new[]
{
    new ZMember("alice", 100),
    new ZMember("bob",    85),
    new ZMember("carol", 120),
});

var zcard = await client.ZCardAsync("leaderboard");
Console.WriteLine($"ZCARD leaderboard → {zcard.Count}");

var zrange = await client.ZRangeAsync("leaderboard", "0", "-1");
Console.WriteLine("ZRANGE leaderboard 0 -1 →");
foreach (var m in zrange.Elements)
    Console.WriteLine($"  {m.Member} (score={m.Score})");

// ── Cleanup ───────────────────────────────────────────────────────────────────

await client.FlushDbAsync();
Console.WriteLine("FLUSHDB — database cleared");

await client.CloseAsync();
Console.WriteLine("Disconnected");
