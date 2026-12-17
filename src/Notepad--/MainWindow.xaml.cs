using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Xml;
using System.Xml.Linq;
using AvalonDock.Layout;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Search;
using Microsoft.Win32;

namespace NotepadMM;

/// <summary>One open document: its tab, its editor and what is known about the file behind it.</summary>
internal sealed class EditorTab
{
    public required LayoutDocument Doc;
    public required TextEditor Editor;
    public required SearchPanel Search;
    public required string Name;          // the file name, or "new 1" until it is saved
    public string? FilePath;
    public FileEncoding Encoding = FileEncoding.Utf8;
    public bool EncodingChanged;          // the text is the same but the file on disk is not
    public FoldingManager? Folding;
    public XmlFoldingStrategy? XmlFolding; // null: fold on braces

    public bool Modified => EncodingChanged || !Editor.Document.UndoStack.IsOriginalFile;
}

public partial class MainWindow : Window
{
    private const double DefaultFontSize = 13.5;
    private const int MaxFoldingLength = 4_000_000; // above this the folding is not worth the wait

    private readonly Settings _settings = Settings.Load();
    private readonly bool _saveSettings;
    private readonly bool _selfTest;
    private readonly List<EditorTab> _tabs = [];
    private readonly DispatcherTimer _foldTimer = new() { Interval = TimeSpan.FromMilliseconds(600) };
    private EditorTab? _current; // the last document used: menus, toolbar and shortcuts work on it, also when its window is floating
    private FindReplaceWindow? _replace;
    private int _untitled;
    private bool _closing;

    public MainWindow(bool saveSettings = true, bool selfTest = false)
    {
        _saveSettings = saveSettings;
        _selfTest = selfTest;
        InitializeComponent();
        Docking.Theme = new AvalonDock.Themes.Vs2013LightTheme();
        Docking.ActiveContentChanged += (_, _) =>
        {
            if (Docking.Layout.ActiveContent is not LayoutDocument document) return;
            var tab = _tabs.FirstOrDefault(t => t.Doc == document);
            if (tab == null || tab == _current) return;
            _current = tab;
            Refresh();
        };
        _foldTimer.Tick += (_, _) =>
        {
            _foldTimer.Stop();
            if (_current != null) UpdateFolding(_current);
        };

        Width = Math.Max(MinWidth, _settings.Width);
        Height = Math.Max(MinHeight, _settings.Height);
        if (_settings.Maximized) WindowState = WindowState.Maximized;
        WordWrapMenu.IsChecked = _settings.WordWrap;
        LineNumbersMenu.IsChecked = _settings.LineNumbers;
        WhitespaceMenu.IsChecked = _settings.ShowWhitespace;
        EndOfLineMenu.IsChecked = _settings.ShowEndOfLine;

        LanguageMenu.Items.Add(LanguageItem("Plain text", null));
        LanguageMenu.Items.Add(new Separator());
        foreach (var definition in Languages.All) LanguageMenu.Items.Add(LanguageItem(definition.Name, definition));
        FillRecent();

        PreviewKeyDown += OnKey;
        PreviewDragOver += (_, e) =>
        {
            if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
        };
        PreviewDrop += (_, e) =>
        {
            if (e.Data.GetData(DataFormats.FileDrop) is not string[] files) return;
            foreach (string file in files) Open(file);
            e.Handled = true;
        };
        Closing += OnWindowClosing;
    }

    private MenuItem LanguageItem(string text, IHighlightingDefinition? definition)
    {
        var item = new MenuItem { Header = text.Replace("_", "__"), Tag = definition, IsCheckable = true };
        item.Click += (_, _) =>
        {
            if (_current != null) SetLanguage(_current, definition);
            Refresh();
        };
        return item;
    }

    /// <summary>Opens the documents of the last session and the files asked for; an empty document when there is none.</summary>
    public void Start(IEnumerable<string> files, bool restoreSession)
    {
        if (restoreSession)
            foreach (string file in _settings.Session.Where(File.Exists)) Open(file);
        foreach (string file in files) Open(Path.GetFullPath(file));
        if (_tabs.Count == 0) NewTab();
    }

