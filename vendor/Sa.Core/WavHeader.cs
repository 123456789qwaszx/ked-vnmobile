using System.Buffers.Binary;
using System.Globalization;

namespace Sa.Core;

/// <summary>WAV의 머리에서 읽은 것 — 소리를 풀지 않고 안다.</summary>
/// <param name="Format">형식 — 1 PCM · 3 부동소수(넓힌 형식이면 그 안의 형식).</param>
/// <param name="Frames">채널마다의 표본 수 — 길이 × 표본 빠르기.</param>
public sealed record WavInfo(int Format, int Bits, int Channels, int SampleRate, long Frames)
{
    /// <summary>길이(초).</summary>
    public double Seconds => SampleRate > 0 ? Frames / (double)SampleRate : 0;

    /// <summary>화면의 길이 — "2.4초" · "1분 03초".</summary>
    public string LengthText
    {
        get
        {
            if (Seconds < 60)
            {
                return Seconds.ToString("0.0", CultureInfo.InvariantCulture) + "초";
            }

            int whole = (int)Math.Round(Seconds);
            return $"{whole / 60}분 {whole % 60:00}초";
        }
    }

    /// <summary>화면의 형식 — "PCM 16비트 · 스테레오 · 44.1kHz".</summary>
    public string FormatText
    {
        get
        {
            string kind = Format == WavHeader.FormatFloat ? "부동소수" : "PCM";
            string channels = Channels switch { 1 => "모노", 2 => "스테레오", _ => $"{Channels}채널" };
            string rate = (SampleRate / 1000.0).ToString("0.###", CultureInfo.InvariantCulture) + "kHz";
            return $"{kind} {Bits}비트 · {channels} · {rate}";
        }
    }
}

/// <summary>
/// WAV의 머리를 읽는다 — 소리를 풀지 않는다(덩어리의 이름 · 길이와 형식 덩어리만 읽고, 소리 덩어리는 길이만 본다).
/// <see cref="PngHeader"/>처럼 소리마다 가볍게 부른다.
///
/// <b>받는 것은 플레이어와 같아야 한다</b> — 정본은 런타임 <c>Assets/Ked.Presentation/Stage/Audio/WavReader.cs</c>(docs/PLAN.md §9.1).
///   RIFF/WAVE · <c>fmt</c>와 <c>data</c> 덩어리가 있다 · 형식 1(PCM)이면 8 · 16 · 24 · 32비트, 형식 3(부동소수)이면 32비트 ·
///   넓힌 형식(<c>WAVE_FORMAT_EXTENSIBLE</c> · 0xFFFE)은 그 안의 형식으로 · 채널과 표본 빠르기가 0이 아니다 · 표본이 비지 않았다.
/// 못 읽는 까닭의 글도 그 파일의 글을 따른다 — 플레이어가 기록에 남기는 말과 툴의 점검이 같은 말을 한다.
/// </summary>
public static class WavHeader
{
    public const int FormatPcm = 1;
    public const int FormatFloat = 3;
    private const int FormatExtensible = 0xFFFE;

    /// <summary>플레이어가 읽는 WAV면 그 머리를 준다. 아니면 <c>false</c>와 까닭 — 던지지 않는다.</summary>
    public static bool TryRead(string file, out WavInfo? info, out string? problem)
    {
        try
        {
            using FileStream stream = File.OpenRead(file);
            return TryRead(stream, out info, out problem);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            info = null;
            problem = $"파일을 읽지 못했다 — {exception.Message}";
            return false;
        }
    }

    /// <summary>흐름(처음부터 끝까지 찾아갈 수 있는 것)에서 머리를 읽는다.</summary>
    public static bool TryRead(Stream stream, out WavInfo? info, out string? problem)
        => TryRead(stream, out info, out problem, out _, out _);

