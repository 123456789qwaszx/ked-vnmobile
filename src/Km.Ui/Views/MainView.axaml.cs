using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Km.Ui.Views;

/// <summary>화면을 하나씩 갈아 끼우는 틀. 기기의 뒤로 가기는 한 단계씩 올라간다.</summary>
public partial class MainView : UserControl
{
    readonly Stack<Control> _back = new();
    TopLevel? _top;

    public MainView()
    {
        InitializeComponent();
        Host.Content = new ProjectListView(this);
    }

    public Control? Current => Host.Content as Control;

    public void Go(Control next)
    {
        if (Host.Content is Control now) _back.Push(now);
        Host.Content = next;
    }

    /// <summary>지금의 화면을 다른 것으로 바꾼다. 뒤로 갈 곳은 그대로다.</summary>
    public void Replace(Control next)
    {
        (Host.Content as ILeave)?.OnLeave();
        Host.Content = next;
    }

    /// <summary>한 단계 위로. 더 올라갈 곳이 없으면 false.</summary>
    public bool Back()
    {
        if (Host.Content is IBackAware aware && aware.HandleBack()) return true;
        if (_back.Count == 0) return false;
        (Host.Content as ILeave)?.OnLeave();
        Host.Content = _back.Pop();
        return true;
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _top = TopLevel.GetTopLevel(this);
        if (_top is not null) _top.BackRequested += OnBackRequested;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_top is not null) _top.BackRequested -= OnBackRequested;
        _top = null;
        base.OnDetachedFromVisualTree(e);
    }

    void OnBackRequested(object? sender, RoutedEventArgs e)
    {
        if (Back()) e.Handled = true;
    }
}

/// <summary>화면이 스스로 닫을 것(열린 창, 키보드)이 있으면 먼저 닫는다.</summary>
public interface IBackAware
{
    bool HandleBack();
}

/// <summary>화면을 떠날 때 할 일(저장)이 있으면 한다.</summary>
public interface ILeave
{
    void OnLeave();
}
