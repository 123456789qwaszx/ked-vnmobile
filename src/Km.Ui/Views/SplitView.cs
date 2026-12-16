using Avalonia.Controls;

namespace Km.Ui.Views;

/// <summary>
/// 넓은 화면(태블릿)의 두 기둥. 왼쪽은 고르는 목록(목차 · 줄 목록), 오른쪽은 고치는 화면이다 (화면 시안 Q1-00 4절 · Q1-01 3절).
/// 위 막대 · 아래 막대 · 뒤로 가기 · Player의 알림은 오른쪽(고치는 화면)의 것을 쓴다.
/// 폭이 줄면(Player와 화면을 나눴다) 프로젝트의 틀이 이 기둥을 걷고 오른쪽 화면 하나로 돌아간다.
/// </summary>
public sealed class SplitView : UserControl
{
    public const double SideWidth = 320;
    readonly ContentControl _primary = new();

    public Control Secondary { get; }
    public Control Primary => (Control)_primary.Content!;

    public SplitView(Control secondary, Control primary)
    {
        Secondary = secondary;
        _primary.Content = primary;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions($"{SideWidth},Auto,*") };
        grid.Children.Add(secondary);
        var rule = new Border { Width = 1, Background = Ui.Line };
        Grid.SetColumn(rule, 1); grid.Children.Add(rule);
        Grid.SetColumn(_primary, 2); grid.Children.Add(_primary);
        Content = grid;
    }

    public void SetPrimary(Control primary) => _primary.Content = primary;
}
