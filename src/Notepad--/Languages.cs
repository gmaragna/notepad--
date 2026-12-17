using System.IO;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Highlighting;

namespace NotepadMM;

internal enum FoldingKind { None, Braces, Xml }

/// <summary>What the editor knows about each language: which files, how a comment is written, what can be folded.</summary>
internal static class Languages
{
    // File types AvalonEdit does not link to a language by itself.
    private static readonly Dictionary<string, string> Extra = new(StringComparer.OrdinalIgnoreCase)
    {
        [".ts"] = "JavaScript", [".tsx"] = "JavaScript", [".jsx"] = "JavaScript", [".mjs"] = "JavaScript", [".cjs"] = "JavaScript",
        [".jsonc"] = "Json", [".geojson"] = "Json", [".webmanifest"] = "Json", [".map"] = "Json",
        [".slnx"] = "XML", [".props"] = "XML", [".targets"] = "XML", [".resx"] = "XML", [".svg"] = "XML", [".nuspec"] = "XML",
        [".xsd"] = "XML", [".xsl"] = "XML", [".xslt"] = "XML", [".config"] = "XML", [".csproj"] = "XML", [".vbproj"] = "XML", [".xaml"] = "XML",
        [".c"] = "C++", [".cc"] = "C++", [".h"] = "C++", [".hpp"] = "C++",
        [".psm1"] = "PowerShell", [".psd1"] = "PowerShell",
        [".ddl"] = "TSQL", [".dml"] = "TSQL", [".prc"] = "TSQL",
        [".markdown"] = "MarkDown"
    };

    private static readonly Dictionary<string, string> DefaultExtension = new()
    {
        ["TSQL"] = ".sql", ["Json"] = ".json", ["C#"] = ".cs", ["Java"] = ".java", ["JavaScript"] = ".js", ["XML"] = ".xml",
        ["HTML"] = ".html", ["CSS"] = ".css", ["Python"] = ".py", ["PowerShell"] = ".ps1", ["MarkDown"] = ".md", ["C++"] = ".cpp", ["YAML"] = ".yml", ["INI"] = ".ini", ["Batch"] = ".bat"
    };

    public const string Filter =
        "All files (*.*)|*.*|Text (*.txt)|*.txt|SQL (*.sql)|*.sql|JSON (*.json)|*.json|C# (*.cs)|*.cs|Java (*.java)|*.java|" +
        "JavaScript / TypeScript (*.js;*.ts)|*.js;*.ts|XML (*.xml)|*.xml|HTML (*.html;*.htm)|*.html;*.htm|CSS (*.css)|*.css|" +
        "Python (*.py)|*.py|PowerShell (*.ps1)|*.ps1|Markdown (*.md)|*.md|C / C++ (*.c;*.cpp;*.h)|*.c;*.cpp;*.h|" +
        "YAML (*.yml;*.yaml)|*.yml;*.yaml|INI (*.ini)|*.ini|Batch (*.bat;*.cmd)|*.bat;*.cmd";

    public static IEnumerable<IHighlightingDefinition> All =>
        HighlightingManager.Instance.HighlightingDefinitions
            .Where(d => d.Name is not ("XmlDoc" or "MarkDownWithFontSize"))
            .OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase);

    public static IHighlightingDefinition? ForFile(string path)
    {
        string extension = Path.GetExtension(path);
        if (Extra.TryGetValue(extension, out string? name)) return HighlightingManager.Instance.GetDefinition(name);
        return extension.Length == 0 ? null : HighlightingManager.Instance.GetDefinitionByExtension(extension);
    }

    /// <summary>The extension a new document of this language is saved with, and its position in <see cref="Filter"/>.</summary>
    public static (string Extension, int FilterIndex) SaveAs(string? language)
    {
        if (language == null || !DefaultExtension.TryGetValue(language, out string? extension)) return ("", 1);
        string[] parts = Filter.Split('|');
        for (int i = 1; i < parts.Length; i += 2)
            if (parts[i].Split(';').Contains("*" + extension)) return (extension, i / 2 + 1);
        return (extension, 1);
    }

    public static string? LineComment(string? language) => language switch
    {
        "C#" or "Java" or "JavaScript" or "C++" or "PHP" => "//",
        "TSQL" => "--",
        "Python" or "PowerShell" or "Boo" or "YAML" => "#",
        "INI" => ";",
        "Batch" => "REM",
        "VB" => "'",
        "TeX" => "%",
        _ => null
    };

    public static (string Open, string Close)? BlockComment(string? language) => language switch
    {
        "XML" or "HTML" or "ASP/XHTML" or "MarkDown" => ("<!--", "-->"),
        "CSS" => ("/*", "*/"),
        _ => null
    };

    public static FoldingKind Folding(string? language) => language switch
    {
        "C#" or "Java" or "JavaScript" or "C++" or "PHP" or "CSS" or "Json" or "PowerShell" => FoldingKind.Braces,
        "XML" or "HTML" => FoldingKind.Xml,
        _ => FoldingKind.None
    };
}

/// <summary>Folds what stands between { and } or [ and ] when it takes more than one line.</summary>
internal static class BraceFolding
{
    public static void Update(FoldingManager manager, TextDocument document)
    {
        var foldings = new List<NewFolding>();
        var open = new Stack<int>();
        string text = document.Text;
        int lastNewLine = -1;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c is '{' or '[') open.Push(i);
            else if (c is '}' or ']' && open.Count > 0)
            {
                int start = open.Pop();
                if (lastNewLine > start) foldings.Add(new NewFolding(start, i + 1));
            }
            else if (c == '\n') lastNewLine = i;
        }
        foldings.Sort((a, b) => a.StartOffset.CompareTo(b.StartOffset));
        manager.UpdateFoldings(foldings, -1);
    }
}
