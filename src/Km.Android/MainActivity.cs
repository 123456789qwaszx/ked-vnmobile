using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Avalonia.Android;
using Avalonia.Threading;
using Km.Ui.Handoff;
using Km.Ui.Work;

namespace Km.Android;

[Activity(
    Label = "KED 모바일 (시험)",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Keyboard | ConfigChanges.KeyboardHidden)]
public class MainActivity : AvaloniaMainActivity
{
    HandoffSender? _handoff;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        _handoff = new HandoffSender(this);
        Handoff.Sender = _handoff;
        base.OnCreate(savedInstanceState);
        // 브라우저에 나가 있는 동안 앱이 꺼졌다가 로그인에서 돌아오며 새로 뜬 때. 되살아난 때(savedInstanceState)는 이미 받은 것이다.
        if (savedInstanceState is null) TakeLoginReturn(Intent);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        TakeLoginReturn(intent);
    }

    /// <summary>브라우저의 로그인에서 돌아온 주소면 로그인을 끝낸다 (<see cref="LoginReturnActivity"/>가 넘긴다).</summary>
    static void TakeLoginReturn(Intent? intent)
    {
        if (intent?.DataString is not { } uri || !ServerDesk.IsLoginReturn(uri)) return;
        Dispatcher.UIThread.Post(() => _ = ServerDesk.Current.FinishLoginAsync(uri));
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        _handoff?.OnResult(requestCode, data);
    }
}
