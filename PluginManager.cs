using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Keen.VRage.Core.Plugins;

namespace SE2POVPluginManager;

/// <summary>
/// SE2-POV Plugin Manager (user go, 2026-12-23): starts the ticked plugins from the Plugins folder each player chooses
/// (no default folder: user, 2026-12-25). The choice: folder.txt next to this DLL.
/// 0Harmony.dll next to this DLL is used by all plugins (PluginSwitch.cs).
/// One plugin per folder, unzipped as downloaded: Plugins\GPS HUD Control\SE2GPSControl.dll.
/// The tick list is on the main menu (PluginMenu.cs). A new plugin starts unticked: adding is not running. Ticks: ticked.txt.
/// Ticked plugins start with the game, the same way as with -plugins:. Apply in the list turns them on and off (PluginSwitch.cs).
/// Log: PluginManager.log next to this DLL.
/// </summary>
public class PluginManager : IPlugin, IDisposable
{
    internal static readonly string Home = Path.GetDirectoryName(typeof(PluginManager).Assembly.Location)!;

    public PluginManager(PluginHost host)
    {
        // Nothing here may escape: an exception would stop the game from starting.
        try { LoadAll(host); }
        catch (Exception ex) { Write("FAILED: " + ex); }
        try { PluginPacks.Start(); }
        catch (Exception ex) { Write("Blocks FAILED: " + ex); }
        try { PluginMenu.Start(); }
        catch (Exception ex) { Write("Menu button FAILED: " + ex); }
    }

    /// <summary>The game is closing.</summary>
    public void Dispose() => PluginSwitch.Shutdown();

    private static string FolderFile => Path.Combine(Home, "folder.txt");
    private static string? _folder;

    /// <summary>The Plugins folder the player chose, or null when none was chosen yet. It may be gone (drive not connected).</summary>
    internal static string? Folder => _folder ??= ReadFolder();

    private static string? ReadFolder()
    {
        try
        {
            string? path = File.Exists(FolderFile) ? File.ReadLines(FolderFile).FirstOrDefault()?.Trim() : null;
            return path != null && Path.IsPathFullyQualified(path) ? path : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Write("folder.txt could not be read. " + ex.Message);
            return null;
        }
    }

    /// <summary>Uses this folder from now on. Moves no files. False = it counts now, but could not be saved.</summary>
    internal static bool SetFolder(string path)
    {
        _folder = path;
        Write("Plugins folder chosen: " + path);
        try { File.WriteAllText(FolderFile, path + Environment.NewLine); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Write("folder.txt could not be saved. " + ex.Message);
            return false;
        }
        return true;
    }

    private static string TickFile => Path.Combine(Home, "ticked.txt");

    /// <summary>One folder in the Plugins folder, and the plugin DLL in it (null = none found).</summary>
    internal sealed record Found(string Title, string? Dll);

