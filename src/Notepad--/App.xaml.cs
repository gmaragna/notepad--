using System.IO;
using System.Text;
using System.Windows;

namespace NotepadMM;

/// <summary>
/// Notepad-- [--new] [file ...]
/// The files are opened in the Notepad-- already running, or with --new in a window of their own.
/// Notepad-- --register | --unregister adds the program to Windows ("Open with", right click) or removes it, and exits.
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // the ANSI code page of Windows
        ExtraLanguages.Register();

        string? selfTest = null;
        bool ownWindow = false;
        var files = new List<string>();
        for (int i = 0; i < e.Args.Length; i++)
        {
            switch (e.Args[i])
            {
                // --selftest renders the window to a picture and exits (used to check the UI)
                case "--selftest" when i + 1 < e.Args.Length: selfTest = e.Args[++i]; break;
                case "--new": ownWindow = true; break;
                case "--register": WindowsIntegration.Register(); Shutdown(0); return;
                case "--unregister": WindowsIntegration.Unregister(); Shutdown(0); return;
                default: files.Add(Path.GetFullPath(e.Args[i])); break; // full: the Notepad-- already running has another current folder
            }
        }

        bool first = false;
        if (selfTest == null && !ownWindow)
        {
            first = SingleInstance.TryBecomeFirst();
            if (!first && SingleInstance.Send(files))
            {
                Shutdown(0);
                return;
            }
        }

        var window = new MainWindow(saveSettings: selfTest == null && !ownWindow, selfTest: selfTest != null); // only the main window remembers the session
        window.Show();
        window.Start(files, restoreSession: selfTest == null && !ownWindow);
        if (first) SingleInstance.Listen(window.OpenFromAnotherStart);
        if (selfTest != null) Shutdown(await window.SelfTestAsync(selfTest));
    }
}
