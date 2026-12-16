using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Ked.Server.Client;
using Kl.Core;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 계정 — 서버의 주소, 로그인, 로그아웃 (PLATFORM S11). 로그인은 브라우저에서 외부 로그인으로 하고 앱으로 돌아온다.
/// 처음 들어오는 사람은 초대 코드와 표시 이름을 함께 적는다. 개발 서버에는 본인 확인이 없는 개발용 로그인이 있다.
/// </summary>
public sealed class AccountView : UserControl
{
    /// <summary>주소를 기기의 브라우저로 연다. 열었으면 true. 시험이 바꿔 끼운다.</summary>
    public static Func<Visual, string, Task<bool>> OpenBrowser { get; set; } =
        async (from, url) => TopLevel.GetTopLevel(from)?.Launcher is { } launcher && await launcher.LaunchUriAsync(new Uri(url));

    readonly ServerDesk _desk = ServerDesk.Current;
    readonly StackPanel _list = new() { Margin = new Thickness(14, 10), Spacing = 8 };
    readonly TextBox _server = Field("AccountServer", "서버의 주소 — https://…");
    readonly TextBox _invite = Field("AccountInvite", "초대 코드 (처음 들어올 때만)");
    readonly TextBox _name = Field("AccountName", "표시 이름 (처음 들어올 때만)");
    readonly TextBox _devSubject = Field("AccountDevSubject", "개발용 계정의 이름");
    string? _notice;
    bool _dev;
    bool _busy;

    internal string? NoticeText => _notice;
    internal Task Working { get; private set; } = Task.CompletedTask;

    public AccountView()
    {
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = new ScrollViewer { Content = _list } };
        Build();
    }

    static TextBox Field(string name, string hint) => new() { Name = name, PlaceholderText = hint, FontSize = 15 };

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _desk.Changed += Build;
        Build();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _desk.Changed -= Build;
        base.OnDetachedFromVisualTree(e);
    }

    void Build()
    {
        // 브라우저에서 돌아와 끝낸 로그인의 결과는 한 번 보이고 지운다.
        if (_desk.LastNotice is { } returned) (_notice, _desk.LastNotice) = (returned, null);
        _list.Children.Clear();
        if (_notice is not null)
            _list.Children.Add(new Border
            {
                Padding = new Thickness(10, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C"),
                Child = new TextBlock { Text = _notice, FontSize = 13, TextWrapping = TextWrapping.Wrap },
            });

        if (!_desk.HasServer)
        {
            _list.Children.Add(Ui.Bold("서버"));
            _list.Children.Add(Ui.Small("마켓과 등록은 KED 서버에 닿아야 한다. 서버를 세운 사람이 알려 준 주소를 적는다. 작품을 쓰고 연출을 고치는 일은 서버 없이 된다."));
            _list.Children.Add(_server);
            _list.Children.Add(Act("AccountSetServer", "이 서버를 쓴다", () =>
            {
                _notice = _desk.SetServer(_server.Text);
                if (_notice is not null) Build();
            }));
            return;
        }

        _list.Children.Add(Ui.Small("서버 — " + _desk.Account.ServerUrl));
        if (_desk.Account.ServerUrl!.StartsWith("http://", StringComparison.Ordinal))
            _list.Children.Add(Ui.Small("암호로 감싸지 않는 주소(http)다. 같은 무선망의 개발 서버에만 쓴다. 로그인 표가 그대로 오간다."));
        if (_desk.SignedIn)
        {
            _list.Children.Add(Ui.Bold(_desk.Account.DisplayName ?? "(이름 없음)"));
            if (_desk.Account.ExpiresAt is { } until) _list.Children.Add(Ui.Small($"이 기기의 로그인은 {until.ToLocalTime():yyyy-MM-dd}까지다. 끝나면 다시 로그인한다."));
            _list.Children.Add(Ui.Small("아래 메뉴의 「마켓」에서 둘러보고 받는다. 등록은 「보관함」에서 꾸러미를 눌러 한다."));
            _list.Children.Add(Act("AccountSignOut", "로그아웃", () => Run(async () => { await _desk.SignOutAsync(); return "로그아웃했다."; })));
            return;
        }

        _list.Children.Add(Ui.Bold("로그인"));
        _list.Children.Add(Ui.Small("브라우저가 열리고 Google 계정으로 본인을 확인한 뒤 이 앱으로 돌아온다. 처음 들어오는 사람은 초대 코드와 표시 이름을 먼저 적는다. 이미 계정이 있으면 비워 둔다."));
        _list.Children.Add(_invite);
        _list.Children.Add(_name);
        var login = Act("AccountLogin", "Google 계정으로 로그인", () => Run(LoginAsync));
        login.FontWeight = FontWeight.Bold;
        _list.Children.Add(login);
        if (_desk.Account.PendingLoginId is not null)
            _list.Children.Add(Ui.Small("브라우저에서 로그인을 마치면 이 화면으로 돌아온다. 돌아오지 않으면 다시 누른다."));

        _list.Children.Add(Act("AccountDevToggle", _dev ? "개발 서버용 로그인 접기" : "개발 서버용 로그인", () => { _dev = !_dev; Build(); }));
        if (_dev)
        {
            _list.Children.Add(Ui.Small("개발 서버가 켜 둔 때에만 된다. 본인 확인이 없다 — 적은 이름이 곧 계정이다. 초대 코드와 표시 이름은 위의 칸을 쓴다."));
            _list.Children.Add(_devSubject);
            _list.Children.Add(Act("AccountDevLogin", "개발용으로 로그인", () => Run(async () =>
            {
                if (string.IsNullOrWhiteSpace(_devSubject.Text)) return "개발용 계정의 이름을 적는다.";
                return await _desk.DevSignInAsync(_devSubject.Text, _name.Text, _invite.Text);
            })));
        }
        _list.Children.Add(Act("AccountChangeServer", "서버 바꾸기", () => { _notice = null; _desk.SetServer(null); }));
    }

    async Task<string?> LoginAsync()
    {
        if (!string.IsNullOrWhiteSpace(_invite.Text) && await _desk.CheckInviteAsync(_invite.Text) is { } refused) return refused;
        var (url, problem) = await _desk.StartLoginAsync(_invite.Text, _name.Text);
        if (url is null) return problem;
        return await OpenBrowser(this, url) ? null : "브라우저를 열지 못했다.";
    }

    Button Act(string name, string text, Action act)
    {
        var button = Ui.Tap(text);
        button.Name = name;
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.IsEnabled = !_busy;
        button.Click += (_, _) => act();
        return button;
    }

    void Run(Func<Task<string?>> work)
    {
        if (_busy) return;
        Working = RunAsync(work);
    }

    async Task RunAsync(Func<Task<string?>> work)
    {
        _busy = true;
        _notice = null;
        Build();
        try { _notice = await work(); }
        finally { _busy = false; Build(); }
    }
}

