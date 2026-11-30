using System;
using System.IO;
using System.Threading;
using System.Threading.Channels;
using System.Threading.Tasks;

namespace RGB.NET.Devices.Tests.OpenRGB;

/// <summary>
/// One end of an in-memory connection. Closing one end ends the reads of the other and fails its writes.
/// </summary>
internal sealed class TestStream : Stream
{
    #region Properties & Fields

    private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
    private TestStream _peer;
    private ReadOnlyMemory<byte> _current;
    private int _isClosed;

    public bool IsClosed => Volatile.Read(ref _isClosed) != 0;

    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    #endregion

    #region Constructors

    private TestStream() { }

    #endregion

    #region Methods

    public static (TestStream client, TestStream server) CreatePair()
    {
        TestStream client = new();
        TestStream server = new();
        client._peer = server;
        server._peer = client;
        return (client, server);
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        while (_current.IsEmpty)
        {
            if (!await _incoming.Reader.WaitToReadAsync(cancellationToken)) return 0;
            if (_incoming.Reader.TryRead(out byte[] chunk))
                _current = chunk;
        }

        int count = Math.Min(buffer.Length, _current.Length);
        _current[..count].CopyTo(buffer);
        _current = _current[count..];
        return count;
    }

    public override int Read(byte[] buffer, int offset, int count) => ReadAsync(buffer.AsMemory(offset, count)).AsTask().GetAwaiter().GetResult();

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        if (IsClosed || !_peer._incoming.Writer.TryWrite(buffer.ToArray())) throw new IOException("The connection is closed.");
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        Write(buffer.Span);
        return ValueTask.CompletedTask;
    }

    public override void Flush() { }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (Interlocked.Exchange(ref _isClosed, 1) == 0)
        {
            _incoming.Writer.TryComplete();
            _peer._incoming.Writer.TryComplete();
        }

        base.Dispose(disposing);
    }

    #endregion
}
