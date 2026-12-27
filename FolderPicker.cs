using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Threading;

namespace SE2POVPluginManager;

/// <summary>
/// Windows' own folder search, for the Choose folder button (user go, 2026-12-25): every player picks their own Plugins folder,
/// on any drive. It belongs to the game's window, so it should open in front of it.
/// </summary>
internal static class FolderPicker
{
    /// <summary>Asks for a folder, starting in the given one. Null = cancelled. The check puts its own answer here.</summary>
    internal static Func<string?, string?> Ask = AskWindows;

    /// <summary>UI thread. The search runs on its own thread, so the game keeps drawing. The answer comes back on the UI thread.</summary>
    public static void Open(string? start, Action<string?, Exception?> done)
    {
        var thread = new Thread(() =>
        {
            string? picked = null;
            Exception? error = null;
            try { picked = Ask(start); }
            catch (Exception ex) { error = ex; }
            Dispatcher.UIThread.Post(() => PluginMenu.Guard("folder", () => done(picked, error)));
        }) { IsBackground = true, Name = "PluginManager folder search" };
        thread.SetApartmentState(ApartmentState.STA);   // Windows' folder search needs this
        thread.Start();
    }

    // On its own, so Windows Forms (it comes with the game's .NET) is only looked up when the button is pressed.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static string? AskWindows(string? start)
    {
        using var search = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = "Choose your Plugins folder",
            UseDescriptionForTitle = true,
            ShowNewFolderButton = true,
        };
        if (start != null && Directory.Exists(start))
            search.InitialDirectory = start;
        var game = new System.Windows.Forms.NativeWindow();
        using Process me = Process.GetCurrentProcess();
        if (me.MainWindowHandle != IntPtr.Zero)
            game.AssignHandle(me.MainWindowHandle);
        try
        {
            System.Windows.Forms.DialogResult answer = game.Handle != IntPtr.Zero ? search.ShowDialog(game) : search.ShowDialog();
            return answer == System.Windows.Forms.DialogResult.OK ? search.SelectedPath : null;
        }
        finally { game.ReleaseHandle(); }
    }
}