    // ---------------------------------------------------------------- documents

    private EditorTab NewTab(string? path = null, string text = "", FileEncoding encoding = FileEncoding.Utf8)
    {
        var editor = new TextEditor
        {
            FontFamily = new FontFamily("Consolas"),
            FontSize = _settings.FontSize,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        editor.Options.HighlightCurrentLine = true;
        editor.Options.EnableRectangularSelection = true; // Alt + drag, as in Notepad++
        ApplyViewOptions(editor);
        editor.Text = text;
        editor.Document.UndoStack.MarkAsOriginalFile();
        editor.ContextMenu = EditorMenu();

        var tab = new EditorTab
        {
            Doc = new LayoutDocument { Content = editor },
            Editor = editor,
            Search = SearchPanel.Install(editor),
            Name = path == null ? $"new {++_untitled}" : Path.GetFileName(path),
            FilePath = path,
            Encoding = encoding
        };
        _tabs.Add(tab);
        SetLanguage(tab, path == null ? null : Languages.ForFile(path));
        SetTitle(tab);

        editor.TextArea.Caret.PositionChanged += (_, _) => { if (tab == _current) UpdatePosition(); };
        editor.TextArea.SelectionChanged += (_, _) => { if (tab == _current) UpdatePosition(); };
        editor.Document.UndoStack.PropertyChanged += (_, e) => { if (e.PropertyName == "IsOriginalFile") SetTitle(tab); };
        editor.TextChanged += (_, _) =>
        {
            if (tab != _current) return;
            UpdatePosition();
            _foldTimer.Stop();
            _foldTimer.Start();
        };
        editor.PreviewKeyDown += OnKey; // a floating document is outside this window and its keys do not pass from here
        editor.PreviewMouseWheel += (_, e) =>
        {
            if (Keyboard.Modifiers != ModifierKeys.Control) return;
            Zoom(_settings.FontSize + (e.Delta > 0 ? 1 : -1));
            e.Handled = true;
        };
        tab.Doc.Closing += (_, e) => { if (!_closing && !ConfirmClose(tab)) e.Cancel = true; };
        tab.Doc.Closed += (_, _) =>
        {
            _tabs.Remove(tab);
            if (_current == tab) _current = null;
            if (!_closing && _tabs.Count == 0) NewTab();
        };

        var pane = _current?.Doc.Parent as LayoutDocumentPane ?? Docking.Layout.Descendents().OfType<LayoutDocumentPane>().FirstOrDefault();
        if (pane == null)
        {
            pane = new LayoutDocumentPane();
            Docking.Layout.RootPanel.Children.Add(pane);
        }
        pane.Children.Add(tab.Doc);
        Activate(tab);
        return tab;
    }

    private ContextMenu EditorMenu()
    {
        var menu = new ContextMenu();
        void Add(string text, RoutedEventHandler click)
        {
            var item = new MenuItem { Header = text };
            item.Click += click;
            menu.Items.Add(item);
        }
        Add("Cu_t", OnCut);
        Add("_Copy", OnCopy);
        Add("_Paste", OnPaste);
        Add("Select _all", OnSelectAll);
        menu.Items.Add(new Separator());
        Add("Comment / unco_mment", OnToggleComment);
        Add("UPPER_CASE", OnUpperCase);
        Add("_lowercase", OnLowerCase);
        return menu;
    }

    private void Activate(EditorTab tab)
    {
        _current = tab;
        tab.Doc.IsActive = true;
        Refresh();
        Dispatcher.BeginInvoke(() => tab.Editor.Focus(), DispatcherPriority.Input);
    }

    private void SetTitle(EditorTab tab)
    {
        tab.Doc.Title = tab.Modified ? tab.Name + " *" : tab.Name;
        tab.Doc.ToolTip = tab.FilePath ?? tab.Name;
        if (tab == _current) Title = $"{(tab.Modified ? "*" : "")}{tab.FilePath ?? tab.Name} - Notepad--";
    }

    private static bool IsPristine(EditorTab tab) => tab.FilePath == null && !tab.Modified && tab.Editor.Document.TextLength == 0;

    private void Open(string path)
    {
        var open = _tabs.FirstOrDefault(t => string.Equals(t.FilePath, path, StringComparison.OrdinalIgnoreCase));
        if (open != null)
        {
            Activate(open);
            return;
        }
        string text;
        FileEncoding encoding;
        try
        {
            (text, encoding) = TextFile.Read(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Cannot open \"{path}\".\n\n{e.Message}", "Notepad--", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        // As in Notepad++: the empty document the program starts with gives its place to the first file opened.
        var pristine = _tabs.Count == 1 && IsPristine(_tabs[0]) ? _tabs[0] : null;
        NewTab(path, text, encoding);
        pristine?.Doc.Close();
        _settings.AddRecent(path);
        FillRecent();
    }

    private bool Save(EditorTab tab)
    {
        if (tab.FilePath == null) return SaveAs(tab);
        try
        {
            TextFile.Write(tab.FilePath, tab.Editor.Text, tab.Encoding);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"Cannot save \"{tab.FilePath}\".\n\n{e.Message}", "Notepad--", MessageBoxButton.OK, MessageBoxImage.Warning);
            return false;
        }
        tab.EncodingChanged = false;
        tab.Editor.Document.UndoStack.MarkAsOriginalFile();
        SetTitle(tab);
        return true;
    }

    private bool SaveAs(EditorTab tab)
    {
        var (extension, filterIndex) = Languages.SaveAs(tab.Editor.SyntaxHighlighting?.Name);
        var dialog = new SaveFileDialog { Filter = Languages.Filter, FileName = tab.FilePath ?? tab.Name };
        if (tab.FilePath == null && extension.Length > 0)
        {
            dialog.FilterIndex = filterIndex;
            dialog.DefaultExt = extension;
            dialog.AddExtension = true;
        }
        if (dialog.ShowDialog(this) != true) return false;

        string? before = tab.FilePath;
        tab.FilePath = dialog.FileName;
        if (!Save(tab))
        {
            tab.FilePath = before;
            return false;
        }
        tab.Name = Path.GetFileName(dialog.FileName);
        if (Languages.ForFile(dialog.FileName) is { } language && language != tab.Editor.SyntaxHighlighting) SetLanguage(tab, language);
        _settings.AddRecent(dialog.FileName);
        FillRecent();
        SetTitle(tab);
        if (tab == _current) Refresh();
        return true;
    }

    /// <summary>False when the user decides to keep the document open.</summary>
    private bool ConfirmClose(EditorTab tab)
    {
        if (!tab.Modified) return true;
        tab.Doc.IsActive = true;
        var answer = MessageBox.Show(this, $"Save the changes to \"{tab.Name}\"?", "Notepad--", MessageBoxButton.YesNoCancel, MessageBoxImage.Question);
        return answer switch
        {
            MessageBoxResult.Yes => Save(tab),
            MessageBoxResult.No => true,
            _ => false
        };
    }

    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        foreach (var tab in _tabs.ToList())
            if (!_selfTest && !ConfirmClose(tab)) // the self test closes without asking
            {
                e.Cancel = true;
                return;
            }
        _closing = true;
        if (!_saveSettings) return;
        _settings.Session = _tabs.Where(t => t.FilePath != null).Select(t => t.FilePath!).ToList();
        _settings.Maximized = WindowState == WindowState.Maximized;
        if (WindowState == WindowState.Normal)
        {
            _settings.Width = Width;
            _settings.Height = Height;
        }
        _settings.Save();
    }

    private void FillRecent()
    {
        RecentMenu.Items.Clear();
        foreach (string path in _settings.Recent)
        {
            var item = new MenuItem { Header = path.Replace("_", "__") };
            item.Click += (_, _) => Open(path);
            RecentMenu.Items.Add(item);
        }
        RecentMenu.IsEnabled = RecentMenu.Items.Count > 0;
    }

    // ---------------------------------------------------------------- language and folding

    private void SetLanguage(EditorTab tab, IHighlightingDefinition? definition)
    {
        tab.Editor.SyntaxHighlighting = definition;
        if (tab.Folding != null)
        {
            FoldingManager.Uninstall(tab.Folding);
            tab.Folding = null;
        }
        var kind = Languages.Folding(definition?.Name);
        if (kind == FoldingKind.None) return;
        tab.Folding = FoldingManager.Install(tab.Editor.TextArea);
        tab.XmlFolding = kind == FoldingKind.Xml ? new XmlFoldingStrategy() : null;
        UpdateFolding(tab);
    }

    private static void UpdateFolding(EditorTab tab)
    {
        if (tab.Folding == null || tab.Editor.Document.TextLength > MaxFoldingLength) return;
        if (tab.XmlFolding != null) tab.XmlFolding.UpdateFoldings(tab.Folding, tab.Editor.Document);
        else BraceFolding.Update(tab.Folding, tab.Editor.Document);
    }

    // ---------------------------------------------------------------- status bar and menus

    /// <summary>Everything that depends on the document in front.</summary>
    private void Refresh()
    {
        if (_current is not { } tab)
        {
            Title = "Notepad--";
            return;
        }
        SetTitle(tab);
        var language = tab.Editor.SyntaxHighlighting;
        LanguageText.Text = language?.Name ?? "Plain text";
        foreach (var item in LanguageMenu.Items.OfType<MenuItem>()) item.IsChecked = ReferenceEquals(item.Tag, language);
        EncodingText.Text = TextFile.Label(tab.Encoding);
        foreach (var item in EncodingMenu.Items.OfType<MenuItem>()) item.IsChecked = (string)item.Tag == tab.Encoding.ToString();
        UpdatePosition();
    }

    private void UpdatePosition()
    {
        if (_current is not { } tab) return;
        var document = tab.Editor.Document;
        var caret = tab.Editor.TextArea.Caret;
        LengthText.Text = $"length: {document.TextLength:N0}    lines: {document.LineCount:N0}";
        PositionText.Text = $"Ln: {caret.Line:N0}    Col: {caret.Column:N0}    Sel: {tab.Editor.SelectionLength:N0}";
        EolText.Text = LineEnding(document) switch { "\n" => "Unix (LF)", "\r" => "Mac (CR)", _ => "Windows (CR LF)" };
    }

    /// <summary>The line ending of the first line: the one the document is taken to use.</summary>
    private static string LineEnding(TextDocument document)
    {
        var first = document.GetLineByNumber(1);
        return first.DelimiterLength switch
        {
            2 => "\r\n",
            1 => document.GetCharAt(first.EndOffset) == '\n' ? "\n" : "\r",
            _ => Environment.NewLine
        };
    }

    private void ApplyViewOptions(TextEditor editor)
    {
        editor.WordWrap = _settings.WordWrap;
        editor.ShowLineNumbers = _settings.LineNumbers;
        editor.Options.ShowSpaces = _settings.ShowWhitespace;
        editor.Options.ShowTabs = _settings.ShowWhitespace;
        editor.Options.ShowEndOfLine = _settings.ShowEndOfLine;
    }

    private void Zoom(double fontSize)
    {
        _settings.FontSize = Math.Clamp(fontSize, 6, 60);
        foreach (var tab in _tabs) tab.Editor.FontSize = _settings.FontSize;
    }

    // ---------------------------------------------------------------- keyboard

    private void OnKey(object sender, KeyEventArgs e)
    {
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        bool handled = true;
        switch (Keyboard.Modifiers)
        {
            case ModifierKeys.Control:
                switch (key)
                {
                    case Key.N: NewTab(); break;
                    case Key.O: OnOpen(this, e); break;
                    case Key.S: OnSave(this, e); break;
                    case Key.W or Key.F4: OnClose(this, e); break;
                    case Key.H: OnReplace(this, e); break;
                    case Key.G: OnGoToLine(this, e); break;
                    case Key.D: OnDuplicateLine(this, e); break;
                    case Key.Q: OnToggleComment(this, e); break;
                    case Key.U: ChangeCase(upper: false); break;
                    case Key.OemPlus or Key.Add: Zoom(_settings.FontSize + 1); break;
                    case Key.OemMinus or Key.Subtract: Zoom(_settings.FontSize - 1); break;
                    case Key.D0 or Key.NumPad0: Zoom(DefaultFontSize); break;
                    default: handled = false; break;
                }
                break;
            case ModifierKeys.Control | ModifierKeys.Shift:
                switch (key)
                {
                    case Key.S: OnSaveAll(this, e); break;
                    case Key.U: ChangeCase(upper: true); break;
                    case Key.J: FormatJson(indented: true); break;
                    default: handled = false; break;
                }
                break;
            case ModifierKeys.Control | ModifierKeys.Alt:
                if (key == Key.S) OnSaveAs(this, e);
                else handled = false;
                break;
            default:
                handled = false;
                break;
        }
        if (handled) e.Handled = true;
    }

    // ---------------------------------------------------------------- File

    private void OnNew(object sender, RoutedEventArgs e) => NewTab();

    private void OnOpen(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Filter = Languages.Filter, Multiselect = true };
        if (_current?.FilePath is { } path) dialog.InitialDirectory = Path.GetDirectoryName(path);
        if (dialog.ShowDialog(this) != true) return;
        foreach (string file in dialog.FileNames) Open(file);
    }

