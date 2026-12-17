using System.Text;
using System.Windows;

namespace NotepadMM;

/// <summary>
/// Notepad-- [file ...]
/// The files on the command line are opened next to the ones of the last session.
/// </summary>
public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        Encoding.RegisterProvider(CodePagesEncodingProvider.Instance); // the ANSI code page of Windows
        ExtraLanguages.Register();

        string? selfTest = null;
        var files = new List<string>();
        for (int i = 0; i < e.Args.Length; i++)
        {
            // --selftest renders the window to a picture and exits (used to check the UI)
            if (e.Args[i] == "--selftest" && i + 1 < e.Args.Length) selfTest = e.Args[++i];
            else files.Add(e.Args[i]);
        }

        var window = new MainWindow(saveSettings: selfTest == null);
        window.Show();
        window.Start(files, restoreSession: selfTest == null);
        if (selfTest != null) Shutdown(await window.SelfTestAsync(selfTest));
    }
}