    internal static List<Found> Scan()
    {
        var found = new List<Found>();
        if (Folder == null || !Directory.Exists(Folder))
            return found;
        // Not endlessly deep: people can choose any folder, also one with a lot more in it than plugins.
        var inside = new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 4, AttributesToSkip = FileAttributes.ReparsePoint };
        foreach (string dir in Directory.GetDirectories(Folder, "*", new EnumerationOptions()).Order(StringComparer.OrdinalIgnoreCase))
        {
            string? dll = null;
            bool manager = false;
            try
            {
                string[] files = Directory.GetFiles(dir, "*.dll", inside);
                manager = files.Any(IsManager);
                dll = files.Where(f => !IsManager(f))
                    .OrderBy(f => f.Length).ThenBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault(IsPlugin);
            }
            catch (Exception ex) { Write($"{Path.GetFileName(dir)}: could not be read. {ex.Message}"); }
            if (dll != null || !manager)   // the manager does not list itself
                found.Add(new Found(Path.GetFileName(dir), dll));
        }
        return found;
    }

    /// <summary>This manager or an older one, by its file name now or as Plugin Loader.</summary>
    private static bool IsManager(string dll) =>
        Path.GetFileName(dll).ToLowerInvariant() is "se2povpluginmanager.dll" or "se2pluginloader.dll";

    /// <summary>Of a plugin that is ticked twice, an old and a new version, only the newest file starts (user go, 2026-12-27).
    /// The other one loses its tick, and its line says why.</summary>
    internal static void OnlyNewest(List<Found> plugins, HashSet<string> ticks)
    {
        static string Name(Found p)
        {
            try { return AssemblyName.GetAssemblyName(p.Dll!).Name ?? p.Title; }
            catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException) { return p.Title; }
        }
        foreach (var same in plugins.Where(p => p.Dll != null && ticks.Contains(p.Title) && !PluginDelete.IsMarked(p))
            .GroupBy(Name, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
        {
            List<Found> newestFirst = same.OrderByDescending(p => File.GetLastWriteTimeUtc(p.Dll!))
                .ThenByDescending(p => p.Title, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (Found old in newestFirst.Skip(1))
            {
                ticks.Remove(old.Title);
                PluginSwitch.SetReplaced(old.Title, newestFirst[0].Title);
                Write($"{old.Title}: not started, {newestFirst[0].Title} is a newer version of it.");
                try { SaveTicks([(old.Title, false)]); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Write("ticked.txt could not be saved. " + ex.Message); }
            }
        }
    }

    /// <summary>The ticked plugins, by folder name, one per line.</summary>
    internal static HashSet<string> ReadTicks() =>
        File.Exists(TickFile)
            ? File.ReadAllLines(TickFile).Select(l => l.Trim()).Where(l => l.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase)
            : new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>Saves the ticks of the plugins in the list. Those also start with the next game start.</summary>
    internal static void SaveTicks(IEnumerable<(string Title, bool On)> choice)
    {
        HashSet<string> ticks = ReadTicks();
        foreach ((string title, bool on) in choice)
            _ = on ? ticks.Add(title) : ticks.Remove(title);
        File.WriteAllLines(TickFile, ticks.Order(StringComparer.OrdinalIgnoreCase));
        Write($"Apply: ticked = {(ticks.Count == 0 ? "none" : string.Join(", ", ticks.Order(StringComparer.OrdinalIgnoreCase)))}.");
    }

    private static void LoadAll(PluginHost host)
    {
        PluginSwitch.Init(host);
        Write($"--- Game start, process {Environment.ProcessId}. {(Folder == null ? "No Plugins folder chosen yet." : Directory.Exists(Folder) ? "Reading " + Folder : "Plugins folder not found: " + Folder)}");
        try { PluginDelete.Finish(); }
        catch (Exception ex) { Write("Deleting FAILED: " + ex); }
        HashSet<string> ticks = ReadTicks();
        int started = 0, failed = 0;
        List<Found> all = Scan();
        OnlyNewest(all, ticks);
        foreach (Found p in all)
        {
            (string title, string? dll) = p;
            if (PluginDelete.IsMarked(p))
                Write($"{title}: deleted, still waiting to go to the Recycle Bin.");
            else if (!ticks.Contains(title))
                Write($"{title}: not ticked.");
            else if (dll == null)
                Write($"{title}: no plugin found in this folder, skipped.");
            else if (PluginSwitch.Set(title, dll, on: true, gameStart: true))
                started++;
            else
                failed++;
        }
        Write($"Done: {started} started, {failed} failed.");
    }

    /// <summary>The Harmony this DLL was built with, or null. Reads the file only; runs nothing from it.</summary>
    internal static Version? HarmonyOf(string dll)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(dll));
            MetadataReader md = pe.GetMetadataReader();
            foreach (AssemblyReferenceHandle h in md.AssemblyReferences)
                if (md.GetAssemblyReference(h) is var r && md.GetString(r.Name) == "0Harmony")
                    return r.Version;
        }
        catch (Exception ex) when (ex is BadImageFormatException or InvalidOperationException or IOException or UnauthorizedAccessException) { /* Scan already told */ }
        return null;
    }

    /// <summary>True when the DLL has a class that is an SE2 plugin. Reads the file only; runs nothing from it.</summary>
    private static bool IsPlugin(string dll)
    {
        try
        {
            using var pe = new PEReader(File.OpenRead(dll));
            if (!pe.HasMetadata)
                return false;
            MetadataReader md = pe.GetMetadataReader();
            foreach (TypeDefinitionHandle t in md.TypeDefinitions)
            {
                TypeDefinition type = md.GetTypeDefinition(t);
                if ((type.Attributes & TypeAttributes.Abstract) != 0)
                    continue;
                foreach (InterfaceImplementationHandle i in type.GetInterfaceImplementations())
                {
                    EntityHandle h = md.GetInterfaceImplementation(i).Interface;
                    if (h.Kind != HandleKind.TypeReference)
                        continue;
                    TypeReference r = md.GetTypeReference((TypeReferenceHandle)h);
                    if (md.GetString(r.Name) == "IPlugin" && md.GetString(r.Namespace) == "Keen.VRage.Core.Plugins")
                        return true;
                }
            }
        }
        catch (Exception ex) when (ex is BadImageFormatException or IOException or UnauthorizedAccessException)
        {
            Write($"Could not read {dll}: {ex.Message}");
        }
        return false;
    }

    /// <summary>This run's lines of the log, the newest ones if there are many.</summary>
    internal static List<string> LogOfThisRun(int most)
    {
        string[] all = File.ReadAllLines(Path.Combine(Home, "PluginManager.log"));
        int start = Array.FindLastIndex(all, l => l.Contains($"--- Game start, process {Environment.ProcessId}."));
        return all.Skip(Math.Max(0, start)).TakeLast(most).ToList();
    }

    internal static void Write(string text)
    {
        try
        {
            string log = Path.Combine(Home, "PluginManager.log");
            if (File.Exists(log) && new FileInfo(log).Length > 500_000)
                File.Delete(log);
            File.AppendAllText(log, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}  {text}{Environment.NewLine}");
        }
        catch { /* the log is a help, never a reason to stop the game */ }
    }
}
