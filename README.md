# (UnOfficial) DiceDB C# Client

A typed, async .NET client for [DiceDB](https://github.com/dicedb/dicedb) — a Redis-compatible,
in-memory database (a fork of Valkey/Redis speaking the RESP protocol on port `6379`).

The client is a thin, DiceDB-branded wrapper over [StackExchange.Redis](https://github.com/StackExchange/StackExchange.Redis).
Every method takes and returns plain C# types (`string?`, `long`, `bool`, …) instead of `RedisValue`,
so you never touch the underlying RESP types unless you want to.

> **Why StackExchange.Redis and not NRedisStack?** NRedisStack targets the Redis *Stack* modules
> (JSON, Search, TimeSeries, Bloom) which DiceDB does not implement. StackExchange.Redis covers the
> core RESP command set DiceDB actually supports.

> **Looking for legacy DiceDB?** The earlier DiceDB
> ([dice-legacy](https://github.com/dicedb/dice-legacy)) used a custom binary TCP + Protobuf
> protocol on port `7379`, not RESP. The Protobuf-based implementation of this client for that
> protocol lives on a dedicated branch:
> **[github.com/N-E-W-T-O-N/DiceDBClient (legacy branch)](https://github.com/N-E-W-T-O-N/DiceDBClient/tree/legacy)**.
> The link points at an explicit branch, so it stays valid even when the repo's default branch changes.

## Do you even need this client?

**Be honest with yourself before adopting this.** Because current DiceDB *is* a Valkey fork
speaking plain RESP on port `6379`, [StackExchange.Redis](https://github.com/StackExchange/StackExchange.Redis)
already talks to it perfectly. This wrapper adds DiceDB-branded names, plain-type returns, and a
smaller curated surface — **ergonomics and branding, not new capability**.

**You probably don't need it if:**

- Your team already knows Redis / StackExchange.Redis — the wrapper is just another layer to learn
  and keep in sync.
- You need the full command set — SE.Redis exposes everything; this client hand-picks ~80 methods
  (anything missing falls through to raw `ExecuteAsync`).
- You want pooling, cluster, sentinel, or profiling — all already built into SE.Redis.

**It's worth keeping if:**

- **DiceDB diverges from Redis.** If DiceDB (re)introduces DiceDB-specific commands — e.g. its
  reactive query-subscription / `.WATCH` model that has no Redis equivalent — a dedicated client
  that surfaces those as first-class typed methods has real, non-substitutable value. *That* is the
  reason a DiceDB-specific client should exist.
- You're shipping a public SDK and want a branded, opinionated, smaller API surface for DX.
- You want to hide RESP / SE.Redis entirely behind a deliberate abstraction boundary.

| If your goal is…                                   | Recommendation                                                                 |
|----------------------------------------------------|--------------------------------------------------------------------------------|
| Just use DiceDB in an app today                    | **Drop the wrapper** — use StackExchange.Redis directly.                        |
| Ship a real DiceDB SDK with future DiceDB-only features | **Keep it**, but justify it with DiceDB-specific commands SE.Redis can't model. |
| Learning exercise / portfolio                      | Keep it — it's a clean wrapper.                                                 |

As a pure Redis passthrough, Valkey + StackExchange.Redis already win on support, maturity, and
zero maintenance. What makes this project defensible long-term is **DiceDB-specific surface that
generic Redis clients don't have**.

## Requirements

- .NET targeting `netstandard2.1` or later
- A running DiceDB server (Docker image: `dicedb/dicedb`)

## Quick start

### 1. Run DiceDB

```bash
docker run --name dicedb -p 6379:6379 dicedb/dicedb \
  dicedb-server --port 6379 --maxmemory 500mb --protected-mode no
```

> `--protected-mode no` is required when connecting from outside the container (e.g. the Docker
> host connects over the bridge network, not loopback).

### 2. Connect and use

```csharp
using DiceDB;

var db = await DiceClient.ConnectAsync("localhost", 6379);

await db.SetAsync("greeting", "world");
Console.WriteLine(await db.GetAsync("greeting"));      // world

await db.SetAsync("expiring", "bye", new SetOptions { Expiry = TimeSpan.FromSeconds(30) });
await db.IncrByAsync("counter", 10);

db.Dispose();
```

## Connection options

```csharp
var db = await DiceClient.ConnectAsync(new DiceOptions
{
    Host = "localhost",
    Port = 6379,
    Password = null,
    Database = 0,
    ConnectTimeout = 5000,
    SyncTimeout = 5000,
    AbortOnConnectFail = false,
    ClientName = "my-app",
});
```

Admin commands (`FLUSHDB`, `FLUSHALL`) are enabled by default.

## Supported commands

| Category        | Methods |
|-----------------|---------|
| **Strings**     | `Get`, `Set`, `MGet`, `MSet`, `GetEx`, `GetSet`, `GetDel`, `Append`, `StrLen` |
| **Numeric**     | `Incr`, `Decr`, `IncrBy`, `DecrBy`, `IncrByFloat` |
| **Keys**        | `Del`, `Exists`, `Keys`, `Scan`, `Ttl`, `PTtl`, `Type`, `Rename`, `RenameNx`, `Expire`, `ExpireAt`, `Persist`, `Copy`, `RandomKey`, `Select` |
| **Hashes**      | `HGet`, `HMGet`, `HSet`, `HSetNx`, `HGetAll`, `HDel`, `HExists`, `HLen`, `HKeys`, `HVals`, `HIncrBy`, `HIncrByFloat` |
| **Lists**       | `LPush`, `RPush`, `LPop`, `RPop`, `LLen`, `LRange`, `LIndex`, `LSet`, `LTrim` |
| **Sets**        | `SAdd`, `SRem`, `SIsMember`, `SMIsMember`, `SMembers`, `SCard`, `SPop`, `SUnion`, `SInter`, `SDiff` |
| **Sorted sets** | `ZAdd`, `ZRange`, `ZRangeByScore`, `ZCount`, `ZCard`, `ZScore`, `ZRank`, `ZRevRank`, `ZRem`, `ZPopMax`, `ZPopMin`, `ZIncrBy` |
| **Geo**         | `GeoAdd`, `GeoDist`, `GeoPos`, `GeoHash` |
| **HyperLogLog** | `PfAdd`, `PfCount` |
| **Pub/Sub**     | `Publish`, `Subscribe` |
| **Server**      | `Ping`, `Echo`, `DbSize`, `FlushDb`, `FlushAll`, `Info`, `Time` |
| **Advanced**    | `Eval` (Lua), `ExecuteTransaction` (MULTI/EXEC), `ExecuteBatch` (pipeline), `Execute` (raw command) |

All methods are async and suffixed with `Async`.

### Pub/Sub example

```csharp
await using var sub = await db.SubscribeAsync("news", msg =>
    Console.WriteLine($"{msg.Channel}: {msg.Message}"));

await db.PublishAsync("news", "hello subscribers");
```

### Raw commands

Any command not wrapped explicitly can be sent through `ExecuteAsync`:

```csharp
var result = await db.ExecuteAsync("SET", "k", "v", "EX", "60");
```

## Running with Docker Compose

The repo ships a `docker-compose.yml` that brings up DiceDB and the example app together:

```bash
docker-compose up --build
```

The example service waits for DiceDB's health check, then connects using the `DICEDB_HOST` and
`DICEDB_PORT` environment variables (defaults: `localhost` / `6379`).

## Project layout

```
src/                 # DiceDB client library (netstandard2.1)
  DiceClient.cs      # the client surface
  Models.cs          # options & result types
  DiceDbException.cs # connection error wrapper
Example/             # runnable demo (Program.cs)
Dockerfile           # builds the example app
docker-compose.yml   # DiceDB + example orchestration
```

## Running the example locally

```bash
dotnet run --project Example
```
