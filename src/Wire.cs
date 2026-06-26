using System.Buffers.Binary;
using System.Net.Sockets;
using DiceDB.Generated;
using Google.Protobuf;

namespace DiceDB;

/// <summary>
/// Low-level TCP wire: framing is [4-byte big-endian length][protobuf payload].
/// Each instance owns one TCP connection. Thread-safe for concurrent send+receive.
/// </summary>
internal sealed class Wire : IDisposable
{
    private const int MaxMessageSize = 32 * 1024 * 1024; // 32 MB

    private readonly TcpClient _tcp;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly SemaphoreSlim _readLock = new(1, 1);
    private bool _disposed;

    private Wire(TcpClient tcp)
    {
        _tcp = tcp;
        _tcp.NoDelay = true;
        _stream = tcp.GetStream();
    }

    public static async Task<Wire> ConnectAsync(string host, int port, CancellationToken ct = default)
    {
        var tcp = new TcpClient();
        // netstandard2.1 ConnectAsync overload doesn't accept CancellationToken directly
        var connectTask = tcp.ConnectAsync(host, port);
        if (ct.CanBeCanceled)
        {
            var tcs = new TaskCompletionSource<bool>();
            using var reg = ct.Register(() => tcs.TrySetCanceled());
            var completed = await Task.WhenAny(connectTask, tcs.Task).ConfigureAwait(false);
            if (completed == tcs.Task)
            {
                tcp.Dispose();
                ct.ThrowIfCancellationRequested();
            }
        }
        else
        {
            await connectTask.ConfigureAwait(false);
        }

        return new Wire(tcp);
    }

    public async Task SendAsync(Command cmd, CancellationToken ct = default)
    {
        byte[] payload = cmd.ToByteArray();
        byte[] frame = new byte[4 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)payload.Length);
        Buffer.BlockCopy(payload, 0, frame, 4, payload.Length);

        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(frame, 0, frame.Length, ct).ConfigureAwait(false);
            await _stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public async Task<Result> ReceiveAsync(CancellationToken ct = default)
    {
        await _readLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            // Read 4-byte length prefix
            byte[] header = new byte[4];
            await ReadExactAsync(header, ct).ConfigureAwait(false);
            uint size = BinaryPrimitives.ReadUInt32BigEndian(header);

            if (size == 0 || size > MaxMessageSize)
                throw new DiceDbException($"Invalid frame size: {size}");

            // Read protobuf payload
            byte[] body = new byte[size];
            await ReadExactAsync(body, ct).ConfigureAwait(false);

            return Result.Parser.ParseFrom(body);
        }
        finally
        {
            _readLock.Release();
        }
    }

    private async Task ReadExactAsync(byte[] buffer, CancellationToken ct)
    {
        int offset = 0;
        while (offset < buffer.Length)
        {
            int read = await _stream.ReadAsync(buffer, offset, buffer.Length - offset, ct).ConfigureAwait(false);
            if (read == 0)
                throw new DiceDbException("Connection closed by server");
            offset += read;
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _stream.Dispose();
        _tcp.Dispose();
        _writeLock.Dispose();
        _readLock.Dispose();
    }
}