    private void OnSave(object sender, RoutedEventArgs e) { if (_current != null) Save(_current); }

    private void OnSaveAs(object sender, RoutedEventArgs e) { if (_current != null) SaveAs(_current); }

    private void OnSaveAll(object sender, RoutedEventArgs e)
    {
        foreach (var tab in _tabs.Where(t => t.Modified).ToList())
            if (!Save(tab)) return;
    }

    private void OnClose(object sender, RoutedEventArgs e) => _current?.Doc.Close();

    private void OnCloseAll(object sender, RoutedEventArgs e)
    {
        foreach (var tab in _tabs.ToList())
        {
            if (IsPristine(tab) && _tabs.Count == 1) return; // closing the last empty document would only open another one
            tab.Doc.Close();
            if (_tabs.Contains(tab)) return; // the user chose to keep it
        }
    }

    private void OnExit(object sender, RoutedEventArgs e) => Close();

    // ---------------------------------------------------------------- Edit

    private void OnUndo(object sender, RoutedEventArgs e) => _current?.Editor.Undo();
    private void OnRedo(object sender, RoutedEventArgs e) => _current?.Editor.Redo();
    private void OnCut(object sender, RoutedEventArgs e) => _current?.Editor.Cut();
    private void OnCopy(object sender, RoutedEventArgs e) => _current?.Editor.Copy();
    private void OnPaste(object sender, RoutedEventArgs e) => _current?.Editor.Paste();
    private void OnSelectAll(object sender, RoutedEventArgs e) => _current?.Editor.SelectAll();
    private void OnUpperCase(object sender, RoutedEventArgs e) => ChangeCase(upper: true);
    private void OnLowerCase(object sender, RoutedEventArgs e) => ChangeCase(upper: false);

