using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.VisualTree;
using Keen.VRage.UI.Screens;
using SixLabors.ImageSharp.Processing;
using Pixels = SixLabors.ImageSharp.Image<SixLabors.ImageSharp.PixelFormats.Rgba32>;

namespace SE2POVPluginManager;

/// <summary>
/// The full-size Plugins window in the style of the game's Workshop (user go, 2026-12-25): a scrolling list, one line per installed
/// plugin with tick, small picture and name, a search box, Apply and Close. Same size as Workshop's: 1920 x 1080, in the middle.
/// </summary>
public sealed class PluginListScreen : ScreenView
{
    private const int PictureWidth = 92, PictureHeight = 52;   // shown at half size, so it stays sharp on large screens
    internal static readonly IBrush RowLine = new SolidColorBrush(Color.FromRgb(48, 54, 64));
    private static readonly IBrush Even = new SolidColorBrush(Color.FromRgb(20, 22, 26)), Odd = new SolidColorBrush(Color.FromRgb(27, 30, 35));

    /// <summary>Every second line a little lighter.</summary>
    internal static IBrush Stripe(int line) => line % 2 == 0 ? Even : Odd;

    private sealed record Card(PluginManager.Found Plugin, Border View, CheckBox Box, Action ShowState, Action<PluginFinder.News?> SetNews, Control Trash, Control Undo, Look Look)
    {
        public bool Usable => Plugin.Dll != null && !PluginDelete.IsMarked(Plugin);
    }

    /// <summary>How a line looks (user go, 2026-12-27): striped, a little lighter under the mouse, yellow when clicked, and red with an
    /// X in its box while the window asks about deleting it.</summary>
    private sealed class Look
    {
        private static IBrush Rgb(byte r, byte g, byte b) => new SolidColorBrush(Color.FromRgb(r, g, b));
        internal static readonly IBrush Red = Rgb(240, 72, 62), Gold = Rgb(0xDC, 0xB6, 0x7A);
        private static readonly IBrush SoftRed = Rgb(140, 36, 34), DarkRed = Rgb(66, 20, 22), Clicked = Rgb(58, 51, 36);

