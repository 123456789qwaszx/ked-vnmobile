using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Km.Ui.Work;

namespace Km.Ui.Views;

/// <summary>
/// 커맨드의 칸을 채우는 틀. 칸마다 글 칸 하나와, 고를 것이 있으면 그 아래에 후보를 단다.
/// 후보는 그 대본에 이미 쓰인 값과 프로젝트의 그림 이름이다. 후보에 없는 값도 적을 수 있다 — 값의 뜻은 Player가 안다.
/// </summary>
sealed class ArgForm : StackPanel
{
    const int MaxCandidates = 14;
    readonly List<(ArgField Field, TextBox Box)> _rows = [];

    public ArgForm(IReadOnlyList<ArgField> fields, IReadOnlyList<string?> initial)
    {
        Spacing = 12;
        for (var i = 0; i < fields.Count; i++)
        {
            var field = fields[i];
            var hint = !field.Optional ? "꼭 적는다"
                : field.Flag ? "켤 때만 적는다"
                : string.IsNullOrEmpty(field.Default) ? "비워도 된다" : $"비우면 {field.Default}";
            var head = new TextBlock { TextWrapping = TextWrapping.Wrap };
            head.Inlines!.Add(new Avalonia.Controls.Documents.Run(field.Label) { FontWeight = FontWeight.Bold });
            head.Inlines.Add(new Avalonia.Controls.Documents.Run("  " + hint + (field.Min is { } min && field.Max is { } max ? $" · {min:0.##}~{max:0.##}" : "")) { FontSize = 12 });

            var box = new TextBox { Text = i < initial.Count ? initial[i] ?? "" : "", PlaceholderText = field.Default ?? "", FontSize = 16, Name = "Arg-" + field.Name };
            var block = new StackPanel { Spacing = 4 };
            block.Children.Add(head);
            block.Children.Add(box);
            if (!string.IsNullOrEmpty(field.Note)) block.Children.Add(Ui.Small(field.Note));

            var options = field.Choices.Count > 0 ? field.Choices : [.. field.Candidates.Take(MaxCandidates)];
            if (options.Count > 0)
            {
                var wrap = new WrapPanel();
                foreach (var option in options)
                {
                    var chip = new Button { Content = option, Focusable = false, Padding = new Thickness(10, 6), MinHeight = 36, Margin = new Thickness(0, 0, 6, 6), FontSize = 13 };
                    chip.Click += (_, _) => box.Text = box.Text == option && field.Optional ? "" : option;
                    wrap.Children.Add(chip);
                }
                block.Children.Add(wrap);
            }
            Children.Add(block);
            _rows.Add((field, box));
        }
    }

    public IReadOnlyList<ArgField> Fields => [.. _rows.Select(r => r.Field)];

    /// <summary>칸마다 적은 글. 비운 칸은 null이다.</summary>
    public IReadOnlyList<string?> Values => [.. _rows.Select(r => string.IsNullOrWhiteSpace(r.Box.Text) ? null : r.Box.Text!.Trim())];

    internal void Set(string name, string? value) => _rows.First(r => r.Field.Name == name).Box.Text = value ?? "";
}