    private void OnDuplicateLine(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        var document = tab.Editor.Document;
        var line = document.GetLineByNumber(tab.Editor.TextArea.Caret.Line);
        document.Insert(line.EndOffset, LineEnding(document) + document.GetText(line));
    }

    private void ChangeCase(bool upper)
    {
        if (_current is not { } tab || tab.Editor.SelectionLength == 0) return;
        int start = tab.Editor.SelectionStart, length = tab.Editor.SelectionLength;
        string text = tab.Editor.Document.GetText(start, length);
        tab.Editor.Document.Replace(start, length, upper ? text.ToUpper() : text.ToLower());
        tab.Editor.Select(start, length);
    }

    /// <summary>Comments the selected lines, or removes the comment when all of them have it.</summary>
    private void OnToggleComment(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        var editor = tab.Editor;
        var document = editor.Document;
        string? language = editor.SyntaxHighlighting?.Name;
        int end = editor.SelectionStart + editor.SelectionLength;
        var first = document.GetLineByOffset(editor.SelectionStart);
        var last = document.GetLineByOffset(end);
        if (editor.SelectionLength > 0 && last.Offset == end && last.LineNumber > first.LineNumber) last = last.PreviousLine;

        if (Languages.LineComment(language) is { } prefix)
        {
            var lines = new List<DocumentLine>();
            for (var line = first; line != null && line.LineNumber <= last.LineNumber; line = line.NextLine)
                if (!string.IsNullOrWhiteSpace(document.GetText(line))) lines.Add(line);
            if (lines.Count == 0) return;
            bool remove = lines.All(l => document.GetText(l).TrimStart().StartsWith(prefix, StringComparison.Ordinal));
            using (document.RunUpdate())
                for (int i = lines.Count - 1; i >= 0; i--)
                {
                    string text = document.GetText(lines[i]);
                    int indent = text.Length - text.TrimStart().Length;
                    if (!remove) document.Insert(lines[i].Offset + indent, prefix + " ");
                    else
                    {
                        int length = prefix.Length;
                        if (text.Length > indent + length && text[indent + length] == ' ') length++;
                        document.Remove(lines[i].Offset + indent, length);
                    }
                }
        }
        else if (Languages.BlockComment(language) is { } block)
        {
            int start = editor.SelectionLength > 0 ? editor.SelectionStart : first.Offset;
            if (editor.SelectionLength == 0) end = last.EndOffset;
            string text = document.GetText(start, end - start);
            string trimmed = text.Trim();
            string result = trimmed.StartsWith(block.Open) && trimmed.EndsWith(block.Close) && trimmed.Length >= block.Open.Length + block.Close.Length
                ? trimmed[block.Open.Length..^block.Close.Length].Trim()
                : $"{block.Open} {text} {block.Close}";
            document.Replace(start, end - start, result);
            editor.Select(start, result.Length);
        }
    }