/// <summary>
/// 마켓 — 남이 등록한 원고와 재료를 둘러보고 받는다 (PLAN M6 · PLATFORM S11). 받으면 서버에 받은 기록이 남고 꾸러미가 보관함에 선다.
/// 창작자와 이용 조건은 받은 것에 붙어 다닌다. 등록은 보관함에서 한다.
/// </summary>
public sealed class MarketView : UserControl
{
    static readonly (string? Kind, string Text)[] Kinds =
        [(null, "전체"), ("stories", "원고"), ("portraits", "인물"), ("backgrounds", "배경"), ("audio", "소리"), ("cutin-panels", "컷인"), ("popups", "팝업"), ("emojis", "이모지"), ("motions", "모션")];

    readonly ServerDesk _desk = ServerDesk.Current;
    readonly LibraryDesk _library = new();
    readonly StackPanel _list = new();
    readonly TextBox _query = new() { Name = "MarketQuery", PlaceholderText = "제목이나 창작자", FontSize = 15 };
    readonly Button _find = Ui.Tap("찾기");
    readonly Grid _search = new() { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6, Margin = new Thickness(12, 10, 12, 4) };
    readonly List<ServerItem> _items = [];
    HashSet<string> _have = [];
    string? _kind;
    string? _next;
    string? _open;
    string? _notice;
    bool _busy;
    bool _loaded;

    internal IReadOnlyList<ServerItem> Items => _items;
    internal string? NoticeText => _notice;
    internal Task Working { get; private set; } = Task.CompletedTask;

