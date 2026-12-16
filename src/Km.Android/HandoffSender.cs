using Android.Content;
using AndroidX.Core.Content;
using Km.Ui.Handoff;
using Uri = Android.Net.Uri;

namespace Km.Android;

/// <summary>
/// P4 — 편집 앱이 Player 앱에 넘긴다. 묶은 작품은 FileProvider의 주소로, 「이 줄의 이 시각」은 Intent의 덧붙임으로 간다.
/// 폰에서는 Player를 위에 띄우고 닫힐 때 답을 받는다. 화면을 나눴을 때는 옆에 띄우고 답을 기다리지 않는다.
/// </summary>
public sealed class HandoffSender(MainActivity activity) : IHandoffSender
{
    const int RequestCode = 4104;
    TaskCompletionSource<Intent?>? _waiting;

    public async Task<HandoffOutcome> SendAsync(string targetPackage, string packedProject, HandoffRequest request, bool adjacent)
    {
        var file = new Java.IO.File(packedProject);
        Uri uri;
        try
        {
            uri = FileProvider.GetUriForFile(activity, activity.PackageName + ".handoff", file)!;
        }
        catch (Exception e)
        {
            return new HandoffOutcome(false, "넘길 파일의 주소를 만들지 못했다: " + e.Message, null, 0, file.Length());
        }

        var intent = new Intent(Handoff.Action);
        intent.SetPackage(targetPackage);
        intent.SetDataAndType(uri, "application/zip");
        intent.AddFlags(ActivityFlags.GrantReadUriPermission);
        intent.PutExtra(Handoff.RequestExtra, Handoff.ToJson(request));

        if (intent.ResolveActivity(activity.PackageManager!) is null)
            return new HandoffOutcome(false, $"받는 앱이 없다: {targetPackage}", null, 0, file.Length(), NoTarget: true);

        try
        {
            if (adjacent)
            {
                intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.LaunchAdjacent);
                activity.StartActivity(intent);
                return new HandoffOutcome(true, null, null, 0, file.Length());
            }
            _waiting = new TaskCompletionSource<Intent?>();
            activity.StartActivityForResult(intent, RequestCode);
            var data = await _waiting.Task;
            var reply = Handoff.ParseReply(data?.GetStringExtra(Handoff.ReplyExtra));
            return new HandoffOutcome(true, reply is null ? "받는 앱이 답 없이 닫혔다" : null, reply, 0, file.Length());
        }
        catch (Exception e)
        {
            return new HandoffOutcome(false, "넘기지 못했다: " + e.Message, null, 0, file.Length());
        }
    }

    public bool SplitScreen => activity.IsInMultiWindowMode;

    public void OnResult(int requestCode, Intent? data)
    {
        if (requestCode != RequestCode) return;
        var waiting = _waiting;
        _waiting = null;
        waiting?.TrySetResult(data);
    }
}