        public readonly Border Edge = new() { BorderThickness = new Thickness(2) }, Soft = new() { BorderThickness = new Thickness(2) };
        public readonly Border Side = new() { Width = 4, Background = Gold, HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };
        public readonly Border Cross = new()   // over the tick, so the tick itself stays as it is
        {
            Width = 32,
            Height = 32,
            Background = Rgb(20, 22, 26),
            BorderBrush = Red,
            BorderThickness = new Thickness(2),
            CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
            Child = new Avalonia.Controls.Shapes.Path
            {
                Data = Geometry.Parse("F1 M2,0L8,6 14,0 16,2 10,8 16,14 14,16 8,10 2,16 0,14 6,8 0,2z"),
                Fill = Red,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        public IBrush Plain = Even;
        public bool Mouse, Selected, Asked, Deleted;

        /// <summary>The whole line, with this inside.</summary>
        public Border Line(Grid inside)
        {
            inside.Margin = new Thickness(10, 2);   // with the two edges: 14 and 6
            Soft.Child = inside;
            Edge.Child = Soft;
            var view = new Border { Background = Brushes.Transparent, Child = new Panel { Children = { Edge, Side } } };
            void Over(bool mouse)
            {
                Mouse = mouse;
                Paint();
            }
            view.PointerEntered += (_, _) => Over(true);
            view.PointerExited += (_, _) => Over(false);
            return view;
        }

        public void Paint()
        {
            IBrush back = Asked ? DarkRed : Selected ? Clicked : Mouse ? PluginFinder.Lit : Plain;
            Edge.Background = Soft.Background = back;
            Edge.BorderBrush = Asked ? Red : back;
            Soft.BorderBrush = Asked ? SoftRed : back;
            Side.IsVisible = Selected && !Asked;
            Cross.IsVisible = Asked || Deleted;
        }
    }

    /// <summary>The grey line of a deleted plugin that can still be put back.</summary>
    private sealed record GoneLine(PluginDelete.Gone Gone, Border View, Control Restore, Look Look);

    private const string Help = "New plugin? Unzip it into its own folder in there, open this window again, tick it and press Apply.";

    public PluginListScreen() => Content = Build(null);

    /// <summary>The whole window. Built again when another Plugins folder was chosen; say = what to tell at the bottom then.</summary>
    private Control Build(string? say)
    {
        var white = new SolidColorBrush(Colors.White);
        var grey = new SolidColorBrush(Color.FromRgb(170, 178, 188));
        var line = new SolidColorBrush(Color.FromArgb(64, 255, 255, 255));

        var note = new TextBlock
        {
            Text = say ?? "",
            FontSize = 16,
            Foreground = grey,
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };

        List<PluginManager.Found> plugins = PluginManager.Scan();
        HashSet<string> ticked = PluginManager.ReadTicks();
        Card NewCard(PluginManager.Found p, bool tick) => MakeCard(p, tick, () => note.Text = "Not applied yet. Press Apply.");
        List<Card> cards = plugins.Select(p => NewCard(p, ticked.Contains(p.Title))).ToList();
        List<GoneLine> gone = [];   // below the others
        bool restorable = PluginDelete.CanRestore().Count > 0;
        if (say == null && (cards.Count > 0 || restorable))
            note.Text = Help;

        // The manager's own update, at the top after the tabs (the user's place for it, 2026-12-27).
        string? ownPage = null;
        var ownText = new TextBlock { FontSize = 17, Foreground = PluginFinder.Yellow, TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center };
        var ownUpdate = new Border { Background = Brushes.Transparent, Padding = new Thickness(12, 8), IsVisible = false, VerticalAlignment = VerticalAlignment.Center, Child = ownText };
        ownUpdate.PointerPressed += (_, _) => PluginMenu.Guard("own update", () =>
        {
            if (ownPage != null)
                OpenPage(ownPage);
        });
        PluginFinder.GetList(list =>   // updates and old files; without internet these are only left out
        {
            if (list == null)
                return;
            foreach (Card c in cards)
                c.SetNews(PluginFinder.About(c.Plugin.Title, list));
            if (PluginFinder.OwnUpdate(list) is not { } newer)
                return;
            ownPage = newer.Page;
            ownText.Text = $"Update available: {newer.Version}. Click to open the page.";
            ownUpdate.IsVisible = true;
        });

        StackPanel wall = Lines();
        wall.Children.AddRange(cards.Select(c => c.View));
        void Stripes()
        {
            int n = 0;
            foreach (Look l in cards.Where(c => c.View.IsVisible).Select(c => c.Look).Concat(gone.Where(g => g.View.IsVisible).Select(g => g.Look)))
            {
                l.Plain = Stripe(n++);
                l.Paint();
            }
        }
        // One line at a time is yellow.
        void Select(Look? chosen)
        {
            foreach (Look l in cards.Select(c => c.Look).Concat(gone.Select(g => g.Look)))
            {
                l.Selected = l == chosen;
                l.Paint();
            }
        }
        void Selectable(Control view, Look look) =>
            view.AddHandler(InputElement.PointerPressedEvent, (_, _) => PluginMenu.Guard("select", () =>
            {
                if (view.Parent != null)   // a line that just went, by Restore, no longer counts
                    Select(look);
            }), RoutingStrategies.Bubble, handledEventsToo: true);
        var empty = new TextBlock { Text = "No plugin with that name.", FontSize = 17, Foreground = white, IsVisible = false };

        TextBox search = SearchBox();
        void Search()
        {
            string[] words = (search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            bool Fits(string title) => words.All(w => title.Contains(w, StringComparison.OrdinalIgnoreCase));
            foreach (Card c in cards)
                c.View.IsVisible = Fits(c.Plugin.Title);
            foreach (GoneLine g in gone)
                g.View.IsVisible = Fits(g.Gone.Title);
            Stripes();
            empty.IsVisible = words.Length > 0 && cards.All(c => !c.View.IsVisible) && gone.All(g => !g.View.IsVisible);
        }
        search.TextChanged += (_, _) => PluginMenu.Guard("search", Search);

        // Every player chooses their own Plugins folder (user, 2026-12-25: no default).
        Button choose = MenuButton("Choose folder");
        choose.Width = 170;
        choose.Click += (_, _) => PluginMenu.Guard("choose folder", () =>
        {
            choose.IsEnabled = false;   // one search at a time
            FolderPicker.Open(PluginManager.Folder, (picked, error) =>
            {
                choose.IsEnabled = true;
                if (error != null)
                {
                    PluginManager.Write("Folder search FAILED: " + error);
                    note.Text = "The folder search could not be opened.";
                }
                else if (picked != null && Path.GetPathRoot(picked) == picked)
                    note.Text = "That is a whole drive. Choose or make a folder on it.";
                else if (picked != null)
                {
                    bool saved = PluginManager.SetFolder(picked);
                    Content = Build((saved ? "Folder saved." : "The folder could not be saved, so it only counts until you quit the game.")
                        + (PluginSwitch.AnyOn ? " Plugins that are already on keep running until you quit the game." : "")
                        + (PluginManager.Scan().Count > 0 ? " Tick the plugins you want, then press Apply." : ""));
                }
            });
        });
        Control fixedTop, middle;
        if (cards.Count > 0 || restorable)
        {
            Control icon = PluginMenu.FolderIcon(1.6);
            icon.Margin = new Thickness(26, 0, 12, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            var path = new TextBlock { Text = PluginManager.Folder, FontSize = 17, Foreground = white, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"), Children = { search, icon, path, choose } };
            for (int i = 0; i < row.Children.Count; i++)
                Grid.SetColumn(row.Children[i], i);
            fixedTop = row;
            middle = new Panel();
        }
        else
        {
            fixedTop = new Panel();
            middle = Welcome(choose, white, grey);
        }

        Button apply = MenuButton("Apply"), close = MenuButton("Close");
        apply.IsEnabled = cards.Any(c => c.Usable);
        apply.IsVisible = cards.Count > 0;
        // While something is applied or deleted, nothing else can be started.
        void Busy(bool busy)
        {
            foreach (GoneLine g in gone)
                g.Restore.IsEnabled = !busy;
            choose.IsEnabled = !busy;
            apply.IsEnabled = !busy && cards.Any(c => c.Usable);
            foreach (Card c in cards)
            {
                c.Box.IsEnabled = !busy && c.Usable;
                c.Trash.IsEnabled = c.Undo.IsEnabled = !busy;
                c.ShowState();
            }
        }
        apply.Click += (_, _) => PluginMenu.Guard("apply", () =>
        {
            // All of them, also the ones the search hides.
            var wanted = cards.Where(c => c.Usable).Select(c => (c.Plugin, On: c.Box.IsChecked == true)).ToList();
            Busy(true);
            note.Text = "Applying...";
            PluginMenu.Apply(wanted, () =>
            {
                Busy(false);
                note.Text = PluginProblems.AnyUnshown
                    ? "Not everything could be applied."
                    : cards.FirstOrDefault(c => PluginSwitch.NeedsRestart(c.Plugin.Title)) is { } waits
                    ? $"Saved. Quit the game and start it again to use {waits.Plugin.Title}."
                    : "Applied and saved. Your choice is kept for the next game start too. Close this and press Continue.";
                PluginMenu.ShowProblems();
            });
        });
        close.Click += (_, _) => PluginMenu.Guard("close", Dispose);

        // Delete and Undo (user go, 2026-12-27).
        var over = new Panel();   // the question comes in here, over the whole window
        void Delete(Card c)
        {
            string title = c.Plugin.Title;
            bool wasOn = PluginSwitch.IsOn(title);
            void Say(string text)
            {
                c.Look.Asked = false;
                c.Look.Paint();
                Busy(false);
                note.Text = text;
                PluginMenu.ShowProblems();
            }
            void Failed(Exception ex)
            {
                PluginManager.Write($"{title}: NOT deleted. {ex}");
                Say($"{title} could not be deleted.");
            }
            // First off and unticked, then the folder.
            void Folder()
            {
                try
                {
                    c.Box.IsChecked = false;
                    if (PluginDelete.InUse(c.Plugin))
                    {
                        PluginDelete.SetMark(c.Plugin, wasOn);
                        Select(null);   // grey from now on
                        Say($"{title} is deleted. Its folder goes to the Recycle Bin at the next game start. Until then, Undo brings it back."
                            + (PluginSwitch.MayLinger(title) ? " Parts of it may stay on until you quit the game." : ""));
                        return;
                    }
                    PluginDelete.Send(c.Plugin, wasOn, r =>
                    {
                        if (r != PluginDelete.Result.Done)
                        {
                            Say(r == PluginDelete.Result.NoBin
                                ? $"{title} was not deleted: its drive has no Recycle Bin, and nothing is deleted for good here. You can delete its folder in Windows."
                                : $"{title} could not be deleted. A program may have one of its files open.");
                            return;
                        }
                        PluginProblems.Clear(title);
                        cards.Remove(c);
                        wall.Children.Remove(c.View);
                        ShowGone();
                        bool line = gone.Any(g => g.Gone.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
                        string text = $"{title} is in the Recycle Bin. " + (line ? "Until you empty it, Restore brings the plugin back." : "You can restore it from there.");
                        Say(text);
                        if (cards.Count + gone.Count == 0)
                            Content = Build(text);
                    });
                }
                catch (Exception ex) { Failed(ex); }
            }
            Busy(true);
            note.Text = "Deleting...";
            try
            {
                if (wasOn)
                    PluginMenu.TurnOff(c.Plugin, Folder);
                else
                {
                    PluginManager.SaveTicks([(title, false)]);
                    Folder();
                }
            }
            catch (Exception ex) { Failed(ex); }
        }
        // After Undo and Restore: on again when it was on.
        void Back(Card c, bool on)
        {
            string title = c.Plugin.Title;
            if (!on)
            {
                Busy(false);
                note.Text = $"{title} is back in your list, turned off. To use it, tick it and press Apply.";
                return;
            }
            c.Box.IsChecked = true;
            Busy(true);
            note.Text = $"{title} is back. Turning it on...";
            PluginMenu.TurnOn(c.Plugin, () =>
            {
                Busy(false);
                note.Text = PluginSwitch.IsOn(title) ? $"{title} is back and on." : PluginSwitch.NeedsRestart(title)
                    ? $"{title} is back. Quit the game and start it again to use it." : $"{title} is back, but could not be turned on.";
                PluginMenu.ShowProblems();
            });
        }
        void Restore(GoneLine line)
        {
            string? no = PluginDelete.Restore(line.Gone);
            ShowGone();   // its line goes, also when it is no longer in the bin
            if (no != null)
            {
                note.Text = no;
                return;
            }
            if (PluginManager.Scan().FirstOrDefault(p => p.Title.Equals(line.Gone.Title, StringComparison.OrdinalIgnoreCase)) is not { } found)
                return;
            Card c = NewCard(found, false);
            int at = cards.TakeWhile(o => StringComparer.OrdinalIgnoreCase.Compare(o.Plugin.Title, found.Title) < 0).Count();
            cards.Insert(at, c);
            wall.Children.Insert(at, c.View);
            Wire(c);
            apply.IsVisible = true;
            Search();
            Select(c.Look);
            Back(c, line.Gone.On && c.Usable);
            PluginFinder.GetList(list =>
            {
                if (list != null)
                    c.SetNews(PluginFinder.About(found.Title, list));
            });
        }
        void ShowGone()
        {
            foreach (GoneLine g in gone)
                wall.Children.Remove(g.View);
            gone.Clear();
            foreach (PluginDelete.Gone g in PluginDelete.CanRestore())
            {
                GoneLine line = MakeGone(g);
                Selectable(line.View, line.Look);
                line.Restore.PointerPressed += (_, e) => PluginMenu.Guard("restore", () =>
                {
                    e.Handled = true;
                    Restore(line);
                });
                gone.Add(line);
                wall.Children.Add(line.View);
            }
            Search();
        }
        void Wire(Card c)
        {
            Selectable(c.View, c.Look);
            c.Trash.PointerPressed += (_, e) => PluginMenu.Guard("trash", () =>
            {
                e.Handled = true;
                if (PluginDelete.Refuse(c.Plugin) is { } no)
                {
                    note.Text = $"{c.Plugin.Title} can't be deleted here. {no}";
                    return;
                }
                Select(c.Look);
                c.Look.Asked = true;
                c.Look.Paint();
                over.Children.Add(Question(c.Plugin, c.View, over, white, grey, yes =>
                {
                    over.Children.Clear();
                    if (yes)
                    {
                        Delete(c);
                        return;
                    }
                    c.Look.Asked = false;
                    c.Look.Paint();
                }));
            });
            c.Undo.PointerPressed += (_, e) => PluginMenu.Guard("undo", () =>
            {
                e.Handled = true;
                bool on = PluginDelete.Undo(c.Plugin);
                c.ShowState();
                Back(c, on);
            });
        }
        foreach (Card c in cards)
            Wire(c);
        ShowGone();

        // Two tabs: what is installed, and the public list to find more (user go, 2026-12-25).
        Grid mine = Body(fixedTop, null, wall, empty);
        Grid.SetRowSpan(middle, 3);
        mine.Children.Add(middle);
        var finder = new PluginFinder();
        var reminder = new TextBlock
        {
            Text = PluginFinder.Reminder,
            FontSize = 16,
            Foreground = new SolidColorBrush(Color.FromRgb(0xDC, 0xB6, 0x7A)),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
        };
        Button mineTab = MenuButton("My plugins"), findTab = MenuButton("Find plugins");
        Border mineMark = Mark(), findMark = Mark();
        void Show(bool find)
        {
            mine.IsVisible = note.IsVisible = mineMark.IsVisible = !find;
            apply.IsVisible = !find && cards.Count > 0;
            finder.View.IsVisible = reminder.IsVisible = findMark.IsVisible = find;
        }
        mineTab.Click += (_, _) => PluginMenu.Guard("my plugins", () => Show(find: false));
        findTab.Click += (_, _) => PluginMenu.Guard("find plugins", () => { Show(find: true); finder.Open(); });
        Show(find: false);

        var heading = new TextBlock { Text = "Plugin Manager", FontSize = 28, Foreground = white, Margin = new Thickness(0, 0, 28, 0), VerticalAlignment = VerticalAlignment.Center };
        var top = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Children = { heading, new Panel { Children = { mineTab, mineMark } }, new Panel { Children = { findTab, findMark } }, ownUpdate },
        };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { apply, close } };
        var bottom = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { note, reminder, buttons } };
        Grid.SetColumn(buttons, 1);

        var page = new Grid
        {
            Width = 1760,
            Height = 1080,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            RowDefinitions = new RowDefinitions("72,2,*,2,72"),
        };
        void Row(int row, Control c)
        {
            Grid.SetRow(c, row);
            page.Children.Add(c);
        }
        Row(0, top);
        Row(1, new Border { Background = line });
        Row(2, mine);
        Row(2, finder.View);
        Row(3, new Border { Background = line });
        Row(4, bottom);

        // Covers the menu, so nothing of it shows through and no click gets to it.
        return new Border { Background = new SolidColorBrush(Color.FromRgb(20, 22, 26)), Child = new Panel { Children = { page, over } } };
    }

    /// <summary>"Delete ...?" over the window, dark except for the plugin's own line. It takes all clicks, on that line too, so
    /// nothing else can be pressed.</summary>
    private static Panel Question(PluginManager.Found p, Control row, Panel over, IBrush white, IBrush grey, Action<bool> answer)
    {
        TextBlock Text(string text, double size, IBrush colour, double below) => new()
        {
            Text = text, FontSize = size, Foreground = colour, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, below),
        };
        Button Choice(string word, bool yes)
        {
            Button b = MenuButton(word);
            b.Click += (_, _) => PluginMenu.Guard("delete question", () => answer(yes));
            return b;
        }
        var rows = new StackPanel
        {
            Children =
            {
                Text($"Delete {p.Title}?", 26, white, 12),
                Text($"The whole folder goes to the Recycle Bin with everything in it, also its settings: {PluginDelete.Files(p)}.", 18, white, 12),
            },
        };
        if (PluginDelete.InUse(p))
            rows.Children.Add(Text("It ran since you started the game, and Windows keeps it in use until you quit. So it is turned off now, and goes to the Recycle Bin at the next game start. Until then you can undo it in the list.", 16, grey, 12));
        if (PluginDelete.HasBlocks(p))
            rows.Children.Add(Text("This plugin brings its own blocks. If you save a world without it, its blocks are gone from that save for good.", 16, PluginFinder.Yellow, 12));
        rows.Children.Add(new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            Margin = new Thickness(0, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { Choice("Delete", true), Choice("Cancel", false) },
        });
        // Dark above, left, right and below the line.
        var dark = new Grid { RowDefinitions = new RowDefinitions("0,0,*"), ColumnDefinitions = new ColumnDefinitions("0,0,*") };
        foreach (var (y, x, wide) in new[] { (0, 0, 3), (1, 0, 1), (1, 2, 1), (2, 0, 3) })
        {
            var part = new Border { Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)) };
            Grid.SetRow(part, y);
            Grid.SetColumn(part, x);
            Grid.SetColumnSpan(part, wide);
            dark.Children.Add(part);
        }
        Rect now = default;
        void Place()
        {
            if (row.TranslatePoint(default, over) is not { } at)
                return;
            var line = new Rect(at, row.Bounds.Size);
            // Half scrolled away: only what is in view.
            if (row.FindAncestorOfType<ScrollViewer>() is { } scroll && scroll.TranslatePoint(default, over) is { } top)
                line = line.Intersect(new Rect(top, scroll.Bounds.Size));
            if (line == now)
                return;
            now = line;
            dark.RowDefinitions[0].Height = new GridLength(Math.Max(0, line.Y));
            dark.RowDefinitions[1].Height = new GridLength(line.Height);
            dark.ColumnDefinitions[0].Width = new GridLength(Math.Max(0, line.X));
            dark.ColumnDefinitions[1].Width = new GridLength(line.Width);
        }
        Place();
        dark.LayoutUpdated += (_, _) => Place();   // the game window can change size
        return new Panel
        {
            Background = Brushes.Transparent,
            Children =
            {
                dark,
                new Border
                {
                    Width = 700,
                    Padding = new Thickness(28),
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Background = new SolidColorBrush(Color.FromRgb(20, 22, 26)),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                    BorderThickness = new Thickness(1),
                    Child = rows,
                },
            },
        };
    }

