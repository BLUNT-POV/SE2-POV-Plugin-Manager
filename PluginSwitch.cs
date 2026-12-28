using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Keen.VRage.Core;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Library.Utils;

namespace SE2POVPluginManager;

/// <summary>
/// Turns plugins on and off while the game runs (user go, 2026-12-25: no relaunching, that is the point of this mod).
/// The game can only add plugins, so off is done here: silence its features, take its Harmony patches out, dispose it.
/// On again starts a new plugin object from the SAME loaded DLL. Not from a second copy: Harmony finds patch methods by the
/// DLL's id, so with two copies it would run the old one's code.
/// </summary>
internal static class PluginSwitch
{
    /// <summary>Extra = not in the game's own plugin list, so the manager disposes it when the game quits.</summary>
    private sealed record Running(IPlugin Plugin, bool Extra);

    private static readonly Dictionary<string, Running> On = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Leftovers = new(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> Waiting = new(StringComparer.OrdinalIgnoreCase);
    private static readonly Dictionary<string, string> Replaced = new(StringComparer.OrdinalIgnoreCase);
    private static PluginHost? _host;

    public static void Init(PluginHost host)
    {
        _host = host;
        LoadHarmony();
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) => new AssemblyName(e.Name).Name == "0Harmony" ? HarmonyDll() : null;
    }

    /// <summary>The game can hold only one Harmony, and a plugin refuses one that is older than it was built with. So the manager
    /// brings a new one and loads it before any plugin (user go, 2026-12-25). The copies in the plugin folders are not used.</summary>
    private static void LoadHarmony()
    {
        string file = Path.Combine(PluginManager.Home, "0Harmony.dll");
        try
        {
            if (HarmonyDll() == null)
                Assembly.LoadFrom(file);
            PluginManager.Write($"Harmony {HarmonyDll()!.GetName().Version} for all plugins.");
        }
        catch (Exception ex)
        {
            PluginProblems.Add(PluginProblems.ListTitle, "0Harmony.dll is missing or damaged. It belongs next to SE2POVPluginManager.dll. Some plugins may not work without it.", ex);
        }
    }

    /// <summary>In plain words when a plugin was built with a newer Harmony than the manager brings, or else null.</summary>
    internal static string? NeedsNewerHarmony(Exception? error)
    {
        for (; error != null; error = error.InnerException)
            if (error is FileLoadException { FileName: { } name } && name.StartsWith("0Harmony, ") && HarmonyDll()?.GetName().Version is { } here
                && new AssemblyName(name).Version is { } wanted && wanted > here)
                return NewerHarmony(wanted, here);
        return null;
    }

    private static string NewerHarmony(Version wanted, Version here) =>
        $"It needs a newer version of Harmony ({wanted.ToString(3)}) than this Plugin Manager has ({here.ToString(3)}). Look for a newer Plugin Manager.";

    /// <summary>The same before it is turned on, from its file.</summary>
    internal static string? NeedsNewerHarmony(string dll) =>
        HarmonyDll()?.GetName().Version is { } here && PluginManager.HarmonyOf(dll) is { } wanted && wanted > here ? NewerHarmony(wanted, here) : null;

    public static bool IsOn(string title) { lock (On) return On.ContainsKey(title); }

    /// <summary>Turned off, but it has no way to stop itself, so parts of it may stay on until the game is quit. Not a failure
    /// (user go, 2026-12-25): the list says it in yellow, no window opens.</summary>
    public static bool MayLinger(string title) { lock (On) return Leftovers.Contains(title); }

    /// <summary>Another version of it ran since the game started. Windows keeps that one loaded, so this one can only start after
    /// a restart (user go, 2026-12-27). Its tick is kept. Not a failure.</summary>
    public static bool NeedsRestart(string title) { lock (On) return Waiting.Contains(title); }

    /// <summary>The newer version that was started instead of this one, or null.</summary>
    public static string? ReplacedBy(string title) { lock (On) return Replaced.GetValueOrDefault(title); }

    public static void SetReplaced(string title, string newer) { lock (On) Replaced[title] = newer; }

    public static bool AnyOn { get { lock (On) return On.Count > 0; } }

    /// <summary>True when the plugin is on and brings its own blocks.</summary>
    public static bool HasBlocks(string title) { lock (On) return On.TryGetValue(title, out Running? r) && PluginPacks.Has(r.Plugin); }

    /// <summary>Engine thread (or game start). Brings one plugin to the wanted state. False = it went wrong, see PluginProblems.</summary>
    public static bool Set(string title, string dll, bool on, bool gameStart = false)
    {
        lock (On)
        {
            Waiting.Remove(title);
            if (on)
                Replaced.Remove(title);
            if (on == On.ContainsKey(title))
                return true;
            try { return on ? Start(title, dll, gameStart) : Stop(title); }
            catch (Exception ex)
            {
                PluginProblems.Add(title, !on ? "It could not be turned off completely. Quit the game to be sure it is off."
                    : NeedsNewerHarmony(ex) ?? (gameStart ? "It could not be started with the game." : "It could not be turned on."), ex);
                return false;
            }
        }
    }

