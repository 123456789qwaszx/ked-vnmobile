using Stopwatch = System.Diagnostics.Stopwatch;
using System.IO.Compression;
using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Km.Ui.Handoff;

namespace Km.PlayerStub;

/// <summary>
/// 받는 쪽 흉내. 넘겨받은 묶음을 제 저장 자리에 풀고, 요청의 줄을 게임 Yarn에서 찾아 글을 보이고, 닫을 때 답을 돌려준다.
/// 화면에 받은 것과 한 일을 그대로 적는다. 무대는 없다.
/// </summary>
[Activity(Label = "KED Player 흉내 (시험)", MainLauncher = true, Exported = true, ResizeableActivity = true,
    LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize)]
[IntentFilter([Handoff.Action], Categories = [Intent.CategoryDefault], DataMimeType = "application/zip")]
public class MainActivity : Activity
{
    TextView? _text;
    HandoffReply? _reply;
    static int _received;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        _text = new TextView(this) { TextSize = 14 };
        _text.SetPadding(32, 32, 32, 32);
        _text.SetTextIsSelectable(true);
        var button = new Button(this) { Text = "◀ 편집 앱으로 (답을 돌려준다)" };
        button.Click += (_, _) => FinishWithReply();
        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        column.SetFitsSystemWindows(true);
        var scroll = new ScrollView(this);
        scroll.AddView(_text);
        column.AddView(button, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        column.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f));
        SetContentView(column);
        Receive(Intent, fresh: savedInstanceState is null);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        Receive(intent, fresh: false);
    }

    // 기기의 뒤로 가기로 닫을 때도 답을 돌려준다.
    public override void OnBackPressed() => FinishWithReply();

    void FinishWithReply()
    {
        if (_reply is not null) SetResult(Result.Ok, new Intent().PutExtra(Handoff.ReplyExtra, Handoff.ToJson(_reply)));
        Finish();
    }

    void Receive(Intent? intent, bool fresh)
    {
        var sb = new StringBuilder();
        sb.AppendLine("KED Player 흉내 — 무대는 그리지 않는다");
        sb.AppendLine($"기기: {Build.Manufacturer} {Build.Model} · Android {Build.VERSION.Release}");
        sb.AppendLine($"이 프로세스가 받은 횟수: {(intent?.Action == Handoff.Action ? ++_received : _received)} · {(fresh ? "새로 켜짐" : "켜져 있던 화면이 받음")}");
        sb.AppendLine($"화면 분할: {(Build.VERSION.SdkInt >= BuildVersionCodes.N && IsInMultiWindowMode ? "예" : "아니오")}");
        sb.AppendLine();
        if (intent?.Action != Handoff.Action || intent.Data is null)
        {
            sb.AppendLine("편집 앱에서 넘겨받기를 기다린다.");
            sb.AppendLine("KED 모바일의 「P4 넘기기」에서 넘긴다.");
            _text!.Text = sb.ToString();
            return;
        }

        var request = Handoff.ParseRequest(intent.GetStringExtra(Handoff.RequestExtra));
        var reply = new HandoffReply { Revision = request?.Revision ?? 0, Line = request?.PreviewLine ?? request?.Line, AtUs = request?.AtUs };
        var watch = Stopwatch.StartNew();
        try
        {
            if (request is null) throw new InvalidDataException("요청이 없다 (ked.request)");
            sb.AppendLine("[요청]");
            sb.AppendLine(Handoff.ToJson(request));
            var root = Path.Combine(FilesDir!.AbsolutePath, "projects", Safe(request.Project));
            // 같은 지문의 묶음을 이미 풀어 두었으면 다시 풀지 않는다. 나눠 놓고 바늘을 따라올 때 빠르다.
            var mark = Path.Combine(root, ".pack");
            var same = request.Pack is { } pack && File.Exists(mark) && File.ReadAllText(mark) == pack;
            if (!same)
            {
                if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
                Directory.CreateDirectory(root);
                using (var input = ContentResolver!.OpenInputStream(intent.Data) ?? throw new IOException("넘겨받은 주소를 열지 못했다"))
                using (var zip = new ZipArchive(input, ZipArchiveMode.Read))
                {
                    zip.ExtractToDirectory(root, overwriteFiles: true);
                    reply.Files = zip.Entries.Count;
                }
                if (request.Pack is not null) File.WriteAllText(mark, request.Pack);
            }
            reply.Text = FindLine(root, request.Story, reply.Line);
            reply.Type = "applied";
            reply.Partial = reply.Text is null && reply.Line is not null;
            sb.AppendLine();
            sb.AppendLine("[한 일]");
            sb.AppendLine(same ? $"묶음이 앞의 것과 같다({request.Pack}). 다시 풀지 않았다." : $"푼 파일 {reply.Files}개 → {root}");
            sb.AppendLine(reply.Line is null ? "줄을 받지 않았다." : reply.Text is null ? $"줄 {reply.Line}을 게임 Yarn에서 찾지 못했다." : $"줄 {reply.Line}: 「{reply.Text}」");
            sb.AppendLine(request.AtUs is { } at ? $"이 시각에 멈춘 것으로 친다: {at / 1_000_000.0:0.00}s" : request.Line is not null ? "이 줄부터 일반 재생한 것으로 친다. 이어하기 저장이 바뀐다." : "");
        }
        catch (Exception e)
        {
            reply.Type = "error";
            reply.Error = e.GetType().Name + ": " + e.Message;
            sb.AppendLine("[실패] " + reply.Error);
        }
        reply.Ms = watch.ElapsedMilliseconds;
        sb.AppendLine();
        sb.AppendLine("[돌려줄 답]");
        sb.AppendLine(Handoff.ToJson(reply));
        _reply = reply;
        _text!.Text = sb.ToString();
    }

    static string Safe(string name) => string.Concat((name.Length > 0 ? name : "project").Where(c => char.IsLetterOrDigit(c) || c is '-' or '_'));

    /// <summary>게임 Yarn에서 <c>#line:&lt;id&gt;</c>가 붙은 줄의 글. Player가 읽는 완성본에 그 줄이 들어왔는지 본다.</summary>
    static string? FindLine(string root, string? story, string? line)
    {
        if (line is null) return null;
        var id = line.StartsWith("line:") ? line : "line:" + line;
        var dir = Path.Combine(root, "game", "story", story ?? "");
        if (!Directory.Exists(dir)) return null;
        foreach (var file in Directory.EnumerateFiles(dir, "*.yarn", SearchOption.AllDirectories))
            foreach (var text in File.ReadLines(file))
                if (text.Contains("#" + id + " ") || text.EndsWith("#" + id)) return text.Trim();
        return null;
    }
}
