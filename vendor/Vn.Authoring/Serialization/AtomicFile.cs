using System.Text;

namespace Vn.Authoring.Serialization;

/// <summary>
/// <b>한 번에 바꿔 쓰기</b>(런타임 docs/PLAN_player.md §5.2) — 같은 폴더의 임시 파일에 다 쓴 뒤 이름을 바꿔 제자리에 놓는다.
/// 읽는 쪽(0.5초마다 <c>game/</c>을 훑는 플레이어)은 옛 파일이나 새 파일을 통째로 본다 — 쓰다 만 파일을 보지 않는다. 플레이어가 읽는
/// 자리(게임 폴더 · 요청 파일)에 쓸 때 쓴다 — 짝: ked-story-tools의 <c>AtomicFile</c>.
///
///   임시 파일의 이름은 <c>&lt;이름&gt;.tmp</c>다 — <c>.yarn</c> · <c>.json</c>으로 끝나면 플레이어가 그것까지 읽는다. 유니티도 <c>.tmp</c>는 들이지 않는다.
///   읽는 쪽이 그 파일을 열고 있는 순간에는 이름 바꾸기가 거절된다 — 잠깐 쉬고 다시 해 본다. 끝내 안 되면 임시 파일을 걷고
///   <see cref="IOException"/>을 던진다. 제자리의 파일은 그대로다.
/// </summary>
public static class AtomicFile
{
    /// <summary>임시 파일의 끝.</summary>
    public const string TempSuffix = ".tmp";

    // 이름 바꾸기가 거절되면 다시 해 보는 수와 그 사이의 쉼 — 모두 1초쯤. 읽는 쪽은 작은 파일을 잠깐 열 뿐이다.
    private const int Attempts = 40;
    private const int PauseMilliseconds = 25;

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>그 파일의 임시 파일 — 같은 폴더의 <c>&lt;이름&gt;.tmp</c>.</summary>
    public static string TempOf(string path) => path + TempSuffix;

    /// <summary>바이트를 그 파일에 한 번에 바꿔 쓴다.</summary>
    public static void WriteAllBytes(string path, byte[] bytes)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(bytes);

        // 앞선 쓰기가 죽어 남긴 임시 파일이 있어도 덮는다.
        string temp = TempOf(path);
        File.WriteAllBytes(temp, bytes);

        for (int attempt = 1; ; attempt++)
        {
            try
            {
                File.Move(temp, path, overwrite: true);
                return;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                if (attempt == Attempts)
                {
                    Remove(temp);
                    throw new IOException($"{path}: {exception.Message}", exception);
                }

                Thread.Sleep(PauseMilliseconds);
            }
        }
    }

    /// <summary>글을 그 파일에 한 번에 바꿔 쓴다 — UTF-8, BOM 없이.</summary>
    public static void WriteAllText(string path, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        WriteAllBytes(path, Utf8.GetBytes(text));
    }

    // 쓰지 못한 임시 파일을 걷는다 — 걷지 못해도 본래의 실패를 가리지 않는다.
    private static void Remove(string temp)
    {
        try
        {
            File.Delete(temp);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
        }
    }
}
