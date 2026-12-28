using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace SE2POVPluginManager;

/// <summary>
/// Deletes a plugin (user go, 2026-12-27): its whole folder goes to the Recycle Bin, never away for good. Windows keeps the DLL of
/// a plugin that ran in use until the game is closed. Such a folder only gets a mark (deleted.txt next to the manager's DLL) and
/// goes at the next game start, before any plugin loads. Until then Undo takes the mark away again.
/// What is in the bin can be put back from the list (user go, 2026-12-27): restore.txt holds where each folder went.
/// </summary>
internal static class PluginDelete
{
    internal enum Result { Done, NoBin, Failed }

    /// <summary>The DLL as it was: another file in the same folder later is a new version, and that one stays.</summary>
    private sealed record Mark(string Folder, string Dll, long Size, long Made, long Changed, bool On);

    /// <summary>Sends a folder to the Recycle Bin. The check puts its own answer here.</summary>
    internal static Func<string, (Result Result, string? Where, string? Error)> Recycle = RecycleBin.Send;

    private static string MarkFile => Path.Combine(PluginManager.Home, "deleted.txt");

    internal static string FolderOf(PluginManager.Found p) => Path.Combine(PluginManager.Folder!, p.Title);

    /// <summary>Why this folder must not be deleted here, or null.</summary>
    public static string? Refuse(PluginManager.Found p)
    {
        if (PluginManager.Folder is not { } parent || p.Dll == null)
            return "There is no plugin in this folder.";
        string dir = Path.GetFullPath(FolderOf(p));
        if (!string.Equals(Path.GetDirectoryName(dir), Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent)), StringComparison.OrdinalIgnoreCase)
            || !Inside(p.Dll, dir))
            return "It is not a folder in your Plugins folder.";
        if (Inside(PluginManager.Home, dir) || Inside(AppContext.BaseDirectory, dir))
            return "The Plugin Manager or the game itself is in this folder.";
        if (Directory.Exists(dir) && (File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0)
            return "It is a link to a folder somewhere else.";
        return null;
    }

    private static bool Inside(string path, string dir) =>
        (Path.TrimEndingDirectorySeparator(Path.GetFullPath(path)) + Path.DirectorySeparatorChar)
        .StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(dir)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>True when the game loaded a DLL from this folder since it started, so Windows keeps it in use.</summary>
    public static bool InUse(PluginManager.Found p)
    {
        string dir = FolderOf(p);
        return AppDomain.CurrentDomain.GetAssemblies().Any(a => !a.IsDynamic && a.Location is { Length: > 0 } file && Inside(file, dir));
    }

    private static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint };

    /// <summary>How many files go along, for the question.</summary>
    public static string Files(PluginManager.Found p) =>
        Directory.EnumerateFiles(FolderOf(p), "*", Everything).Take(1001).Count() switch { 1 => "1 file", > 1000 => "more than 1000 files", var n => n + " files" };

    /// <summary>Also for a plugin that is off: its folder has a content project of the game.</summary>
    public static bool HasBlocks(PluginManager.Found p) =>
        PluginSwitch.HasBlocks(p.Title) || Directory.EnumerateFiles(FolderOf(p), "*.vrgproj", Everything).Any();

    // ---- The mark

    private static List<Mark> ReadMarks()
    {
        var marks = new List<Mark>();
        if (File.Exists(MarkFile))
            foreach (string line in File.ReadAllLines(MarkFile))
                if (line.Split('\t') is { Length: 5 or 6 } f && Path.IsPathFullyQualified(f[0]) && Inside(f[1], f[0])
                    && long.TryParse(f[2], out long size) && long.TryParse(f[3], out long made) && long.TryParse(f[4], out long changed))
                    marks.Add(new Mark(f[0], f[1], size, made, changed, f.Length == 6 && f[5] == "on"));
        return marks;
    }

    private static void SaveMarks(List<Mark> marks)
    {
        if (marks.Count == 0)
            File.Delete(MarkFile);
        else
            File.WriteAllLines(MarkFile, marks.Select(m => string.Join('\t', m.Folder, m.Dll, m.Size, m.Made, m.Changed, m.On ? "on" : "off")));
    }

    private static Mark MarkOf(string folder, string dll, bool on)
    {
        var file = new FileInfo(dll);
        return new Mark(Path.GetFullPath(folder), Path.GetFullPath(dll), file.Length, file.CreationTimeUtc.Ticks, file.LastWriteTimeUtc.Ticks, on);
    }

    private static bool StillThere(Mark m) => File.Exists(m.Dll) && MarkOf(m.Folder, m.Dll, m.On) == m;

    private static bool SameFolder(Mark m, PluginManager.Found p) => m.Folder.Equals(Path.GetFullPath(FolderOf(p)), StringComparison.OrdinalIgnoreCase);

    public static bool IsMarked(PluginManager.Found p)
    {
        try { return ReadMarks().Any(m => SameFolder(m, p) && StillThere(m)); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PluginManager.Write("deleted.txt could not be read. " + ex.Message);
            return false;
        }
    }

    /// <summary>on = it was on when it was deleted, so Undo and Restore turn it on again.</summary>
    public static void SetMark(PluginManager.Found p, bool on)
    {
        List<Mark> marks = ReadMarks();
        marks.RemoveAll(m => SameFolder(m, p));
        marks.Add(MarkOf(FolderOf(p), p.Dll!, on));
        SaveMarks(marks);
        PluginManager.Write($"{p.Title}: deleted, goes to the Recycle Bin at the next game start.");
    }

    /// <summary>True = it was on when it was deleted.</summary>
    public static bool Undo(PluginManager.Found p)
    {
        List<Mark> marks = ReadMarks();
        bool on = marks.Any(m => SameFolder(m, p) && m.On);
        marks.RemoveAll(m => SameFolder(m, p));
        SaveMarks(marks);
        PluginManager.Write($"{p.Title}: delete undone.");
        return on;
    }

    // ---- What is in the Recycle Bin and can be put back

    /// <summary>A deleted plugin: where its folder was, and where it is in the Recycle Bin.</summary>
    internal sealed record Gone(string Folder, string Bin, bool On)
    {
        public string Title => Path.GetFileName(Folder);
    }

    private static string GoneFile => Path.Combine(PluginManager.Home, "restore.txt");

    /// <summary>Windows keeps a small file beside everything in the bin: same name with $I for $R, with the old place in it.</summary>
    private static string NoteOf(string bin) => Path.Combine(Path.GetDirectoryName(bin)!, "$I" + Path.GetFileName(bin)[2..]);

    /// <summary>Still in the bin, and really this plugin: after emptying, Windows may use the same name for something else.</summary>
    private static bool InBin(Gone g)
    {
        try
        {
            if (!Path.GetFileName(g.Bin).StartsWith("$R", StringComparison.OrdinalIgnoreCase) || !Directory.Exists(g.Bin) || !File.Exists(NoteOf(g.Bin)))
                return false;
            byte[] note = File.ReadAllBytes(NoteOf(g.Bin));
            // Version, size and time, 8 bytes each. Version 2 then has the length of the path; before that it was always 260 long.
            int start = note.Length > 28 && BitConverter.ToInt64(note, 0) == 2 ? 28 : 24;
            string was = System.Text.Encoding.Unicode.GetString(note, start, note.Length - start).Split('\0')[0];
            return was.Equals(g.Folder, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
    }

    private static List<Gone> ReadGone() => !File.Exists(GoneFile) ? [] : File.ReadAllLines(GoneFile).Select(l => l.Split('\t'))
        .Where(f => f.Length == 3 && Path.IsPathFullyQualified(f[0]) && Path.IsPathFullyQualified(f[1]))
        .Select(f => new Gone(f[0], f[1], f[2] == "on")).ToList();

    private static void SaveGone(IEnumerable<Gone> gone)
    {
        // What was emptied goes off the list; a drive that is not connected now stays on it.
        List<Gone> keep = gone.Where(g => InBin(g) || !Directory.Exists(Path.GetPathRoot(g.Bin))).ToList();
        if (keep.Count == 0)
            File.Delete(GoneFile);
        else
            File.WriteAllLines(GoneFile, keep.Select(g => string.Join('\t', g.Folder, g.Bin, g.On ? "on" : "off")));
    }

    /// <summary>The deleted plugins of the chosen Plugins folder, by name. Of two with the same name only the last one.</summary>
    public static List<Gone> CanRestore()
    {
        try
        {
            if (PluginManager.Folder is not { } parent)
                return [];
            string here = Path.TrimEndingDirectorySeparator(Path.GetFullPath(parent));
            return ReadGone().Where(g => here.Equals(Path.GetDirectoryName(g.Folder), StringComparison.OrdinalIgnoreCase) && InBin(g))
                .GroupBy(g => g.Folder, StringComparer.OrdinalIgnoreCase).Select(same => same.Last())
                .OrderBy(g => g.Title, StringComparer.OrdinalIgnoreCase).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PluginManager.Write("restore.txt could not be read. " + ex.Message);
            return [];
        }
    }

    private static void Remember(string folder, string? bin, bool on)
    {
        try
        {
            if (bin != null)
                SaveGone(ReadGone().Append(new Gone(Path.GetFullPath(folder), bin, on)));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PluginManager.Write("restore.txt could not be saved. " + ex.Message);   // Windows can still restore it
        }
    }

    /// <summary>Puts the folder back where it was. Null = done, else why not. Never over something that is there.</summary>
    public static string? Restore(Gone g)
    {
        if (!InBin(g))
            return $"{g.Title} is no longer in the Recycle Bin.";
        if (Directory.Exists(g.Folder) || File.Exists(g.Folder))
            return $"{g.Title} was not restored: there is already a folder with that name. Delete or rename that one first.";
        string note = NoteOf(g.Bin);
        try { Directory.Move(g.Bin, g.Folder); }   // same drive, so all of it or nothing
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            PluginManager.Write($"{g.Title}: NOT restored. {ex.Message}");
            return $"{g.Title} could not be restored. You can still restore it in Windows, from the Recycle Bin.";
        }
        PluginManager.Write($"{g.Title}: restored from the Recycle Bin.");
        try
        {
            File.Delete(note);
            SaveGone(ReadGone());
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { PluginManager.Write("After restoring: " + ex.Message); }
        return null;
    }

    // ---- To the Recycle Bin

    /// <summary>UI thread. The answer comes back on the UI thread.</summary>
    public static void Send(PluginManager.Found p, bool on, Action<Result> done)
    {
        string folder = FolderOf(p);
        OnOwnThread(() =>
        {
            Result r = SendNow(p.Title, folder, on);
            Dispatcher.UIThread.Post(() => PluginMenu.Guard("deleted", () => done(r)));
        });
    }

    /// <summary>Game start, before any plugin loads: the folders that were in use last time.</summary>
    public static void Finish()
    {
        List<Mark> marks = ReadMarks();
        if (marks.Count == 0)
            return;
        var wait = new List<Mark>();
        foreach (Mark m in marks)
        {
            string title = Path.GetFileName(m.Folder);
            if (!Directory.Exists(Path.GetDirectoryName(m.Folder)))
                wait.Add(m);   // its drive is not connected now
            else if (!StillThere(m))
                PluginManager.Write($"{title}: was marked as deleted, but its files changed since. Left alone.");
            else
            {
                Result r = Result.Failed;
                Thread t = OnOwnThread(() => r = SendNow(title, m.Folder, m.On));
                if (!t.Join(TimeSpan.FromSeconds(30)) || r != Result.Done)
                    PluginProblems.Add(title, "It could not be put in the Recycle Bin. Quit the game and delete its folder in Windows.");
            }
        }
        SaveMarks(wait);
    }

    private static Thread OnOwnThread(Action work)
    {
        var thread = new Thread(() => work()) { IsBackground = true, Name = "PluginManager delete" };
        thread.SetApartmentState(ApartmentState.STA);   // Windows' file work needs this
        thread.Start();
        return thread;
    }

    private static Result SendNow(string title, string folder, bool on)
    {
        try
        {
            if (!Directory.Exists(folder))
                return Result.Done;
            var (result, where, error) = Recycle(folder);
            if (result == Result.Done && Directory.Exists(folder))
                (result, error) = (Result.Failed, "the folder is still there");
            PluginManager.Write($"{title}: " + result switch
            {
                Result.Done => "folder is in the Recycle Bin.",
                Result.NoBin => "NOT deleted, its drive has no Recycle Bin.",
                _ => "NOT deleted. " + error,
            });
            if (result == Result.Done)
                Remember(folder, where, on);
            return result;
        }
        catch (Exception ex)
        {
            PluginManager.Write($"{title}: NOT deleted. {ex}");
            return Result.Failed;
        }
    }
}

/// <summary>Windows' own file work. It asks before every item where it would go: when that is not the Recycle Bin, we stop it.
/// The simpler ways would delete for good without a word on a drive that has none.</summary>
internal static class RecycleBin
{
    private const uint Silent = 0x4, NoQuestion = 0x10, AllowUndo = 0x40, NoErrorWindow = 0x400, OnlyThis = 0x2000, ToBin = 0x80000, StopAtError = 0x100000;
    private const uint GoesToBin = 0x80;
    private const int Abort = unchecked((int)0x80004004);

    public static (PluginDelete.Result, string? Where, string? Error) Send(string folder)
    {
        Guid id = typeof(IShellItem).GUID;
        SHCreateItemFromParsingName(folder, 0, ref id, out IShellItem item);
        var work = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3ad05575-8857-4850-9277-11b85bdb8e09"))!)!;
        try
        {
            var watch = new Watch();
            work.SetOperationFlags(Silent | NoQuestion | AllowUndo | NoErrorWindow | OnlyThis | ToBin | StopAtError);
            work.DeleteItem(item, watch);
            int answer = work.PerformOperations();
            work.GetAnyOperationsAborted(out bool stopped);
            if (watch.NoBin)
                return (PluginDelete.Result.NoBin, null, null);
            if (answer < 0 || stopped || watch.Error < 0)
                return (PluginDelete.Result.Failed, null, $"Windows says 0x{(answer < 0 ? answer : watch.Error):X8}: {Marshal.GetExceptionForHR(answer < 0 ? answer : watch.Error)?.Message ?? "stopped"}");
            return (PluginDelete.Result.Done, watch.Where, null);
        }
        finally
        {
            Marshal.FinalReleaseComObject(work);
            Marshal.FinalReleaseComObject(item);
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Watch : IFileOperationProgressSink
    {
        public bool NoBin;
        public int Error;
        public string? Where;

        public int PreDeleteItem(uint flags, IShellItem item)
        {
            if ((flags & GoesToBin) != 0)
                return 0;
            NoBin = true;
            return Abort;
        }

        public int PostDeleteItem(uint flags, IShellItem item, int result, IShellItem? now)
        {
            if (result < 0)
                Error = result;
            else if (now != null && now.GetDisplayName(0x80058000, out string path) >= 0)
                Where = path;
            return 0;
        }

        public int StartOperations() => 0;
        public int FinishOperations(int result) => 0;
        public int PreRenameItem(uint f, IShellItem i, string? n) => 0;
        public int PostRenameItem(uint f, IShellItem i, string? n, int r, IShellItem? now) => 0;
        public int PreMoveItem(uint f, IShellItem i, IShellItem to, string? n) => 0;
        public int PostMoveItem(uint f, IShellItem i, IShellItem to, string? n, int r, IShellItem? now) => 0;
        public int PreCopyItem(uint f, IShellItem i, IShellItem to, string? n) => 0;
        public int PostCopyItem(uint f, IShellItem i, IShellItem to, string? n, int r, IShellItem? now) => 0;
        public int PreNewItem(uint f, IShellItem to, string? n) => 0;
        public int PostNewItem(uint f, IShellItem to, string? n, string? t, uint a, int r, IShellItem? now) => 0;
        public int UpdateProgress(uint total, uint done) => 0;
        public int ResetTimer() => 0;
        public int PauseTimer() => 0;
        public int ResumeTimer() => 0;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = false)]
    private static extern void SHCreateItemFromParsingName(string path, nint context, ref Guid id, out IShellItem item);

    [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IShellItem
    {
        [PreserveSig] int BindToHandler(nint context, ref Guid handler, ref Guid id, out nint found);
        [PreserveSig] int GetParent(out IShellItem parent);
        [PreserveSig] int GetDisplayName(uint kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int GetAttributes(uint mask, out uint attributes);
        [PreserveSig] int Compare(IShellItem other, uint hint, out int order);
    }

    // The order of the methods is Windows' own; none may be left out.
    [ComImport, Guid("947aab5f-0a5c-4c13-b4d6-4bf7836fc9f8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IFileOperation
    {
        void Advise(IFileOperationProgressSink sink, out uint cookie);
        void Unadvise(uint cookie);
        void SetOperationFlags(uint flags);
        void SetProgressMessage([MarshalAs(UnmanagedType.LPWStr)] string message);
        void SetProgressDialog(nint dialog);
        void SetProperties(nint properties);
        void SetOwnerWindow(nint window);
        void ApplyPropertiesToItem(IShellItem item);
        void ApplyPropertiesToItems(nint items);
        void RenameItem(IShellItem item, [MarshalAs(UnmanagedType.LPWStr)] string name, IFileOperationProgressSink? sink);
        void RenameItems(nint items, [MarshalAs(UnmanagedType.LPWStr)] string name);
        void MoveItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void MoveItems(nint items, IShellItem to);
        void CopyItem(IShellItem item, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? name, IFileOperationProgressSink? sink);
        void CopyItems(nint items, IShellItem to);
        void DeleteItem(IShellItem item, IFileOperationProgressSink? sink);
        void DeleteItems(nint items);
        void NewItem(IShellItem to, uint attributes, [MarshalAs(UnmanagedType.LPWStr)] string name, [MarshalAs(UnmanagedType.LPWStr)] string? template, IFileOperationProgressSink? sink);
        [PreserveSig] int PerformOperations();
        void GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool stopped);
    }

    [ComImport, Guid("04b0f1a7-9490-44bc-96e1-4296a31252e2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    public interface IFileOperationProgressSink
    {
        [PreserveSig] int StartOperations();
        [PreserveSig] int FinishOperations(int result);
        [PreserveSig] int PreRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string? n);
        [PreserveSig] int PostRenameItem(uint f, IShellItem i, [MarshalAs(UnmanagedType.LPWStr)] string? n, int r, IShellItem? now);
        [PreserveSig] int PreMoveItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n);
        [PreserveSig] int PostMoveItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n, int r, IShellItem? now);
        [PreserveSig] int PreCopyItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n);
        [PreserveSig] int PostCopyItem(uint f, IShellItem i, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n, int r, IShellItem? now);
        [PreserveSig] int PreDeleteItem(uint f, IShellItem i);
        [PreserveSig] int PostDeleteItem(uint f, IShellItem i, int r, IShellItem? now);
        [PreserveSig] int PreNewItem(uint f, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n);
        [PreserveSig] int PostNewItem(uint f, IShellItem to, [MarshalAs(UnmanagedType.LPWStr)] string? n, [MarshalAs(UnmanagedType.LPWStr)] string? t, uint a, int r, IShellItem? now);
        [PreserveSig] int UpdateProgress(uint total, uint done);
        [PreserveSig] int ResetTimer();
        [PreserveSig] int PauseTimer();
        [PreserveSig] int ResumeTimer();
    }
}
