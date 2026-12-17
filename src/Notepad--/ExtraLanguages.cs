using System.IO;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace NotepadMM;

/// <summary>The languages AvalonEdit does not have: YAML, INI and batch files.</summary>
internal static class ExtraLanguages
{
    private const string Yaml = """
        <SyntaxDefinition name="YAML" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
          <Color name="Comment" foreground="#008000"/>
          <Color name="Key" foreground="#0000FF"/>
          <Color name="String" foreground="#A31515"/>
          <Color name="Number" foreground="#FF0000"/>
          <Color name="Constant" foreground="#8B008B"/>
          <Color name="Anchor" foreground="#2B7A99"/>
          <Color name="Document" foreground="#808080" fontWeight="bold"/>
          <RuleSet>
            <Span color="Comment" begin="(?&lt;=^|\s)\#"/>
            <Span color="String" begin="&quot;" end="&quot;">
              <RuleSet>
                <Span begin="\\" end="."/>
              </RuleSet>
            </Span>
            <Span color="String" begin="'" end="'"/>
            <Rule color="Document">^(---|\.\.\.)\s*$</Rule>
            <Rule color="Key">(?&lt;=^\s*(-\s+)*)[^\s\#:'"\-\[\]{},&amp;*!|&gt;][^:\#]*?(?=\s*:(\s|$))</Rule>
            <Rule color="Anchor">(?&lt;=^|\s)([&amp;*][\w\-]+|![\w!\-]*)</Rule>
            <Rule color="Constant">\b(true|false|null|yes|no|on|off|True|False|Null|Yes|No|On|Off|TRUE|FALSE|NULL)\b|(?&lt;=:\s+)~</Rule>
            <Rule color="Number">\b0x[0-9a-fA-F]+\b|(?&lt;![\w.\-])-?\d+(\.\d+)?([eE][+\-]?\d+)?(?![\w.\-])</Rule>
          </RuleSet>
        </SyntaxDefinition>
        """;

    private const string Ini = """
        <SyntaxDefinition name="INI" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
          <Color name="Comment" foreground="#008000"/>
          <Color name="Section" foreground="#8B008B" fontWeight="bold"/>
          <Color name="Key" foreground="#0000FF"/>
          <Color name="String" foreground="#A31515"/>
          <Color name="Number" foreground="#FF0000"/>
          <Color name="Constant" foreground="#2B7A99"/>
          <RuleSet ignoreCase="true">
            <Span color="Comment" begin="(?&lt;=^\s*)[;\#]"/>
            <Rule color="Section">(?&lt;=^\s*)\[[^\]]*\]</Rule>
            <Rule color="Key">(?&lt;=^\s*)[^=;\#\[\s][^=]*?(?=\s*=)</Rule>
            <Span color="String" begin="&quot;" end="&quot;"/>
            <Rule color="Constant">(?&lt;==\s*)(true|false|yes|no|on|off)(?=\s*$)</Rule>
            <Rule color="Number">(?&lt;==\s*)-?\d+(\.\d+)?(?=\s*$)</Rule>
          </RuleSet>
        </SyntaxDefinition>
        """;

    private static readonly string[] BatchKeywords =
    [
        "if", "else", "for", "in", "do", "goto", "call", "exit", "set", "setlocal", "endlocal", "not", "exist", "defined", "errorlevel",
        "equ", "neq", "lss", "leq", "gtr", "geq", "shift", "pause", "enabledelayedexpansion", "disabledelayedexpansion",
        "enableextensions", "disableextensions", "nul", "con", "prn"
    ];

    private static readonly string[] BatchCommands =
    [
        "echo", "cd", "chdir", "md", "mkdir", "rd", "rmdir", "del", "erase", "copy", "xcopy", "robocopy", "move", "ren", "rename", "type",
        "dir", "cls", "start", "title", "color", "pushd", "popd", "timeout", "find", "findstr", "where", "choice", "attrib", "more", "sort",
        "tasklist", "taskkill", "reg", "sc", "net", "ping", "ver", "date", "time", "path", "prompt", "assoc", "ftype", "mklink", "powershell",
        "cmd", "start", "schtasks", "icacls", "whoami", "hostname", "ipconfig", "setx", "forfiles", "wmic", "curl", "tar"
    ];

    private static string Words(string color, IEnumerable<string> words) =>
        $"<Keywords color=\"{color}\">{string.Concat(words.Distinct().Select(w => $"<Word>{w}</Word>"))}</Keywords>";

    private static string Batch => $"""
        <SyntaxDefinition name="Batch" xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
          <Color name="Comment" foreground="#008000"/>
          <Color name="Keyword" foreground="#0000FF" fontWeight="bold"/>
          <Color name="Command" foreground="#2B7A99"/>
          <Color name="Variable" foreground="#B8600B"/>
          <Color name="Label" foreground="#C000C0" fontWeight="bold"/>
          <Color name="String" foreground="#A31515"/>
          <Color name="Number" foreground="#FF0000"/>
          <RuleSet name="Variables">
            <Rule color="Variable">%%~?[a-zA-Z]|%~[a-zA-Z$:]*\d|%\d|%\*|%[^%\s]+%|![^!\s]+!</Rule>
          </RuleSet>
          <RuleSet ignoreCase="true">
            <Span color="Comment" begin="(?&lt;=^\s*@?)rem\b"/>
            <Span color="Comment" begin="(?&lt;=^\s*)::"/>
            <Rule color="Label">(?&lt;=^\s*):[\w.\-]+</Rule>
            <Span color="String" ruleSet="Variables" begin="&quot;" end="&quot;"/>
            <Import ruleSet="Variables"/>
            {Words("Keyword", BatchKeywords)}
            {Words("Command", BatchCommands)}
            <Rule color="Number">(?&lt;![\w.\-])\d+(?![\w.\-])</Rule>
          </RuleSet>
        </SyntaxDefinition>
        """;

    /// <summary>To be called once, before the first window: the Language menu lists what is registered.</summary>
    public static void Register()
    {
        Add("YAML", Yaml, ".yml", ".yaml");
        Add("INI", Ini, ".ini", ".cfg", ".conf", ".properties", ".editorconfig", ".gitconfig", ".inf", ".reg");
        Add("Batch", Batch, ".bat", ".cmd");
    }

    private static void Add(string name, string xshd, params string[] extensions)
    {
        using var reader = XmlReader.Create(new StringReader(xshd));
        HighlightingManager.Instance.RegisterHighlighting(name, extensions, HighlightingLoader.Load(reader, HighlightingManager.Instance));
    }
}