    private static bool Start(string title, string dll, bool gameStart)
    {
        string name = AssemblyName.GetAssemblyName(dll).Name!;
        if (On.FirstOrDefault(r => r.Value.Plugin.GetType().Assembly.GetName().Name == name).Key is { } other)
        {
            PluginProblems.Add(title, $"It was not turned on: {other} is the same plugin, and it is on. Untick one of the two and press Apply.");
            return false;
        }
        if (_host!.Plugins.Any(p => p.GetType().Assembly.GetName().Name == name))
        {
            PluginProblems.Add(title, $"It was not turned on: another copy of it ({name}) is already running.");
            return false;
        }
        if (AppDomain.CurrentDomain.GetAssemblies().Any(a => !a.IsDynamic && a.GetName().Name == name && a.Location.Length > 0
            && !Path.GetFullPath(a.Location).Equals(Path.GetFullPath(dll), StringComparison.OrdinalIgnoreCase)))
        {
            Waiting.Add(title);
            PluginManager.Write($"{title}: another version of it ran since the game started, so it starts with the next game start.");
            return false;
        }
        Assembly assembly = Assembly.LoadFrom(dll);   // the same one again when it ran before
        ResetCore(assembly);
        IPlugin? plugin;
        // The game re-reads all its type lists for every plugin it adds. At start that is normal; in a running game it is only
        // done for a plugin that has types of that kind.
        bool extra = !gameStart && !HasGameTypes(assembly);
        if (extra)
        {
            Type type = assembly.GetTypes().First(t => typeof(IPlugin).IsAssignableFrom(t) && !t.IsAbstract);
            plugin = _host.Add(type);
            _host.Plugins.Remove(plugin);   // when quitting, the game takes back one type list per plugin in its list
        }
        else
        {
            // Not TryAddFromAssembly(path): when that fails, the game shows an error and closes.
            plugin = _host.TryAddFromAssembly(assembly);
        }
        if (plugin == null)
            throw new InvalidOperationException("the game found no plugin in it");
        PluginPacks.Take(_host, plugin, title);
        On[title] = new Running(plugin, extra);
        Leftovers.Remove(title);
        PluginManager.Write($"{title}: {(gameStart ? "started" : "turned ON")} ({Path.GetFileName(dll)}).");
        return true;
    }

    private static bool Stop(string title)
    {
        IPlugin plugin = On[title].Plugin;
        Assembly assembly = plugin.GetType().Assembly;
        int features = SilenceCore(assembly);
        int patches = HarmonyDll() == null ? 0 : RemovePatches(assembly);
        On.Remove(title);
        PluginPacks.Drop(plugin);
        _host!.Plugins.Remove(plugin);
        (plugin as IDisposable)?.Dispose();
        PluginManager.Write($"{title}: turned OFF ({features} features, {patches} patches taken out{(plugin is IDisposable ? "" : ", it has no way to stop itself")}).");
        if (plugin is not IDisposable)
            Leftovers.Add(title);
        return true;
    }

    /// <summary>The game is closing: stop the plugins it does not know about.</summary>
    public static void Shutdown()
    {
        lock (On)
            foreach (Running r in On.Values.Where(r => r.Extra))
                try { (r.Plugin as IDisposable)?.Dispose(); }
                catch (Exception ex) { PluginManager.Write("Closing: " + ex.Message); }
    }

    /// <summary>How many changes the plugin has in the game now (most put them in a few seconds after their start).</summary>
    public static int PatchCount(string title)
    {
        lock (On)
            return On.TryGetValue(title, out Running? r) && HarmonyDll() != null ? PatchesOf(r.Plugin.GetType().Assembly).Count : 0;
    }

    private static bool HasGameTypes(Assembly a) => a.GetCustomAttributesData().Any(d => d.AttributeType.Name == "IndexMetadataAttribute");

    // ---- Harmony. NoInlining: without Harmony (its file is missing) these do not run, so its types are not looked up before.

    private static Assembly? HarmonyDll() => AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(a => a.GetName().Name == "0Harmony");

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static List<(MethodBase Target, MethodInfo Patch)> PatchesOf(Assembly assembly)
    {
        var found = new List<(MethodBase, MethodInfo)>();
        foreach (MethodBase target in Harmony.GetAllPatchedMethods().ToList())
            if (Harmony.GetPatchInfo(target) is { } info)
                foreach (Patch p in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers))
                    if (p.PatchMethod?.Module.Assembly == assembly)
                        found.Add((target, p.PatchMethod));
        return found;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int RemovePatches(Assembly assembly)
    {
        var harmony = new Harmony("se2pov.pluginmanager");
        var patches = PatchesOf(assembly);
        foreach (var (target, patch) in patches)
            harmony.Unpatch(target, patch);
        int left = PatchesOf(assembly).Count;
        if (left > 0)
            throw new InvalidOperationException($"{left} of {patches.Count} patches are still in the game");
        return patches.Count;
    }

    // ---- SE2Core, the shared base of the user's mods (and of everyone who uses the prototype skill). Other plugins skip this.

    private const BindingFlags Statics = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>Off: its leftover screen handlers all ask "is my feature on?" first, so they do nothing from now on.</summary>
    private static int SilenceCore(Assembly assembly)
    {
        if (assembly.GetType("SE2Core.Feature") is not { } feature || feature.GetField("Defined", Statics)?.GetValue(null) is not IEnumerable all)
            return 0;
        int n = 0;
        foreach (object f in all)
        {
            feature.GetProperty("On")!.SetValue(f, false);
            n++;
        }
        return n;
    }

    /// <summary>On again: empty its lists of features and hooks, as after a fresh load. Otherwise every hook goes in twice.</summary>
    private static void ResetCore(Assembly assembly)
    {
        if (assembly.GetType("SE2Core.Feature") is not { } feature)
            return;
        foreach (string list in new[] { "Defined", "PatchOwners", "Guarded", "Unattributed" })
        {
            object? o = feature.GetField(list, Statics)?.GetValue(null);
            if (o == null)
                throw new MissingFieldException("SE2Core.Feature", list);
            o.GetType().GetMethod("Clear", Type.EmptyTypes)!.Invoke(o, null);
        }
    }
}