    public MarketView()
    {
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = new ScrollViewer { Content = _list } };
        _query.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) Load(reset: true); };
        // 찾는 칸은 한 번 짓고 다시 그릴 때마다 그대로 쓴다 — 적던 글과 글쇠판이 남는다.
        _find.Name = "MarketSearch";
        _find.Click += (_, _) => Load(reset: true);
        _search.Children.Add(_query);
        Grid.SetColumn(_find, 1); _search.Children.Add(_find);
        Build();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_desk.SignedIn && !_loaded) Load(reset: true);
    }

    void Load(bool reset)
    {
        if (_busy) return;
        Working = LoadAsync(reset);
    }

    async Task LoadAsync(bool reset)
    {
        _busy = true;
        _notice = null;
        if (reset) { _items.Clear(); _next = null; _open = null; }
        Build();
        try
        {
            var page = await _desk.BrowseAsync(_query.Text, _kind, reset ? null : _next);
            _notice = page.Problem;
            if (page.Problem is null)
            {
                _items.AddRange(page.Items);
                _next = page.Next;
                _loaded = true;
            }
        }
        finally { _busy = false; Build(); }
    }

    async Task CollectAsync(ServerItem item)
    {
        _busy = true;
        _notice = "받는 중이다…";
        Build();
        try
        {
            var problem = await _desk.CollectAsync(item);
            _notice = problem is null ? $"「{item.Latest.Listing.Title}」을(를) 보관함에 받았다." : "받지 못했다. " + problem;
        }
        finally { _busy = false; Build(); }
    }

    void Build()
    {
        _list.Children.Clear();
        if (!_desk.SignedIn)
        {
            _list.Children.Add(Ui.Placeholder("마켓", _desk.HasServer
                ? "둘러보려면 먼저 아래 메뉴의 「계정」에서 로그인한다."
                : "남이 등록한 원고와 재료를 둘러보고 받는 곳이다. 먼저 아래 메뉴의 「계정」에서 서버의 주소를 적고 로그인한다."));
            if (_notice is not null) _list.Children.Add(Notice(_notice));
            return;
        }
        _have = [.. _library.Parts().Items.Select(p => p.Item.Id)];

        _find.IsEnabled = !_busy;
        _list.Children.Add(_search);

        var chips = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, Margin = new Thickness(12, 0) };
        foreach (var (kind, text) in Kinds)
        {
            var chip = Ui.Tap(text);
            chip.Name = "MarketKind-" + (kind ?? "all");
            chip.FontWeight = kind == _kind ? FontWeight.Bold : FontWeight.Normal;
            chip.Opacity = kind == _kind ? 1 : 0.7;
            chip.IsEnabled = !_busy;
            chip.Click += (_, _) => { _kind = kind; Load(reset: true); };
            chips.Children.Add(chip);
        }
        _list.Children.Add(new ScrollViewer { Content = chips, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Hidden, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        if (_notice is not null) _list.Children.Add(Notice(_notice));

        if (_items.Count == 0 && !_busy && _loaded)
            _list.Children.Add(Ui.Placeholder("등록된 것이 없다", "찾는 말이나 종류를 바꿔 본다. 내 것을 올리려면 「보관함」에서 꾸러미를 눌러 「마켓에 등록하기」를 한다."));
        foreach (var item in _items)
        {
            var listing = item.Latest.Listing;
            var row = Ui.Row(Ui.Bold(listing.Title), Ui.Small($"{ServerDesk.KindText(item.Kind)} · {listing.Creator}" + (_have.Contains(item.Latest.PackageId) ? " · 보관함에 있다" : "")));
            row.Name = "Market-" + item.ItemId;
            row.Click += (_, _) => { _open = _open == item.ItemId ? null : item.ItemId; Build(); };
            _list.Children.Add(row);
            if (_open == item.ItemId) _list.Children.Add(Detail(item));
        }
        if (_busy && _items.Count == 0) _list.Children.Add(Ui.Placeholder("읽는 중이다", "서버에 묻고 있다."));
        if (_next is not null)
        {
            var more = Ui.Tap("더 보기");
            more.Name = "MarketMore";
            more.Margin = new Thickness(12, 8);
            more.IsEnabled = !_busy;
            more.Click += (_, _) => Load(reset: false);
            _list.Children.Add(more);
        }
    }

    /// <summary>펴 둔 등록물. 이용 조건을 읽고 받는다.</summary>
    Control Detail(ServerItem item)
    {
        var latest = item.Latest;
        var panel = new StackPanel { Margin = new Thickness(14, 4, 14, 12), Spacing = 6 };
        panel.Children.Add(Ui.Small("이용 조건"));
        panel.Children.Add(new TextBlock { Text = latest.Listing.Terms, FontSize = 14, TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(Ui.Small($"등록한 사람 {item.Owner.DisplayName} · 버전 {latest.Number} · {LibraryDesk.SizeText(latest.Package.Size)} · {latest.CreatedAt.ToLocalTime():yyyy-MM-dd} · {latest.PackageId[..8]}"));
        string? why = _desk.IsMine(item) ? "내가 등록한 것이다."
            : _have.Contains(latest.PackageId) ? "보관함에 있다. 새 작품을 만들 때 고르거나 작품에 꺼낸다."
            : item.Kind == "players" ? "Player 템플릿은 PC의 런처에서 받는다."
            : null;
        if (why is not null) panel.Children.Add(Ui.Small(why));
        else
        {
            var collect = Ui.Tap("보관함에 받기");
            collect.Name = "MarketCollect";
            collect.FontWeight = FontWeight.Bold;
            collect.HorizontalAlignment = HorizontalAlignment.Stretch;
            collect.IsEnabled = !_busy;
            collect.Click += (_, _) => { if (!_busy) Working = CollectAsync(item); };
            panel.Children.Add(collect);
        }
        return new Border { BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Ui.Line, Child = panel };
    }

    static Border Notice(string text) => new()
    {
        Margin = new Thickness(12, 6), Padding = new Thickness(10, 6), BorderThickness = new Thickness(3, 0, 0, 0), BorderBrush = Brush.Parse("#B5431C"),
        Child = new TextBlock { Text = text, FontSize = 13, TextWrapping = TextWrapping.Wrap },
    };
}

/// <summary>
/// 마켓에 등록하기 — 보관함의 꾸러미 하나를 올린다. 제목 · 창작자 · 이용 조건을 적는다. 이 셋은 받는 사람의 보관함에 붙어 다닌다.
/// 같은 자리에 내가 등록한 것이 이미 있으면 다음 버전으로 더할 수 있다. 등록한 것은 덮이지 않는다 — 버전은 더할 뿐이다.
/// </summary>
public sealed class RegisterView : UserControl
{
    readonly ServerDesk _desk = ServerDesk.Current;
    readonly StudioPart _part;
    readonly TextBox _title = new() { Name = "RegisterTitle", PlaceholderText = "제목", FontSize = 15, MaxLength = 80 };
    readonly TextBox _creator = new() { Name = "RegisterCreator", PlaceholderText = "창작자", FontSize = 15, MaxLength = 60 };
    readonly TextBox _terms = new() { Name = "RegisterTerms", PlaceholderText = "이용 조건 — 예: 비상업 작품에 쓸 수 있다. 출처를 적는다.", FontSize = 15, MaxLength = 300, TextWrapping = TextWrapping.Wrap };
    readonly StackPanel _list = new() { Margin = new Thickness(14, 10), Spacing = 8 };
    string? _notice;
    string? _existing;
    bool _busy;

    internal string? NoticeText => _notice;
    internal bool Done { get; private set; }
    internal Task Working { get; private set; } = Task.CompletedTask;

    public RegisterView(MainView? main, StudioPart part)
    {
        _part = part;
        _title.Text = part.Item.Unit.Name;
        _creator.Text = _desk.Account.DisplayName;
        var back = Ui.Tap("←", "보관함으로");
        back.Click += (_, _) => main?.Back();
        var grid = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        grid.Children.Add(Ui.TopBar(back, Ui.Title("마켓에 등록하기", $"{part.Item.Unit.Kind} · {part.Item.Unit.Name}")));
        var scroll = new ScrollViewer { Content = _list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        Content = new InputPaneAwareDecorator { Behavior = InputPaneAwareBehavior.Resize, Child = grid };
        Build();
    }

    void Build()
    {
        _list.Children.Clear();
        _list.Children.Add(Ui.Small($"파일 {_part.Item.Count}개 · {LibraryDesk.SizeText(_part.Item.Bytes)} · {_part.Item.Id[..8]}"));
        if (Done)
        {
            _list.Children.Add(Ui.Bold(_notice ?? "등록했다."));
            _list.Children.Add(Ui.Small("마켓에서 보인다. 내용을 고쳐 다시 담은 꾸러미는 같은 자리의 다음 버전으로 등록한다."));
            return;
        }
        _list.Children.Add(Ui.Small("제목 · 창작자 · 이용 조건은 받는 사람의 보관함에 붙어 다닌다. 등록한 뒤에는 고치지 못하고, 다음 버전에서 새로 적는다."));
        _list.Children.Add(_title);
        _list.Children.Add(_creator);
        _list.Children.Add(_terms);
        if (_notice is not null)
            _list.Children.Add(new TextBlock { Text = _notice, Classes = { "small" }, Foreground = Brush.Parse("#B5431C"), TextWrapping = TextWrapping.Wrap });
        var send = Ui.Tap(_existing is null ? "등록한다" : "다음 버전으로 더한다");
        send.Name = _existing is null ? "RegisterSend" : "RegisterAddVersion";
        send.FontWeight = FontWeight.Bold;
        send.HorizontalAlignment = HorizontalAlignment.Stretch;
        send.IsEnabled = !_busy;
        send.Click += (_, _) => { if (!_busy) Working = SendAsync(); };
        _list.Children.Add(send);
    }

    async Task SendAsync()
    {
        _busy = true;
        _notice = "올리는 중이다…";
        Build();
        try
        {
            var listing = new Listing((_title.Text ?? "").Trim(), (_creator.Text ?? "").Trim(), (_terms.Text ?? "").Trim());
            var adding = _existing is not null;
            var (problem, existing) = await _desk.RegisterAsync(_part, listing, _existing);
            _existing = existing ?? (problem is null ? null : _existing);
            _notice = problem ?? (adding ? "다음 버전으로 더했다." : "등록했다.");
            Done = problem is null;
        }
        finally { _busy = false; Build(); }
    }
}
