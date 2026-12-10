using Foundation.Dotnet.Application.Artifacts;
using Microsoft.AspNetCore.Http;

namespace Foundation.Dotnet.Hosting.Audit;

/// <summary>Preserves the normal audit prefix while forwarding large verified downloads to the client.</summary>
public static class FoundationDownloadAudit
{
    public static void StreamVerifiedFile(HttpContext context, ArtifactStreamResult file)
    {
        if (file.VerifiedFile && context.Features.Get<Capture>() is { } capture)
            capture.Start(context);
    }

    internal sealed class Capture(MemoryStream buffer, Stream destination, int limit)
    {
        public bool Streaming { get; private set; }
        public void Start(HttpContext context)
        {
            if (Streaming || context.Response.HasStarted || buffer.Length != 0 ||
                !ReferenceEquals(context.Response.Body, buffer)) return;
            context.Response.Body = new PrefixStream(destination, buffer, limit);
            Streaming = true;
        }
    }

    private sealed class PrefixStream(Stream destination, MemoryStream prefix, int limit) : Stream
    {
        private void CapturePrefix(ReadOnlySpan<byte> data)
        {
            // The extra byte preserves the existing audit truncation indicator.
            var remaining = (long)limit + 1 - prefix.Length;
            if (remaining > 0) prefix.Write(data[..(int)Math.Min(remaining, data.Length)]);
        }

        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));
        public override void Write(ReadOnlySpan<byte> buffer)
        {
            destination.Write(buffer);
            CapturePrefix(buffer);
        }
        public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken token) =>
            WriteAsync(buffer.AsMemory(offset, count), token).AsTask();
        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken token = default)
        {
            await destination.WriteAsync(buffer, token);
            CapturePrefix(buffer.Span);
        }

        public override void Flush() => destination.Flush();
        public override Task FlushAsync(CancellationToken token) => destination.FlushAsync(token);
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
    }
}