    private void OnConvertEol(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        string ending = (string)((MenuItem)sender).Tag switch { "LF" => "\n", "CR" => "\r", _ => "\r\n" };
        string text = tab.Editor.Document.Text;
        string converted = Regex.Replace(text, "\r\n|\r|\n", ending);
        if (converted != text) tab.Editor.Document.Text = converted;
        UpdatePosition();
    }

    // ---------------------------------------------------------------- Search

    private void OnFind(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        string selected = tab.Editor.SelectedText;
        if (selected.Length > 0 && !selected.Contains('\n')) tab.Search.SearchPattern = selected;
        tab.Search.Open();
        Dispatcher.BeginInvoke(() => tab.Search.Reactivate(), DispatcherPriority.Input);
    }

    private void OnFindNext(object sender, RoutedEventArgs e) => _current?.Search.FindNext();

    private void OnFindPrevious(object sender, RoutedEventArgs e) => _current?.Search.FindPrevious();

    private void OnReplace(object sender, RoutedEventArgs e)
    {
        if (_replace == null)
        {
            _replace = new FindReplaceWindow(this, () => _current?.Editor);
            _replace.Closed += (_, _) => _replace = null;
            _replace.Show();
        }
        _replace.Activate();
        string selected = _current?.Editor.SelectedText ?? "";
        _replace.Prepare(selected.Contains('\n') ? "" : selected);
    }