    /// <summary>In the middle of the window while there is nothing to list: no folder chosen yet, not found, or empty
    /// (user go on the preview, 2026-12-25).</summary>
    private static StackPanel Welcome(Button choose, IBrush white, IBrush grey)
    {
        string? folder = PluginManager.Folder;
        (string title, string text) = folder == null ? ("Choose your Plugins folder", "It can be any folder, on any drive. Your plugins go in there from now on.")
            : !Directory.Exists(folder) ? ("Your Plugins folder can't be found", folder + "\nConnect its drive, or choose another folder.")
            : ("No plugins in this folder yet", folder + "\nUnzip each plugin into its own folder in there, then open this window again.");
        Control icon = PluginMenu.FolderIcon(13);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        choose.Width = 240;
        choose.Height = 52;
        choose.FontSize = 22;
        choose.HorizontalAlignment = HorizontalAlignment.Center;
        choose.Margin = new Thickness(0, 26, 0, 0);
        TextBlock Line(string words, double size, IBrush colour, double above) => new()
        {
            Text = words,
            FontSize = size,
            Foreground = colour,
            Margin = new Thickness(0, above, 0, 0),
            MaxWidth = 1400,
            TextWrapping = TextWrapping.Wrap,
            TextAlignment = TextAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        return new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { icon, Line(title, 34, white, 14), Line(text, 19, grey, 10), choose },
        };
    }

