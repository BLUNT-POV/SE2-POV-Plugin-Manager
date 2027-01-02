using System.Reflection;
using System.Runtime.CompilerServices;
using Keen.Game2.Simulation.RuntimeSystems.CoreScenes;
using Keen.Game2.Simulation.RuntimeSystems.GameData;
using Keen.VRage.Core;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Core.Plugins;
using Keen.VRage.Core.Project;
using Keen.VRage.Library.Utils;

namespace SE2POVPluginManager;

/// <summary>
/// Plugins that bring their own blocks (user go, 2026-12-25; first one: Flora Controller). Such a plugin hands the game a content
/// pack while the game starts (PluginHost.OnBeforeProjectsLoaded), and the game then keeps it until it is closed. The manager
/// takes that offer over and adds the pack each time a world loads, so it is there only while the plugin is on.
/// The plugin itself does not change, and works the same without the manager.
/// </summary>
internal static class PluginPacks
{
    private static readonly Dictionary<IPlugin, (string Title, Action<List<VRageProject>> Give)> Offers = new();
    private static ProjectManagerEngineComponent? _projects;
    private static Timer? _wait;
    private static int _asking, _tries;

    /// <summary>Right after a plugin was created: take its offer out of the game's event.</summary>
    public static void Take(PluginHost host, IPlugin plugin, string title)
    {
        FieldInfo? field = typeof(PluginHost).GetField("OnBeforeProjectsLoaded", BindingFlags.Instance | BindingFlags.NonPublic);
        if (field == null)
        {
            PluginManager.Write($"{title}: blocks can only be added at game start (the game changed).");
            return;
        }
        if (field.GetValue(host) is not Action<List<VRageProject>> all)
            return;
        Action<List<VRageProject>>? own = null, others = null;
        foreach (Action<List<VRageProject>> one in all.GetInvocationList())
        {
            if (one.Method.Module.Assembly == plugin.GetType().Assembly)
                own += one;
            else
                others += one;
        }
        if (own == null)
            return;
        field.SetValue(host, others);
        lock (Offers)
            Offers[plugin] = (title, own);
        PluginManager.Write($"{title}: brings its own blocks, added when a world loads.");
    }

    /// <summary>Returns true when the plugin had blocks of its own.</summary>
    public static bool Drop(IPlugin plugin) { lock (Offers) return Offers.Remove(plugin); }

    public static bool Has(IPlugin plugin) { lock (Offers) return Offers.ContainsKey(plugin); }

    /// <summary>Game start. The engine and its project manager come up a few seconds later, so keep asking until they are there
    /// (asking once, at the first sign of the engine, was too early: seen in game 2026-12-25).</summary>
    public static void Start() => _wait = new Timer(_ => Ask(), null, 250, 250);

    private static void Ask()
    {
        try
        {
            if (!EngineUp() || Interlocked.Exchange(ref _asking, 1) != 0)
                return;
            Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
            {
                try { Listen(); }
                catch (Exception ex)
                {
                    if (++_tries == 400)   // well over a minute
                    {
                        PluginManager.Write("Blocks of plugins can NOT be added: " + ex);
                        StopAsking();
                    }
                }
                Interlocked.Exchange(ref _asking, 0);
            });
        }
        catch (Exception ex)
        {
            PluginManager.Write("Blocks of plugins can NOT be added: " + ex);
            StopAsking();
        }
    }

    // On its own, so the game's types are only looked up inside the try above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool EngineUp() => VRageCore.HasValue;

    private static void StopAsking() => Interlocked.Exchange(ref _wait, null)?.Dispose();

    /// <summary>Engine thread. Throws while the engine is not ready.</summary>
    private static void Listen()
    {
        if (_projects != null)
            return;
        ProjectManagerEngineComponent projects = EngineComponent.Get<ProjectManagerEngineComponent>()
            ?? throw new InvalidOperationException("no project manager yet");
        projects.OnProjectPushStarted += Add;
        _projects = projects;
        StopAsking();
        PluginManager.Write("Blocks: ready to add them to worlds.");
        bool late;
        lock (Offers)
            late = Offers.Count > 0;
        if (late)
            PluginMenu.Guard("blocks", () => RefreshIfPrepared());
    }

    private static void RefreshIfPrepared()
    {
        // Normally the game has not prepared a world this early, and may not have its world loader yet.
        if (_projects!.Entity.Scene?.UserObject is GameCoreScene { GameServer: null, GameClient: null } core && core.Entities.Any(e => e.TryGet<GameDataLoaderComponent>() != null))
            Refresh();
    }
    /// <summary>Engine thread. The game is about to load the content of a world.</summary>
    private static void Add(ProjectsPushInfo info) => PluginMenu.Guard("blocks", () =>
    {
        (string Title, Action<List<VRageProject>> Give)[] offers;
        lock (Offers)
            offers = Offers.Values.ToArray();
        foreach (var (title, give) in offers)
        {
            var packs = new List<VRageProject>();
            Exception? error = null;
            try { give(packs); }
            catch (Exception ex) { error = ex; }
            if (packs.Count == 0)
                PluginProblems.Add(title, "Its block could not be added. The plugin is on, but its block is not in your world. Leave the world without saving.",
                    error ?? new InvalidOperationException("the plugin gave no block; its own log may say why"));
            foreach (VRageProject pack in packs)
            {
                // An older world can name this pack as a mod it needs (Flora before v1.0). The game would look for it in its own
                // folders, not find it and refuse the world. We bring it here, so the game must not look for it (user go, 2027-01-02).
                if (info.RequiredProjects.Remove(pack.Data.ProjectID))
                    PluginManager.Write($"World: asks for {pack.Data.Name}, {title} brings it.");
                if (info.ResolvedProjects.Contains(pack) || _projects!.LoadedProjects.Contains(pack))
                    continue;
                info.ResolvedProjects.Add(pack);
                PluginManager.Write($"World: blocks of {pack.Data.Name} added.");
            }
        }
    });

    /// <summary>Engine thread, main menu. The game prepares a world's content ahead, and reuses it for the next world with the
    /// same mods. Throw that away, so the next world gets the blocks of the plugins that are on now. Returns "is it done?".</summary>
    public static Func<bool> Refresh()
    {
        if (_projects?.Entity.Scene?.UserObject is not GameCoreScene core)
            throw new InvalidOperationException("the game's world loader was not found");
        if (core.GameServer != null || core.GameClient != null)
            throw new InvalidOperationException("a world is open");
        var loader = core.Single<GameDataLoaderComponent>();
        if (!loader.WorldDataPreload)
            return () => true;
        var task = loader.UnloadWorldData();
        PluginManager.Write("World: prepared content dropped, the next world loads it again.");
        return () => task.IsCompleted;
    }
}
