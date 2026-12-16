using Android.App;
using Android.Content;
using Android.OS;

namespace Km.Android;

/// <summary>
/// 브라우저의 로그인에서 앱으로 돌아오는 문. 화면이 없다. 돌아온 주소를 본 화면(<see cref="MainActivity"/>)에 넘기고 바로 닫힌다.
/// 본 화면의 뜨는 방식을 바꾸지 않으려고 문을 따로 두었다 — 본 화면은 Player에 넘기고 답을 받는 길(P4)이 폰에서 확인된 그대로다.
/// 주소의 꼴은 <c>Km.Ui.Work.ServerDesk.Redirect</c>와 같아야 한다(앱 ID에 맞춘 앱 전용 주소 — DECISIONS D24).
/// </summary>
[Activity(Theme = "@android:style/Theme.NoDisplay", Exported = true, NoHistory = true, ExcludeFromRecents = true)]
[IntentFilter([Intent.ActionView], Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable], DataScheme = "app.ked.vnmobile.dev", DataHost = "auth")]
public class LoginReturnActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (Intent?.Data is { } uri)
        {
            // 떠 있는 본 화면을 앞으로 가져와 주소를 넘긴다. 그 사이에 앱이 꺼졌으면 새로 뜨면서 받는다.
            var open = new Intent(this, typeof(MainActivity));
            open.SetData(uri);
            open.AddFlags(ActivityFlags.NewTask | ActivityFlags.ClearTop | ActivityFlags.SingleTop);
            StartActivity(open);
        }
        Finish();
    }
}
