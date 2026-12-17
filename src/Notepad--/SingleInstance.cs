using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

namespace NotepadMM;

/// <summary>
/// One Notepad-- per user and desktop session: a second start hands its files to the first one and exits.
/// </summary>
internal static class SingleInstance
{
    private static readonly string Name = $"Notepad--.{Environment.UserName}.{Process.GetCurrentProcess().SessionId}";
    private static Mutex? _mutex; // held for as long as the program runs

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    /// <summary>True when no other Notepad-- is running: this one becomes the one the others talk to.</summary>
    public static bool TryBecomeFirst()
    {
        _mutex = new Mutex(initiallyOwned: true, @"Local\" + Name, out bool created);
        if (created) return true;
        _mutex.Dispose();
        _mutex = null;
        return false;
    }

    /// <summary>Gives the files to the Notepad-- already running; false when it does not answer.</summary>
    public static bool Send(IEnumerable<string> files)
    {
        try
        {
            AllowSetForegroundWindow(-1); // lets the other process come to the front: Windows would only flash its button
            using var pipe = new NamedPipeClientStream(".", Name, PipeDirection.Out, PipeOptions.CurrentUserOnly);
            pipe.Connect(5000);
            byte[] bytes = Encoding.UTF8.GetBytes(string.Join('\n', files));
            pipe.Write(bytes, 0, bytes.Length);
            return true;
        }
        catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Waits for the files of the next starts; <paramref name="received"/> runs on the thread that called this.</summary>
    public static async void Listen(Action<string[]> received)
    {
        while (true)
        {
            try
            {
                await using var pipe = new NamedPipeServerStream(Name, PipeDirection.In, 1, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await pipe.WaitForConnectionAsync();
                using var reader = new StreamReader(pipe, Encoding.UTF8);
                string text = await reader.ReadToEndAsync();
                received(text.Split('\n', StringSplitOptions.RemoveEmptyEntries));
            }
            catch (IOException)
            {
                await Task.Delay(200); // a start that gave up half way: wait for the next one
            }
        }
    }
}
