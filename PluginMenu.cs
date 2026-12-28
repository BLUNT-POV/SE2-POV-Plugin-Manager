using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Keen.Game2.Client.UI.Menu;
using Keen.Game2.Client.UI.Menu.MainMenu;
using Keen.VRage.Core;
using Keen.VRage.Core.EngineComponents;
using Keen.VRage.Library.Utils;
using Keen.VRage.UI.EngineComponents;
using Keen.VRage.UI.Screens;

namespace SE2POVPluginManager;

/// <summary>
/// Step 2 (user go, 2026-12-25): the yellow folder button on the main menu beside Workshop, with the words Plugin Manager, which opens
/// the tick list. The only file here that touches the game's menu. If a game update breaks it, the ticked plugins still start.
/// </summary>
internal static class PluginMenu
{
    private static readonly ConditionalWeakTable<StackPanel, object> Watched = new();
    private static Timer? _wait;

    /// <summary>The plugin is created long before the menu exists, so wait for the game's window, then watch for the menu.</summary>
    public static void Start() => _wait = new Timer(_ => TryInstall(), null, 500, 500);

    private static void TryInstall()
    {
        try
        {
            if (!Ready())
                return;
            if (Interlocked.Exchange(ref _wait, null) is not { } timer)
                return;
            timer.Dispose();
            Dispatcher.UIThread.Post(() => Guard("menu", Install));
        }
        catch (Exception ex)
        {
            Interlocked.Exchange(ref _wait, null)?.Dispose();
            PluginManager.Write("Menu button NOT possible: " + ex);
        }
    }

    // On its own, so the game's types are only looked up inside the try above.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool Ready() => VRageCore.HasValue && Window() != null;

    private static Window? Window() =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    private static void Install()
    {
        Control.LoadedEvent.AddClassHandler<GameMenu>((menu, _) => Guard("menu", () => Watch(menu)));
        // In case the menu was already on screen.
        foreach (GameMenu menu in Window()!.GetVisualDescendants().OfType<GameMenu>().ToList())
            Watch(menu);
        PluginManager.Write("Menu: waiting for the main menu.");
    }

    /// <summary>The game empties and refills the button column every time the menu shows, so add ours after every refill.</summary>
    private static void Watch(GameMenu menu)
    {
        if (menu.DataContext is not MainMenuScreenViewModel)
            return;   // the Esc menu in a world uses the same control
        StackPanel? column = menu.GetVisualDescendants().OfType<StackPanel>().FirstOrDefault(p => p.Name == "PART_ButtonsPanel");
        if (column == null)
        {
            PluginManager.Write("Menu button NOT added: the button column was not found.");
            return;
        }
        if (Watched.TryAdd(column, column))
        {
            bool queued = false;
            column.Children.CollectionChanged += (_, _) =>
            {
                if (queued)
                    return;
                queued = true;
                Dispatcher.UIThread.Post(() => { queued = false; Guard("button", () => AddButton(menu, column)); });
            };
        }
        AddButton(menu, column);
    }

    private const double ButtonWidth = 340;   // the folder and the words Plugin Manager (user 2026-12-27; was Plugins, 220)
    private static bool _logged;

    private static void AddButton(GameMenu menu, StackPanel column)
    {
        if (menu.DataContext is not MainMenuScreenViewModel model)
            return;
        string name = model.GameMenu.Workshop.TextId.String;
        Button? workshop = column.Children.OfType<Button>().FirstOrDefault(b => b.Name == name);
        if (workshop == null)
            return;   // being refilled, or ours is already there (Workshop then sits in our row)

        var folder = new Button
        {
            Name = "PluginManagerButton",
            Classes = { "Menu", "FixedSize" },   // the menu's own look, for a small button
            Width = ButtonWidth,
            Height = 67,
            Padding = new Thickness(0),
            // AccessText is what the game's own menu buttons put their word in. A plain TextBlock gets the game's small grey
            // text style instead of the button's size and colour (seen in game 2026-12-25).
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 10,
                Children = { FolderIcon(), new Avalonia.Controls.Primitives.AccessText { Text = "Plugin Manager", VerticalAlignment = VerticalAlignment.Center } },
            },
            HorizontalAlignment = HorizontalAlignment.Left,
            // Right of Workshop, sticking out of the column: the column keeps its width, so nothing else in the menu moves.
            Margin = new Thickness(328, 0, -8 - ButtonWidth, 0),
        };
        folder.Click += (_, _) => Guard("list", OpenList);

