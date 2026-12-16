using System.Buffers.Binary;

namespace Sa.Core;

/// <summary>원본에 쓰지 않고 지정한 구간만 PCM으로 읽는다. 프레임 끝의 패딩은 건너뛴다.</summary>
public sealed class WavPreview : IDisposable
{
    private readonly FileStream _stream;
    private readonly long _offset;
    private readonly int _stride;
    private readonly byte[] _buffer;
    public WavInfo Info { get; }

    public WavPreview(string file)
    {
        _stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        try
        {
            if (!WavHeader.TryRead(_stream, out var info, out var why, out _offset, out _stride))
                throw new InvalidDataException(why);
            Info = info!;
            _buffer = new byte[Math.Max(65536, _stride)];
        }
        catch { _stream.Dispose(); throw; }
    }

    public void Dispose() => _stream.Dispose();

    private float Sample(int index)
    {
        var bytes = _buffer.AsSpan(index);
        if (Info.Format == WavHeader.FormatFloat)
        {
            float f = BinaryPrimitives.ReadSingleLittleEndian(bytes);
            return float.IsFinite(f) ? Math.Clamp(f, -1, 1) : 0;
        }
        return Info.Bits switch
        {
            8 => (bytes[0] - 128) / 128f,
            16 => BinaryPrimitives.ReadInt16LittleEndian(bytes) / 32768f,
            24 => ((bytes[0] << 8) | (bytes[1] << 16) | (bytes[2] << 24)) / 2147483648f,
            _ => BinaryPrimitives.ReadInt32LittleEndian(bytes) / 2147483648f
        };
    }

    private int Fill(long start, long count)
    {
        int frames = (int)Math.Min(count, _buffer.Length / _stride);
        _stream.Position = _offset + start * _stride;
        _stream.ReadExactly(_buffer, 0, frames * _stride);
        return frames;
    }

    public float[] Peaks(CancellationToken token = default)
    {
        float[] peaks = new float[Math.Min(2048, Info.Frames)];
        int step = Info.Bits / 8;
        for (long pos = 0; pos < Info.Frames;)
        {
            token.ThrowIfCancellationRequested();
            int n = Fill(pos, Info.Frames - pos);
            for (int f = 0; f < n; f++)
            {
                int bin = (int)((pos + f) * peaks.Length / Info.Frames);
                for (int c = 0; c < Info.Channels; c++)
                    peaks[bin] = Math.Max(peaks[bin], Math.Abs(Sample(f * _stride + c * step)));
            }
            pos += n;
        }
        return peaks;
    }

    public short[] ReadPcm(long start, int frames, double volume)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfNegative(frames);
        int n = (int)Math.Clamp(Info.Frames - start, 0, frames);
        short[] pcm = new short[checked(n * Info.Channels)];
        int step = Info.Bits / 8, i = 0;
        double gain = 32768 * Math.Clamp(volume, 0, 1);
        for (int pos = 0; pos < n;)
        {
            int count = Fill(start + pos, n - pos);
            for (int f = 0; f < count; f++)
            for (int c = 0; c < Info.Channels; c++)
                pcm[i++] = (short)Math.Clamp(Sample(f * _stride + c * step) * gain, short.MinValue, short.MaxValue);
            pos += count;
        }
        return pcm;
    }
}