    internal static bool TryRead(Stream stream, out WavInfo? info, out string? problem, out long dataOffset, out int frameBytes)
    {
        dataOffset = frameBytes = 0;
        info = null;
        problem = null;

        long length = stream.Length;
        Span<byte> head = stackalloc byte[12];

        if (length < 12 || Read(stream, 0, head) < 12 || !head[..4].SequenceEqual("RIFF"u8) || !head.Slice(8, 4).SequenceEqual("WAVE"u8))
        {
            problem = "WAV(RIFF/WAVE)가 아니다";
            return false;
        }

        bool haveFormat = false;
        int format = 0, channels = 0, blockAlign = 0, bits = 0, sampleRate = 0;
        long dataLength = -1;

        Span<byte> chunk = stackalloc byte[8];
        Span<byte> body = stackalloc byte[40];

        // 덩어리(chunk)들 — 이름 4바이트 · 길이 4바이트 · 내용(길이가 홀수면 한 바이트를 채운다).
        long at = 12;

        while (at + 8 <= length)
        {
            Read(stream, at, chunk);
            uint size = BinaryPrimitives.ReadUInt32LittleEndian(chunk[4..]);
            long start = at + 8;
            long available = length - start;

            if (chunk[..4].SequenceEqual("fmt "u8))
            {
                if (size < 16 || available < 16)
                {
                    problem = "형식 덩어리(fmt)가 짧다";
                    return false;
                }

                int read = Read(stream, start, body[..(int)Math.Min(40, available)]);
                format = BinaryPrimitives.ReadUInt16LittleEndian(body);
                channels = BinaryPrimitives.ReadUInt16LittleEndian(body[2..]);
                sampleRate = BinaryPrimitives.ReadInt32LittleEndian(body[4..]);
                blockAlign = BinaryPrimitives.ReadUInt16LittleEndian(body[12..]);
                bits = BinaryPrimitives.ReadUInt16LittleEndian(body[14..]);

                // 넓힌 형식 — 진짜 형식은 하위 형식(GUID)의 앞 두 바이트다.
                if (format == FormatExtensible)
                {
                    if (size < 40 || read < 40)
                    {
                        problem = "넓힌 형식(WAVE_FORMAT_EXTENSIBLE)의 덩어리가 짧다";
                        return false;
                    }

                    format = BinaryPrimitives.ReadUInt16LittleEndian(body[24..]);
                }

                haveFormat = true;
            }
            else if (chunk[..4].SequenceEqual("data"u8))
            {
                // 길이를 적지 않고 쓰는 도구가 있다(0xFFFFFFFF) — 파일 끝까지로 본다.
                dataOffset = start;
                dataLength = Math.Min(size, available);
                break;
            }

            long next = start + size + (size & 1);

            if (next > length)
            {
                break;
            }

            at = next;
        }

        if (!haveFormat)
        {
            problem = "형식 덩어리(fmt)가 없다";
            return false;
        }

        if (dataLength < 0)
        {
            problem = "소리 덩어리(data)가 없다";
            return false;
        }

        if (channels == 0 || sampleRate <= 0)
        {
            problem = $"채널 {channels} · 표본 빠르기 {sampleRate} — 읽을 수 없다";
            return false;
        }

        bool supported = (format == FormatPcm && bits is 8 or 16 or 24 or 32) || (format == FormatFloat && bits == 32);

        if (!supported || bits % 8 != 0)
        {
            problem = $"받지 않는 형식이다(형식 {format} · {bits}비트) — PCM 8 · 16 · 24 · 32비트나 부동소수 32비트만 읽는다";
            return false;
        }

        // 한 표본 묶음(모든 채널)의 크기 — 적힌 값이 맞지 않으면 비트에서 센다.
        int bytesPerSample = bits / 8;
        frameBytes = blockAlign >= bytesPerSample * channels ? blockAlign : bytesPerSample * channels;
        long frames = dataLength / frameBytes;

        if (frames <= 0)
        {
            problem = "소리가 비었다(표본이 없다)";
            return false;
        }

        info = new WavInfo(format, bits, channels, sampleRate, frames);
        return true;
    }

    // 그 자리에서 칸만큼 읽는다 — 읽은 바이트 수(파일 끝이면 모자랄 수 있다). 모자란 칸은 0이다.
    private static int Read(Stream stream, long at, Span<byte> buffer)
    {
        buffer.Clear();
        stream.Position = at;
        return stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
    }
}