    private void OnGoToLine(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        int count = tab.Editor.Document.LineCount;
        string? answer = Prompt.Ask(this, "Go to line", $"Line number (1 - {count}):", tab.Editor.TextArea.Caret.Line.ToString());
        if (answer == null || !int.TryParse(answer.Trim(), out int line)) return;
        line = Math.Clamp(line, 1, count);
        tab.Editor.TextArea.Caret.Line = line;
        tab.Editor.TextArea.Caret.Column = 1;
        tab.Editor.ScrollToLine(line);
        tab.Editor.Focus();
    }

    // ---------------------------------------------------------------- View

    private void OnViewOption(object sender, RoutedEventArgs e)
    {
        _settings.WordWrap = WordWrapMenu.IsChecked;
        _settings.LineNumbers = LineNumbersMenu.IsChecked;
        _settings.ShowWhitespace = WhitespaceMenu.IsChecked;
        _settings.ShowEndOfLine = EndOfLineMenu.IsChecked;
        foreach (var tab in _tabs) ApplyViewOptions(tab.Editor);
    }

    private void OnZoomIn(object sender, RoutedEventArgs e) => Zoom(_settings.FontSize + 1);
    private void OnZoomOut(object sender, RoutedEventArgs e) => Zoom(_settings.FontSize - 1);
    private void OnZoomReset(object sender, RoutedEventArgs e) => Zoom(DefaultFontSize);
    private void OnFoldAll(object sender, RoutedEventArgs e) => Fold(true);
    private void OnUnfoldAll(object sender, RoutedEventArgs e) => Fold(false);

