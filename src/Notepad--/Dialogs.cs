using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using ICSharpCode.AvalonEdit;

namespace NotepadMM;

internal static class Prompt
{
    /// <summary>Asks for one line of text; null when the user gives up.</summary>
    public static string? Ask(Window owner, string title, string label, string initial = "")
    {
        var box = new TextBox { Text = initial, Margin = new Thickness(0, 6, 0, 12) };
        var ok = new Button { Content = "OK", IsDefault = true, Width = 80, Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = "Cancel", IsCancel = true, Width = 80 };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock { Text = label });
        panel.Children.Add(box);
        panel.Children.Add(buttons);
        var window = new Window
        {
            Owner = owner, Title = title, Content = panel, Width = 340, SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        ok.Click += (_, _) => window.DialogResult = true;
        window.Loaded += (_, _) => { box.Focus(); box.SelectAll(); };
        return window.ShowDialog() == true ? box.Text : null;
    }
}

/// <summary>Find and replace in the document in front; it stays open while the text is edited.</summary>
internal sealed class FindReplaceWindow : Window
{
    private readonly Func<TextEditor?> _editor;
    private readonly TextBox _find = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly TextBox _replace = new() { Margin = new Thickness(0, 2, 0, 8) };
    private readonly CheckBox _matchCase = new() { Content = "Match _case", Margin = new Thickness(0, 0, 0, 4) };
    private readonly CheckBox _wholeWord = new() { Content = "Whole _word", Margin = new Thickness(0, 0, 0, 4) };
    private readonly CheckBox _regex = new() { Content = "Regular e_xpression", Margin = new Thickness(0, 0, 0, 8) };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 18 };

    public FindReplaceWindow(Window owner, Func<TextEditor?> editor)
    {
        _editor = editor;
        Owner = owner;
        Title = "Replace";
        Width = 480;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var buttons = new StackPanel { Width = 110, Margin = new Thickness(12, 16, 0, 0) };
        buttons.Children.Add(Button("_Find next", FindNext, isDefault: true));
        buttons.Children.Add(Button("_Replace", ReplaceOne));
        buttons.Children.Add(Button("Replace _all", ReplaceAll));
        var close = Button("Close", Close);
        close.IsCancel = true;
        buttons.Children.Add(close);
        DockPanel.SetDock(buttons, Dock.Right);

        var fields = new StackPanel();
        fields.Children.Add(new TextBlock { Text = "Find what:" });
        fields.Children.Add(_find);
        fields.Children.Add(new TextBlock { Text = "Replace with:" });
        fields.Children.Add(_replace);
        fields.Children.Add(_matchCase);
        fields.Children.Add(_wholeWord);
        fields.Children.Add(_regex);
        fields.Children.Add(_status);

        var root = new DockPanel { Margin = new Thickness(12) };
        root.Children.Add(buttons);
        root.Children.Add(fields);
        Content = root;
    }

    private static Button Button(string text, Action action, bool isDefault = false)
    {
        var button = new Button { Content = text, IsDefault = isDefault, Margin = new Thickness(0, 0, 0, 6), Padding = new Thickness(0, 2, 0, 2) };
        button.Click += (_, _) => action();
        return button;
    }

    /// <summary>Puts the text to look for in the box and the cursor on it.</summary>
    public void Prepare(string text)
    {
        if (text.Length > 0) _find.Text = text;
        _status.Text = "";
        _find.Focus();
        _find.SelectAll();
    }

    private Regex? Pattern()
    {
        if (_find.Text.Length == 0) return null;
        string pattern = _regex.IsChecked == true ? _find.Text : Regex.Escape(_find.Text);
        if (_wholeWord.IsChecked == true) pattern = $@"\b(?:{pattern})\b";
        var options = RegexOptions.Multiline | (_matchCase.IsChecked == true ? RegexOptions.None : RegexOptions.IgnoreCase);
        try
        {
            return new Regex(pattern, options);
        }
        catch (ArgumentException e)
        {
            _status.Text = "The regular expression is not valid: " + e.Message;
            return null;
        }
    }

    private string Replacement(Match match) => _regex.IsChecked == true ? match.Result(_replace.Text) : _replace.Text;

    private void FindNext()
    {
        if (_editor() is not { } editor || Pattern() is not { } pattern) return;
        string text = editor.Text;
        int from = Math.Min(text.Length, editor.SelectionStart + editor.SelectionLength);
        Match match = pattern.Match(text, from);
        bool wrapped = false;
        if (!match.Success)
        {
            match = pattern.Match(text, 0);
            wrapped = true;
        }
        if (!match.Success)
        {
            _status.Text = $"\"{_find.Text}\" was not found.";
            return;
        }
        editor.Select(match.Index, match.Length);
        editor.ScrollTo(editor.Document.GetLineByOffset(match.Index).LineNumber, 0);
        editor.TextArea.Caret.BringCaretToView();
        _status.Text = wrapped ? "Reached the end, continued from the start." : "";
    }

    private void ReplaceOne()
    {
        if (_editor() is not { } editor || Pattern() is not { } pattern) return;
        Match match = pattern.Match(editor.Text, editor.SelectionStart);
        if (match.Success && match.Length > 0 && match.Index == editor.SelectionStart && match.Length == editor.SelectionLength)
        {
            string replacement = Replacement(match);
            editor.Document.Replace(match.Index, match.Length, replacement);
            editor.Select(match.Index + replacement.Length, 0);
        }
        FindNext();
    }

    private void ReplaceAll()
    {
        if (_editor() is not { } editor || Pattern() is not { } pattern) return;
        var matches = pattern.Matches(editor.Text).Where(m => m.Length > 0).ToList();
        using (editor.Document.RunUpdate()) // one step for Undo
            for (int i = matches.Count - 1; i >= 0; i--)
                editor.Document.Replace(matches[i].Index, matches[i].Length, Replacement(matches[i]));
        _status.Text = matches.Count == 1 ? "1 occurrence replaced." : $"{matches.Count} occurrences replaced.";
    }
}