    /// <summary>The line under the open tab.</summary>
    private static Border Mark() => new()
    {
        Height = 4,
        Background = new SolidColorBrush(Color.FromRgb(0xDC, 0xB6, 0x7A)),
        VerticalAlignment = VerticalAlignment.Bottom,
        IsHitTestVisible = false,
    };

    /// <summary>What the lines of a list stand in. The thin line between two of them is this panel showing through: a Border with
    /// only a bottom edge came out in the game as one filled block (seen 2026-12-25).</summary>
    internal static StackPanel Lines() => new() { Spacing = 1, Background = RowLine, VerticalAlignment = VerticalAlignment.Top };

    internal static TextBox SearchBox() => new()
    {
        Classes = { "SearchBox" },   // Workshop's own
        Width = 420,
        Height = 38,
        FontSize = 17,
        Watermark = "Search",
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// <summary>A tab: something fixed on top (search box or button), and below it what scrolls, with its column names if it has any.</summary>
    internal static Grid Body(Control fixedTop, Control? heading, params Control[] scrolls)
    {
        var inside = new Panel();
        inside.Children.AddRange(scrolls);
        var scroll = new ScrollViewer { Content = inside, Margin = new Thickness(0, 0, 0, 12) };
        var body = new Grid { RowDefinitions = new RowDefinitions("60,Auto,*"), Children = { fixedTop, scroll } };
        Grid.SetRow(scroll, 2);
        if (heading != null)
        {
            Grid.SetRow(heading, 1);
            body.Children.Add(heading);
        }
        return body;
    }

    internal static Button MenuButton(string word)
    {
        var button = new Button
        {
            Classes = { "Menu", "FixedSize" },
            Width = 140,
            Height = 40,
            FontSize = 18,
            Content = word,
            VerticalAlignment = VerticalAlignment.Center,
        };
        // The game's button keeps its edge at least 60 high, so on a lower button the top and bottom were cut off.
        button.TemplateApplied += (_, e) =>
        {
            if (e.NameScope.Find("PART_Border") is Control edge)
                edge.MinHeight = 0;
        };
        return button;
    }

    private static Card MakeCard(PluginManager.Found p, bool ticked, Action changed)
    {
        var white = new SolidColorBrush(Colors.White);
        var grey = new SolidColorBrush(Color.FromRgb(170, 178, 188));
        var red = new SolidColorBrush(Color.FromRgb(240, 72, 62));
        bool usable = p.Dll != null;

        var label = new TextBlock
        {
            Text = p.Title,
            FontSize = 17,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 500,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var box = new CheckBox
        {
            IsChecked = usable && ticked,
            IsEnabled = usable,
            MinHeight = 32,   // the game's own: its square is 32 high and sits at the top, so a taller box puts it above the name
            MinWidth = 0,
            Width = 32,       // only the square ticks, not the name (user go, 2026-12-27)
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var name = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(50, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { Picture(p.Title), label },
        };
        var look = new Look();
        box.IsCheckedChanged += (_, _) => changed();

        // On, Off or Failed, and why (user go on the preview, 2026-12-25: a sign without words tells nobody what to do).
        TextBlock Words(IBrush colour) => new() { FontSize = 15, Foreground = colour, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        TextBlock state = Words(white), why = Words(grey);
        Control sign = WarningSign(red);
        var reason = new Border
        {
            Background = Brushes.Transparent,   // the whole cell takes the click and the mouse-over
            Child = new DockPanel { Children = { sign, why } },
        };
        string? harmony = usable ? PluginSwitch.NeedsNewerHarmony(p.Dll!) : null;
        PluginFinder.News? news = null;
        Action? click = null;
        reason.PointerPressed += (_, _) => PluginMenu.Guard("reason", () => click?.Invoke());

        Border trash = TrashCan(p.Title), undo = Link("Undo");

        void ShowState()
        {
            bool deleted = usable && PluginDelete.IsMarked(p);
            look.Deleted = deleted;
            look.Paint();
            trash.IsVisible = usable && !deleted;
            undo.IsVisible = deleted;
            label.TextDecorations = deleted ? TextDecorations.Strikethrough : null;
            if (deleted)
            {
                box.IsChecked = false;
                box.IsEnabled = sign.IsVisible = false;
                state.Text = "Deleted";
                why.Text = "Goes to the Recycle Bin at the next game start, because Windows keeps it in use until then.";
                label.Foreground = state.Foreground = why.Foreground = grey;
                why.TextDecorations = null;
                click = null;
                ToolTip.SetTip(reason, null);
                return;
            }
            PluginProblems.Problem? problem = PluginProblems.Of(p.Title);
            bool on = PluginSwitch.IsOn(p.Title);
            state.Text = problem != null ? "Failed" : !usable ? "" : on ? "On" : "Off";
            state.Foreground = problem != null ? red : on ? white : grey;
            label.Foreground = problem != null ? red : usable ? white : grey;
            sign.IsVisible = problem != null;

            // The most serious one is on the line; the mouse-over tells them all.
            var all = new List<(string Text, IBrush Colour, Action? Click)>();
            if (problem != null)
                all.Add((FirstSentence(problem.Plain) + " Click for details.", red, () => PluginMenu.ShowProblems([problem])));
            else if (!on && PluginSwitch.NeedsRestart(p.Title))
                all.Add(("Quit the game and start it again to use this version.", PluginFinder.Yellow, null));
            else if (!on && PluginSwitch.ReplacedBy(p.Title) is { } newer)
                all.Add(($"Not used: {newer} is a newer version of it. You can delete this one.", PluginFinder.Yellow, null));
            else if (!on && PluginSwitch.MayLinger(p.Title))
                all.Add(("Turned off. Parts of it may stay on until you quit the game.", PluginFinder.Yellow, null));
            if (problem == null && harmony != null)
                all.Add((harmony, PluginFinder.Yellow, null));
            if (!usable)
                all.Add(("No plugin in this folder.", grey, null));
            if (news?.Update != null)
                all.Add(($"Update available: {news.Update}. Click to open the author's page.", PluginFinder.Yellow, () => OpenPage(news.Page)));
            if (news?.Old == true)
                all.Add(("Older file, may not work with the current game version.", PluginFinder.Yellow, null));

            why.Text = all.FirstOrDefault().Text ?? "";
            why.Foreground = all.FirstOrDefault().Colour ?? grey;
            click = all.FirstOrDefault().Click;
            why.TextDecorations = click == null ? null : TextDecorations.Underline;
            // Only the first one can be clicked, so the others do not ask for it.
            IEnumerable<string> tips = all.Select((w, i) => i == 0 ? w.Text : w.Text.Replace(" Click to open the author's page.", ""));
            if (problem != null)
                tips = tips.Skip(1).Prepend(problem.Plain + " Click to see what went wrong and what you can do.");
            ToolTip.SetTip(reason, all.Count == 0 ? null : new TextBlock { Text = string.Join("\n", tips), FontSize = 15, MaxWidth = 520, TextWrapping = TextWrapping.Wrap });
        }
        ShowState();

        var end = new Panel { Width = 84, Margin = new Thickness(0, 0, 14, 0), Children = { trash, undo } };   // clear of the scroll bar
        trash.HorizontalAlignment = undo.HorizontalAlignment = HorizontalAlignment.Right;
        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("620,80,*,Auto"), Children = { box, state, reason, end, name, look.Cross } };
        for (int i = 1; i < 4; i++)
            Grid.SetColumn(line.Children[i], i);
        Border view = look.Line(line);
        return new Card(p, view, box, ShowState, n =>
        {
            news = n;
            ShowState();
        }, trash, undo, look);
    }

    /// <summary>An underlined word at the end of a line.</summary>
    private static Border Link(string word) => new()
    {
        Background = Brushes.Transparent,
        Padding = new Thickness(12, 4),
        HorizontalAlignment = HorizontalAlignment.Right,
        Child = new TextBlock { Text = word, FontSize = 16, Foreground = Brushes.White, TextDecorations = TextDecorations.Underline, VerticalAlignment = VerticalAlignment.Center },
    };

    /// <summary>Same places as in a plugin's line, so everything lines up.</summary>
    private static GoneLine MakeGone(PluginDelete.Gone g)
    {
        var grey = new SolidColorBrush(Color.FromRgb(170, 178, 188));
        TextBlock Words(string text, double size) => new() { Text = text, FontSize = size, Foreground = grey, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        TextBlock label = Words(g.Title, 17);
        label.MaxWidth = 500;
        label.TextDecorations = TextDecorations.Strikethrough;
        var name = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 14,
            Margin = new Thickness(50, 0, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { Picture(g.Bin), label },   // its own picture, from the bin
        };
        var look = new Look { Deleted = true };
        Border restore = Link("Restore");
        var end = new Panel { Width = 84, Margin = new Thickness(0, 0, 14, 0), Children = { restore } };
        var line = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("620,80,*,Auto"),
            MinHeight = 32,
            Children = { look.Cross, Words("Deleted", 15), Words("It is in the Recycle Bin.", 15), end, name },
        };
        for (int i = 1; i < 4; i++)
            Grid.SetColumn(line.Children[i], i);
        return new GoneLine(g, look.Line(line), restore, look);
    }

    /// <summary>Drawn, so it does not depend on the game's font. Lights up under the mouse.</summary>
    private static Border TrashCan(string title)
    {
        var shape = new Avalonia.Controls.Shapes.Path
        {
            Data = Geometry.Parse("F1 M6,0L12,0 12,2 18,2 18,4 0,4 0,2 6,2z M1.5,5.5L16.5,5.5 15.3,20 2.7,20z M5.4,8L6.1,17.5 7.6,17.5 6.9,8z M11.1,8L10.4,17.5 11.9,17.5 12.6,8z"),
            Fill = new SolidColorBrush(Color.FromRgb(170, 178, 188)),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var can = new Border { Background = Brushes.Transparent, Padding = new Thickness(12, 3), Child = shape };   // the whole square takes the click
        ToolTip.SetTip(can, new TextBlock { Text = $"Delete {title}", FontSize = 15 });
        can.PointerEntered += (_, _) => shape.Fill = Brushes.White;
        can.PointerExited += (_, _) => shape.Fill = new SolidColorBrush(Color.FromRgb(170, 178, 188));
        return can;
    }

    private static string FirstSentence(string text) => text.IndexOf(". ", StringComparison.Ordinal) is > 0 and var end ? text[..(end + 1)] : text;

    private static void OpenPage(string page)
    {
        Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
        PluginManager.Write($"Update notice: opened {page}.");
    }

    /// <summary>picture.png or picture.jpg in the plugin's folder, or else the yellow folder. Same width, so the names line up.</summary>
    private static Control Picture(string title)
    {
        Control? shown = null;
        try
        {
            string? file = new[] { "picture.png", "picture.jpg" }.Select(n => Path.Combine(PluginManager.Folder!, title, n)).FirstOrDefault(File.Exists);
            if (file != null)
                shown = new Image { Source = Load(file), Stretch = Stretch.Fill };
        }
        catch (Exception ex) { PluginManager.Write($"{title}: its picture could not be shown. {ex.Message}"); }
        if (shown == null)
        {
            shown = PluginMenu.FolderIcon(1.6);
            shown.HorizontalAlignment = HorizontalAlignment.Center;
            shown.VerticalAlignment = VerticalAlignment.Center;
        }
        return new Panel { Width = PictureWidth / 2, Height = PictureHeight / 2, VerticalAlignment = VerticalAlignment.Center, Children = { shown } };
    }

    /// <summary>The game's UI cannot open picture files, so: read it with the game's ImageSharp, fill the card (edges that stick
    /// out are cut off), hand over the pixels. NoInlining: without ImageSharp only the pictures are missing.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WriteableBitmap Load(string file)
    {
        if (new FileInfo(file).Length > 10_000_000)
            throw new InvalidDataException("The file is larger than 10 MB.");
        using Pixels image = SixLabors.ImageSharp.Image.Load<SixLabors.ImageSharp.PixelFormats.Rgba32>(file);
        image.Mutate(x => x.Resize(new ResizeOptions { Size = new(PictureWidth, PictureHeight), Mode = ResizeMode.Crop })
            .BackgroundColor(SixLabors.ImageSharp.Color.FromRgb(38, 42, 50)));
        var bytes = new byte[PictureWidth * PictureHeight * 4];
        image.CopyPixelDataTo(bytes);
        var bitmap = new WriteableBitmap(new PixelSize(PictureWidth, PictureHeight), new Vector(96, 96), PixelFormats.Rgba8888, AlphaFormat.Premul);
        using (ILockedFramebuffer frame = bitmap.Lock())
            Marshal.Copy(bytes, 0, frame.Address, bytes.Length);   // tightly packed: the reported row size is wrong
        return bitmap;
    }

    /// <summary>A triangle with an exclamation mark. Drawn, so it does not depend on the game's font.</summary>
    private static Control WarningSign(IBrush colour) => new Border
    {
        Background = Brushes.Transparent,   // the whole square takes the click
        Padding = new Thickness(12, 6),
        VerticalAlignment = VerticalAlignment.Center,
        Child = new Canvas
        {
            Width = 26,
            Height = 24,
            Children =
            {
                new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse("F1 M13,1L25,23 1,23z"), Fill = colour },
                new Avalonia.Controls.Shapes.Path
                {
                    Data = Geometry.Parse("F1 M11.6,8.5L14.4,8.5 13.9,16 12.1,16z M11.6,18L14.4,18 14.4,20.6 11.6,20.6z"),
                    Fill = new SolidColorBrush(Color.FromRgb(20, 22, 26)),   // the window's dark
                },
            },
        },
    };
}