        int at = column.Children.IndexOf(workshop);
        column.Children.RemoveAt(at);
        column.Children.Insert(at, new Panel { Width = 320, Height = 67, Children = { workshop, folder } });
        // The main menu is back: something may have failed at game start or in the last world.
        Dispatcher.UIThread.Post(() => Guard("problems", ShowProblems), DispatcherPriority.Background);
        if (_logged)
            return;
        _logged = true;
        PluginManager.Write("Menu: folder button added beside Workshop.");
    }

    /// <summary>UI thread. Shows what went wrong since the last time, if anything did.</summary>
    internal static void ShowProblems()
    {
        if (PluginProblems.AnyUnshown)
            ShowProblems(PluginProblems.TakeUnshown());
    }

    internal static void ShowProblems(List<PluginProblems.Problem> problems)
    {
        PluginProblemScreen.Next = problems;
        EngineComponent.Get<UIEngineComponent>().ScreenManager.CreateAndAddScreen<PluginProblemScreen>(new PluginListModel());
        PluginManager.Write($"Problem window opened: {string.Join(", ", problems.Select(p => p.Title))}.");
    }

    private static void OpenList()
    {
        IScreenManager screens = EngineComponent.Get<UIEngineComponent>().ScreenManager;
        screens.CreateAndAddScreen<PluginListScreen>(new PluginListModel());
        PluginManager.Write("Menu: plugin list opened.");
    }

    /// <summary>UI thread. Turns one plugin off before it is deleted. The check puts its own answer here.</summary>
    internal static Action<PluginManager.Found, Action> TurnOff = (plugin, done) => Apply([(plugin, false)], done);
    internal static Action<PluginManager.Found, Action> TurnOn = (plugin, done) => Apply([(plugin, true)], done);

    /// <summary>UI thread. Saves the ticks, turns the plugins on and off on the engine thread, and reports back on the UI
    /// thread once the new ones have put their changes in the game (or after 10 seconds).</summary>
    internal static void Apply(List<(PluginManager.Found Plugin, bool On)> wanted, Action done)
    {
        foreach (var w in wanted)
            PluginProblems.Clear(w.Plugin.Title);
        try
        {
            PluginManager.SaveTicks(wanted.Select(w => (w.Plugin.Title, w.On)));
        }
        catch (Exception ex)
        {
            PluginProblems.Add(PluginProblems.ListTitle, "Your choice could not be saved. It counts now, but not for the next game start.", ex);
        }
        Singleton<VRageCore>.Instance.UpdateQueue.Enqueue(() =>
        {
            var started = new List<string>();
            var blocks = new List<string>();   // plugins with their own blocks that were switched
            foreach (var (plugin, on) in wanted.OrderBy(w => w.On))   // off first
            {
                bool wasOn = PluginSwitch.IsOn(plugin.Title), hadBlocks = PluginSwitch.HasBlocks(plugin.Title);
                if (PluginSwitch.Set(plugin.Title, plugin.Dll!, on) && on && !wasOn)
                    started.Add(plugin.Title);
                if (hadBlocks != PluginSwitch.HasBlocks(plugin.Title))
                    blocks.Add(plugin.Title);
            }
            Func<bool> refreshed = () => true;
            if (blocks.Count > 0)
            {
                try { refreshed = PluginPacks.Refresh(); }
                catch (Exception ex)
                {
                    foreach (string t in blocks)
                        PluginProblems.Add(t, PluginSwitch.IsOn(t)
                            ? "Its block could not be added. The plugin is on, but its block won't be in your world."
                            : "The plugin is off, but its block may still be in your world until you quit the game.", ex);
                }
            }
            Dispatcher.UIThread.Post(() => WaitFor(started, refreshed, () => Guard("applied", done)));
        });
    }

    private static void WaitFor(List<string> started, Func<bool> refreshed, Action done)
    {
        int tries = 0;
        var last = started.ToDictionary(t => t, _ => 0);
        DispatcherTimer.Run(() =>
        {
            bool ready = true;
            Guard("wait", () =>
            {
                ready = refreshed();
                foreach (string t in started)
                {
                    int now = PluginSwitch.PatchCount(t);
                    ready &= now > 0 && now == last[t];   // the same twice in a row: all of them are in
                    last[t] = now;
                }
            });
            if (!ready && ++tries < 20)
                return true;
            if (started.Count > 0)
                PluginManager.Write($"Apply: {string.Join(", ", started)} {(ready ? "ready" : "made no changes to the game yet")}.");
            done();
            return false;
        }, TimeSpan.FromSeconds(0.5));
    }

    /// <summary>The user's pick: the drawn folder from the game's own Avalonia theme, colour #DCB67A. Drawn 2.5 x its 16 px size.</summary>
    internal static Control FolderIcon(double scale = 2.5)
    {
        Avalonia.Controls.Shapes.Path Shape(string data, uint colour) => new()
        {
            Data = Geometry.Parse("F1 " + Regex.Replace(data, @"\d+(\.\d+)?",
                m => (double.Parse(m.Value, CultureInfo.InvariantCulture) * scale).ToString("0.###", CultureInfo.InvariantCulture))),
            Fill = new SolidColorBrush(Color.FromUInt32(colour)),
        };
        return new Canvas
        {
            Width = 15 * scale,
            Height = 15 * scale,
            IsHitTestVisible = false,
            Children =
            {
                Shape("M13.496,4L10,4 9.992,4 8.992,2 1.5,2C1.225,2,1,2.224,1,2.5L1,12.5C1,12.776,1.225,13,1.5,13L13.496,13C13.773,13,13.996,12.776,13.996,12.5L13.996,4.5C13.996,4.224,13.773,4,13.496,4z", 0xFFDCB67A),
                Shape("M2,3L8.374,3 8.874,4 2,4z", 0xFFEFEFF0),
            },
        };
    }

    internal static void Guard(string what, Action action)
    {
        try { action(); }
        catch (Exception ex) { PluginManager.Write($"Menu ({what}) error: {ex}"); }
    }
}

/// <summary>A normal game window, so Esc closes the list and does not reach the menu (where Esc asks to quit the game).</summary>
internal sealed class PluginListModel : ScreenViewModel
{
    public PluginListModel()
    {
        AllowsInputFromLowerScreens = false;
        InitializeInputContext();
    }
}