    private void Fold(bool folded)
    {
        if (_current?.Folding is not { } manager) return;
        foreach (var section in manager.AllFoldings) section.IsFolded = folded;
    }

    // ---------------------------------------------------------------- Encoding

    private void OnEncoding(object sender, RoutedEventArgs e)
    {
        if (_current is { } tab && Enum.TryParse((string)((MenuItem)sender).Tag, out FileEncoding encoding) && encoding != tab.Encoding)
        {
            tab.Encoding = encoding; // the file changes at the next save
            tab.EncodingChanged = true;
        }
        Refresh();
    }

    // ---------------------------------------------------------------- Tools

    private void OnFormatJson(object sender, RoutedEventArgs e) => FormatJson(indented: true);
    private void OnCompactJson(object sender, RoutedEventArgs e) => FormatJson(indented: false);

    /// <summary>The text the tools work on: the selection, or the whole document when nothing is selected.</summary>
    private static (int Start, int Length) Scope(TextEditor editor) =>
        editor.SelectionLength > 0 ? (editor.SelectionStart, editor.SelectionLength) : (0, editor.Document.TextLength);

    private void FormatJson(bool indented)
    {
        if (_current is not { } tab) return;
        var (start, length) = Scope(tab.Editor);
        string text = tab.Editor.Document.GetText(start, length);
        if (string.IsNullOrWhiteSpace(text)) return;
        string result;
        try
        {
            using var json = JsonDocument.Parse(text, new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
            using var stream = new MemoryStream();
            using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = indented, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
                json.WriteTo(writer);
            result = Encoding.UTF8.GetString(stream.ToArray());
        }
        catch (JsonException error)
        {
            // The cursor goes where the document stops being JSON.
            var where = tab.Editor.Document.GetLocation(start);
            int line = where.Line + (int)(error.LineNumber ?? 0);
            int column = (int)(error.BytePositionInLine ?? 0) + (error.LineNumber is null or 0 ? where.Column : 1);
            ShowError(tab, "The text is not valid JSON.", error.Message, line, column);
            return;
        }
        string ending = LineEnding(tab.Editor.Document);
        if (ending != "\n") result = result.ReplaceLineEndings(ending);
        Replace(tab, start, length, result, "Json");
    }

    private void OnFormatXml(object sender, RoutedEventArgs e)
    {
        if (_current is not { } tab) return;
        var (start, length) = Scope(tab.Editor);
        string text = tab.Editor.Document.GetText(start, length);
        if (string.IsNullOrWhiteSpace(text)) return;
        string result;
        try
        {
            var xml = XDocument.Parse(text);
            result = (xml.Declaration == null ? "" : xml.Declaration + Environment.NewLine) + xml;
        }
        catch (XmlException error)
        {
            var where = tab.Editor.Document.GetLocation(start);
            int column = error.LineNumber <= 1 ? where.Column + Math.Max(0, error.LinePosition - 1) : error.LinePosition;
            ShowError(tab, "The text is not valid XML.", error.Message, where.Line + Math.Max(0, error.LineNumber - 1), column);
            return;
        }
        result = result.ReplaceLineEndings(LineEnding(tab.Editor.Document));
        Replace(tab, start, length, result, "XML");
    }

    private void Replace(EditorTab tab, int start, int length, string result, string language)
    {
        if (result != tab.Editor.Document.GetText(start, length)) tab.Editor.Document.Replace(start, length, result);
        if (tab.Editor.SyntaxHighlighting == null) SetLanguage(tab, HighlightingManager.Instance.GetDefinition(language));
        Refresh();
    }

    private void ShowError(EditorTab tab, string title, string detail, int line, int column)
    {
        var document = tab.Editor.Document;
        line = Math.Clamp(line, 1, document.LineCount);
        column = Math.Clamp(column, 1, document.GetLineByNumber(line).Length + 1);
        tab.Editor.Select(document.GetOffset(line, column), 0);
        tab.Editor.ScrollTo(line, column);
        MessageBox.Show(this, $"{title}\n\n{detail}", "Notepad--", MessageBoxButton.OK, MessageBoxImage.Warning);
        tab.Editor.Focus();
    }

    // ---------------------------------------------------------------- Windows

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr window, int command);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);

    /// <summary>Notepad-- was started again while this one was running: its files are opened here and the window comes to the front.</summary>
    public void OpenFromAnotherStart(string[] files)
    {
        foreach (string file in files) Open(file);
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (WindowState == WindowState.Minimized) ShowWindow(handle, 9 /* SW_RESTORE: back to the size it had, maximized included */);
        Activate();
        SetForegroundWindow(handle);
    }

    private void OnIntegrationMenu(object sender, RoutedEventArgs e)
    {
        bool registered = WindowsIntegration.IsRegistered;
        RegisterMenu.IsChecked = registered;
        UnregisterMenu.IsEnabled = registered;
    }

    private void OnRegister(object sender, RoutedEventArgs e) => Integrate(WindowsIntegration.Register,
        "Notepad-- is now in \"Open with\" for the file types it knows, and \"Edit with Notepad--\" is in the right-click menu of every file.\n\n" +
        "To open a type with Notepad-- by default: right click on a file, Open with, Choose another app, Notepad--, Always.\n\n" +
        "Windows has been given the place where the program is now: repeat this command if you move it.");

    private void OnUnregister(object sender, RoutedEventArgs e) => Integrate(WindowsIntegration.Unregister, "Notepad-- has been removed from \"Open with\" and from the right-click menu.");

    private void Integrate(Action action, string done)
    {
        try
        {
            action();
            MessageBox.Show(this, done, "Notepad--", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception error) when (error is UnauthorizedAccessException or System.Security.SecurityException or IOException or InvalidOperationException)
        {
            MessageBox.Show(this, "Windows did not accept the change.\n\n" + error.Message, "Notepad--", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    // ---------------------------------------------------------------- self test

    /// <summary>Saves a picture of the window and the list of the languages; 0 when everything worked.</summary>
    public async Task<int> SelfTestAsync(string picture)
    {
        try
        {
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            await Task.Delay(600);
            // A turn of the tools on the files given: format the JSON, comment and uncomment the first line of the others.
            var report = new List<string>();
            foreach (var tab in _tabs.ToList())
            {
                Activate(tab);
                string before = tab.Editor.Text;
                if (tab.Editor.SyntaxHighlighting?.Name == "Json")
                {
                    FormatJson(indented: true);
                    report.Add($"{tab.Name}: formatted to {tab.Editor.Document.LineCount} lines");
                    continue;
                }
                OnToggleComment(this, new RoutedEventArgs());
                string commented = tab.Editor.Document.GetText(tab.Editor.Document.GetLineByNumber(1));
                OnToggleComment(this, new RoutedEventArgs());
                report.Add($"{tab.Name}: commented as [{commented}], back to the original: {tab.Editor.Text == before}");
            }
            await Task.Delay(600);
            var bitmap = new RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(this);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            await using (var file = File.Create(picture)) encoder.Save(file);
            var lines = _tabs.Select(t => $"{t.Name}: {t.Editor.SyntaxHighlighting?.Name ?? "Plain text"}, {TextFile.Label(t.Encoding)}, folding {t.Folding?.AllFoldings.Count() ?? 0}")
                .Concat(report).Append("languages: " + string.Join(", ", Languages.All.Select(d => d.Name)));
            await File.WriteAllLinesAsync(picture + ".txt", lines);
            return 0;
        }
        catch (Exception e)
        {
            await File.WriteAllTextAsync(picture + ".txt", e.ToString());
            return 1;
        }
    }
}
