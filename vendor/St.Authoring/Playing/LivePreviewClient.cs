using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;

namespace St.Authoring.Playing;

/// <summary>Player가 처리를 마친 시각. Line이 없으면 바늘을 걷은 요청의 응답이다.</summary>
public sealed record PreviewReply(long Id, int Revision, string? Line, long AtUs, bool Partial, string? Error);

/// <summary>프로젝트 하나에 대한 연결. 전송 중인 것 하나와 아직 보내지 않은 최신 바늘만 남긴다.</summary>
public sealed class LivePreviewClient : IDisposable
{
    private sealed record Request(long Id, int Revision, string? Line, long AtUs);

    private readonly CancellationTokenSource _stop = new();
    private readonly Channel<Request> _queue = Channel.CreateBounded<Request>(new BoundedChannelOptions(1)
    {
        FullMode = BoundedChannelFullMode.DropOldest,
        SingleReader = true,
    });
    private long _latest;

    public event Action? Ready;
    public event Action<PreviewReply>? Replied;
    public long Latest => Interlocked.Read(ref _latest);

    public void Seek(string line, long atUs, int revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(line);
        ArgumentOutOfRangeException.ThrowIfNegative(atUs);
        Enqueue(line, atUs, revision);
    }

    public void Cancel(int revision) => Enqueue(null, 0, revision);

