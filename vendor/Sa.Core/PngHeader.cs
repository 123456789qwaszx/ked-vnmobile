using System.Buffers.Binary;

namespace Sa.Core;

/// <summary>
/// PNG의 머리에서 그림의 크기를 읽는다 — 그림을 풀지 않는다(파일의 첫 24바이트만 본다).
/// 재료를 훑을 때 그림마다 부른다. 큰 초상이 백 장이어도 가볍다.
/// </summary>
public static class PngHeader
{
    private static ReadOnlySpan<byte> Signature => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static ReadOnlySpan<byte> HeaderChunk => "IHDR"u8;

    /// <summary>PNG로 읽히면 크기를 준다. PNG가 아니거나 머리가 깨졌거나 읽지 못하면 <c>false</c> — 던지지 않는다.</summary>
    public static bool TryReadSize(string file, out int width, out int height)
    {
        width = 0;
        height = 0;

        try
        {
            Span<byte> head = stackalloc byte[24];
            using FileStream stream = File.OpenRead(file);

            if (stream.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length
                || !head[..8].SequenceEqual(Signature)
                || !head.Slice(12, 4).SequenceEqual(HeaderChunk))
            {
                return false;
            }

            uint w = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(16, 4));
            uint h = BinaryPrimitives.ReadUInt32BigEndian(head.Slice(20, 4));

            if (w == 0 || h == 0 || w > int.MaxValue || h > int.MaxValue)
            {
                return false;
            }

            width = (int)w;
            height = (int)h;
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
