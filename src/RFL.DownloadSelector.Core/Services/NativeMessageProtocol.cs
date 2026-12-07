// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Buffers.Binary;
using System.Text;

namespace RFL.DownloadSelector.Core.Services;

public interface INativeMessageProtocol
{
    Task<string?> ReadMessageAsync(Stream input, CancellationToken cancellationToken = default);
    Task WriteMessageAsync(Stream output, string json, CancellationToken cancellationToken = default);
}

public class NativeMessageProtocol : INativeMessageProtocol
{
    public const int MaxMessageBytes = 1024 * 1024; // 1 MB Chrome Native Messaging cap

    public async Task<string?> ReadMessageAsync(Stream input, CancellationToken cancellationToken = default)
    {
        var header = new byte[4];
        var first = await input.ReadAsync(header.AsMemory(0, 1), cancellationToken);
        if (first == 0) return null; // End of stream

        await input.ReadExactlyAsync(header.AsMemory(1, 3), cancellationToken);

        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length <= 0 || length > MaxMessageBytes)
        {
            throw new InvalidDataException($"Message length ({length} bytes) is outside the allowed range (1 to {MaxMessageBytes} bytes).");
        }

        var payload = new byte[length];
        await input.ReadExactlyAsync(payload, cancellationToken);
        return Encoding.UTF8.GetString(payload);
    }

    public async Task WriteMessageAsync(Stream output, string json, CancellationToken cancellationToken = default)
    {
        var payload = Encoding.UTF8.GetBytes(json);
        if (payload.Length > MaxMessageBytes)
        {
            throw new InvalidDataException($"Outgoing payload ({payload.Length} bytes) exceeds 1 MB Native Messaging limit.");
        }

        var header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, payload.Length);

        await output.WriteAsync(header, cancellationToken);
        await output.WriteAsync(payload, cancellationToken);
        await output.FlushAsync(cancellationToken);
    }
}