    private void Enqueue(string? line, long atUs, int revision)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(revision);
        _queue.Writer.TryWrite(new Request(Interlocked.Increment(ref _latest), revision, line, atUs));
    }

    public void Dispose()
    {
        _stop.Cancel();
        _queue.Writer.TryComplete();
    }

    internal static string DiscoveryFile(string project)
    {
        string path = Path.GetFullPath(project).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (OperatingSystem.IsWindows())
        {
            path = path.ToUpperInvariant();
        }

        string key = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(path)));
        string home = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        if (home.Length == 0)
        {
            throw new IOException("사용자별 데이터 폴더를 찾지 못했습니다.");
        }

        return Path.Combine(home, "Ked", "preview", key + ".json");
    }

    /// <summary>한 번만 실행한다. 연결과 응답은 작업 스레드에서 알리며 종료할 때 소켓도 닫는다.</summary>
    public async Task RunAsync(string project, TimeSpan startupWait)
    {
        CancellationToken stop = _stop.Token;
        try
        {
            using TcpClient client = await ConnectAsync(DiscoveryFile(project), startupWait, stop).ConfigureAwait(false);
            NetworkStream stream = client.GetStream();
            Ready?.Invoke();
            while (!stop.IsCancellationRequested)
            {
                Request? request = await NextAsync(stop).ConfigureAwait(false);
                using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(12));
                if (request is null)
                {
                    JsonElement pong = await ExchangeAsync(stream, new { type = "ping" }, timeout.Token).ConfigureAwait(false);
                    Require(pong.GetProperty("type").GetString() == "pong");
                    continue;
                }

                JsonElement reply = await ExchangeAsync(stream, new
                {
                    type = request.Line is null ? "cancel" : "seek",
                    id = request.Id, revision = request.Revision, line = request.Line, atUs = request.AtUs,
                }, timeout.Token).ConfigureAwait(false);

                string? kind = reply.GetProperty("type").GetString();
                Require(reply.GetProperty("id").GetInt64() == request.Id &&
                    reply.GetProperty("revision").GetInt32() == request.Revision &&
                    reply.GetProperty("line").GetString() == request.Line &&
                    reply.GetProperty("atUs").GetInt64() == request.AtUs &&
                    (kind == "error" || kind == (request.Line is null ? "cancelled" : "applied")));
                if (request.Id == Latest && !stop.IsCancellationRequested)
                {
                    string? error = kind == "error" ? reply.GetProperty("error").GetString() ?? "Player 오류" : null;
                    Replied?.Invoke(new PreviewReply(request.Id, request.Revision, request.Line, request.AtUs,
                        reply.GetProperty("partial").GetBoolean(), error));
                }
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        catch (OperationCanceledException ex)
        {
            throw new TimeoutException("Player가 응답하지 않습니다.", ex);
        }
    }

    private async Task<Request?> NextAsync(CancellationToken stop)
    {
        using CancellationTokenSource idle = CancellationTokenSource.CreateLinkedTokenSource(stop);
        idle.CancelAfter(TimeSpan.FromSeconds(3));
        try
        {
            if (await _queue.Reader.WaitToReadAsync(idle.Token).ConfigureAwait(false) && _queue.Reader.TryRead(out Request? item))
            {
                return item;
            }
        }
        catch (OperationCanceledException) when (!stop.IsCancellationRequested) { }
        stop.ThrowIfCancellationRequested();
        return null; // 오랫동안 움직이지 않아도 연결 상태를 확인한다.
    }

    private static async Task<TcpClient> ConnectAsync(string file, TimeSpan wait, CancellationToken stop)
    {
        using CancellationTokenSource startup = CancellationTokenSource.CreateLinkedTokenSource(stop);
        startup.CancelAfter(wait);
        CancellationToken token = startup.Token;
        try
        {
            while (true)
            {
                token.ThrowIfCancellationRequested();
                TcpClient client = new() { NoDelay = true };
                try
                {
                    JsonElement endpoint = JsonSerializer.Deserialize<JsonElement>(await File.ReadAllBytesAsync(file, token).ConfigureAwait(false));
                    string? secret = endpoint.GetProperty("token").GetString();
                    int port = endpoint.GetProperty("port").GetInt32();
                    Require(port is >= 1 and <= 65535 && Guid.TryParseExact(secret, "N", out _) && endpoint.GetProperty("v").GetInt32() == 1);
                    await client.ConnectAsync(IPAddress.Loopback, port, token).ConfigureAwait(false);
                    JsonElement ready = await ExchangeAsync(client.GetStream(), new { type = "hello", v = 1, token = secret }, token).ConfigureAwait(false);
                    Require(ready.GetProperty("type").GetString() == "ready" &&
                        ready.GetProperty("v").GetInt32() == 1 && ready.GetProperty("seek").GetBoolean());
                    return client;
                }
                catch (Exception ex) when (ex is IOException or SocketException)
                {
                    client.Dispose();
                    // 시작 중이거나 비정상 종료된 Player의 옛 주소가 남았다. 새 주소를 다시 읽는다.
                    await Task.Delay(120, token).ConfigureAwait(false);
                }
                catch
                {
                    client.Dispose();
                    throw;
                }
            }
        }
        catch (OperationCanceledException ex) when (!stop.IsCancellationRequested)
        {
            throw new TimeoutException("실시간 연결 실패 · 지원 버전의 Player인지, 다른 편집기가 연결 중인지 확인해 주세요.", ex);
        }
    }

    private static void Require(bool valid)
    {
        if (!valid)
        {
            throw new InvalidDataException("Player 응답이 실시간 미리 보기 규약과 일치하지 않습니다.");
        }
    }

    // 두 바이트 길이(상위부터) + UTF-8 JSON. 네트워크 읽기 경계와 패킷 경계는 다르다.
    private static async Task<JsonElement> ExchangeAsync(NetworkStream stream, object packet, CancellationToken token)
    {
        byte[] body = JsonSerializer.SerializeToUtf8Bytes(packet);
        Require(body.Length is > 0 and <= 4096);
        byte[] frame = new byte[2 + body.Length];
        BinaryPrimitives.WriteUInt16BigEndian(frame, (ushort)body.Length);
        body.CopyTo(frame, 2);
        await stream.WriteAsync(frame, token).ConfigureAwait(false);
        await stream.ReadExactlyAsync(frame.AsMemory(0, 2), token).ConfigureAwait(false);
        int size = BinaryPrimitives.ReadUInt16BigEndian(frame);
        Require(size is > 0 and <= 4096);
        byte[] data = new byte[size];
        await stream.ReadExactlyAsync(data, token).ConfigureAwait(false);
        return JsonSerializer.Deserialize<JsonElement>(data);
    }
}
