// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) 2026 RADIANFORGELABS / RFL Studios

using System.Buffers.Binary;
using RFL.DownloadSelector.Core.Services;

namespace RFL.DownloadSelector.Tests;

public class ProtocolTests
{
    private readonly NativeMessageProtocol _protocol = new();

    [Fact]
    public async Task WriteAndReadMessage_ValidJson_Succeeds()
    {
        using var stream = new MemoryStream();
        string originalJson = "{\"action\":\"detect\",\"version\":2}";

        await _protocol.WriteMessageAsync(stream, originalJson);

        stream.Position = 0;
        string? readJson = await _protocol.ReadMessageAsync(stream);

        Assert.Equal(originalJson, readJson);
    }

    [Fact]
    public async Task ReadMessage_StreamEnded_ReturnsNull()
    {
        using var stream = new MemoryStream();
        string? result = await _protocol.ReadMessageAsync(stream);
        Assert.Null(result);
    }

    [Fact]
    public async Task ReadMessage_ExceedsMaxLength_ThrowsInvalidDataException()
    {
        using var stream = new MemoryStream();
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, NativeMessageProtocol.MaxMessageBytes + 1);
        stream.Write(header);
        stream.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => _protocol.ReadMessageAsync(stream));
    }

    [Fact]
    public async Task ReadMessage_NegativeLength_ThrowsInvalidDataException()
    {
        using var stream = new MemoryStream();
        byte[] header = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(header, -5);
        stream.Write(header);
        stream.Position = 0;

        await Assert.ThrowsAsync<InvalidDataException>(() => _protocol.ReadMessageAsync(stream));
    }
}
