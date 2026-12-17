using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace NotepadMM;

/// <summary>
/// Makes Notepad-- known to Windows for the current user (HKEY_CURRENT_USER, no administrator rights):
/// "Edit with Notepad--" on the right click of every file and Notepad-- in "Open with" for the file types it knows.
/// Windows does not let a program make itself the default: that choice stays with the user, in "Open with".
/// </summary>
internal static class WindowsIntegration
{
    private const string Classes = @"Software\Classes";
    private const string ProgId = "Notepad--.File";
    private const string Application = @"Applications\Notepad--.exe";
    private const string ContextMenu = @"*\shell\Notepad--";

    public static readonly string[] Extensions =
    [
        ".txt", ".log", ".csv", ".sql", ".json", ".cs", ".java", ".js", ".ts", ".xml", ".config", ".html", ".htm", ".css",
        ".py", ".ps1", ".md", ".yml", ".yaml", ".ini", ".cfg", ".conf", ".properties", ".bat", ".cmd", ".c", ".cpp", ".h", ".php", ".vb"
    ];

    [DllImport("shell32.dll")]
    private static extern void SHChangeNotify(int eventId, uint flags, IntPtr item1, IntPtr item2);

    private static string Exe => Environment.ProcessPath ?? throw new InvalidOperationException("The path of the program is not known.");

    public static bool IsRegistered
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey($@"{Classes}\{ProgId}\shell\open\command");
            return key?.GetValue(null) is string command && command.Contains(Exe, StringComparison.OrdinalIgnoreCase);
        }
    }

    public static void Register()
    {
        string command = $"\"{Exe}\" \"%1\"";
        string icon = $"\"{Exe}\",0";
        using var classes = Registry.CurrentUser.CreateSubKey(Classes);

        // The type the files are opened as when the user picks Notepad--.
        using (var key = classes.CreateSubKey(ProgId))
        {
            key.SetValue(null, "Text file");
            key.SetValue("FriendlyTypeName", "Text file");
            using var iconKey = key.CreateSubKey("DefaultIcon");
            iconKey.SetValue(null, icon);
            using var open = key.CreateSubKey(@"shell\open\command");
            open.SetValue(null, command);
        }

        // The program in the "Open with" list.
        using (var key = classes.CreateSubKey(Application))
        {
            key.SetValue("FriendlyAppName", "Notepad--");
            using var open = key.CreateSubKey(@"shell\open\command");
            open.SetValue(null, command);
            using var types = key.CreateSubKey("SupportedTypes");
            foreach (string extension in Extensions) types.SetValue(extension, "");
        }
        foreach (string extension in Extensions)
        {
            using var key = classes.CreateSubKey($@"{extension}\OpenWithProgids");
            key.SetValue(ProgId, "");
        }

        // The right click on any file.
        using (var key = classes.CreateSubKey(ContextMenu))
        {
            key.SetValue(null, "Edit with Notepad--");
            key.SetValue("Icon", icon);
            using var open = key.CreateSubKey("command");
            open.SetValue(null, command);
        }
        Notify();
    }

    /// <summary>Removes only what <see cref="Register"/> wrote.</summary>
    public static void Unregister()
    {
        using var classes = Registry.CurrentUser.OpenSubKey(Classes, writable: true);
        if (classes == null) return;
        classes.DeleteSubKeyTree(ProgId, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(Application, throwOnMissingSubKey: false);
        classes.DeleteSubKeyTree(ContextMenu, throwOnMissingSubKey: false);
        foreach (string extension in Extensions)
        {
            using var key = classes.OpenSubKey($@"{extension}\OpenWithProgids", writable: true);
            key?.DeleteValue(ProgId, throwOnMissingValue: false);
        }
        Notify();
    }

    private static void Notify() => SHChangeNotify(0x08000000 /* SHCNE_ASSOCCHANGED */, 0, IntPtr.Zero, IntPtr.Zero);
}
