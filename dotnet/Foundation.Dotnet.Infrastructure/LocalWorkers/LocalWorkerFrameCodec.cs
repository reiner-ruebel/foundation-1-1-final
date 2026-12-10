using System.Buffers.Binary;

namespace Foundation.Dotnet.Infrastructure.LocalWorkers;

/// <summary>
/// Internal framing only. The authenticated channel must own the stream and
/// serialize calls. A valid frame conveys no peer identity or effect authority.
/// A failed/partial exchange retires the connection; never retry on that stream.
/// </summary>
internal static class LocalWorkerFrameCodec
{
    internal const int HeaderBytes = 12, MaximumPayloadBytes = 65536;
    internal static readonly TimeSpan MaximumDeadline = TimeSpan.FromSeconds(30);

    internal static async Task<byte[]> ReadAsync(Stream stream, TimeSpan deadline,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            ValidateDeadline(deadline);
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(deadline);
            budget.Token.ThrowIfCancellationRequested();
            byte[] header = new byte[HeaderBytes];
            await stream.ReadExactlyAsync(header, budget.Token);
            budget.Token.ThrowIfCancellationRequested();
            if (!header.AsSpan(0, 4).SequenceEqual("FWL1"u8) ||
                BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(8, 4)) != 0)
                throw Rejected();
            uint length = BinaryPrimitives.ReadUInt32BigEndian(header.AsSpan(4, 4));
            if (length is 0 or > MaximumPayloadBytes) throw Rejected();
            byte[] payload = new byte[length];
            await stream.ReadExactlyAsync(payload, budget.Token);
            budget.Token.ThrowIfCancellationRequested();
            return payload;
        }
        catch (OperationCanceledException)
        {
            Retire(stream);
            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException("local-worker-frame-cancelled", cancellationToken);
            throw new TimeoutException("local-worker-frame-timeout");
        }
        catch
        {
            Retire(stream);
            throw Rejected();
        }
    }

    internal static async Task WriteAsync(Stream stream, ReadOnlyMemory<byte> payload,
        TimeSpan deadline, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        try
        {
            ValidateDeadline(deadline);
            if (payload.Length is 0 or > MaximumPayloadBytes) throw Rejected();
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            budget.CancelAfter(deadline);
            budget.Token.ThrowIfCancellationRequested();
            // One bounded snapshot keeps header length/data coherent even if the
            // trusted caller reuses its buffer while asynchronous I/O is pending.
            byte[] frame = new byte[HeaderBytes + payload.Length];
            "FWL1"u8.CopyTo(frame);
            BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(4, 4), (uint)payload.Length);
            payload.Span.CopyTo(frame.AsSpan(HeaderBytes));
            await stream.WriteAsync(frame, budget.Token);
            budget.Token.ThrowIfCancellationRequested();
        }
        catch (OperationCanceledException)
        {
            Retire(stream);
            if (cancellationToken.IsCancellationRequested)
                throw new OperationCanceledException("local-worker-frame-cancelled", cancellationToken);
            throw new TimeoutException("local-worker-frame-timeout");
        }
        catch
        {
            Retire(stream);
            throw Rejected();
        }
    }

    private static void ValidateDeadline(TimeSpan deadline)
    {
        if (deadline <= TimeSpan.Zero || deadline > MaximumDeadline) throw Rejected();
    }

    private static IOException Rejected() => new("local-worker-frame-rejected");

    private static void Retire(Stream stream)
    {
        try { stream.Dispose(); }
        catch { /* A trusted transport owns teardown; never expose native details. */ }
    }
}
