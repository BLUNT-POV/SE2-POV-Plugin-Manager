using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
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

    private sealed record Card(PluginManager.Found Plugin, Border View, CheckBox Box, Action ShowState, Action<PluginFinder.News?> SetNews);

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
        List<Card> cards = plugins.Select(p => MakeCard(p, ticked.Contains(p.Title), () => note.Text = "Not applied yet. Press Apply.")).ToList();
        if (say == null && cards.Count > 0)
            note.Text = Help;
        List<Card> usable = cards.Where(c => c.Plugin.Dll != null).ToList();

        if (cards.Count > 0)
            PluginFinder.GetList(list =>   // updates and old files; without internet these are only left out
            {
                if (list != null)
                    foreach (Card c in cards)
                        c.SetNews(PluginFinder.About(c.Plugin.Title, list));
            });

        StackPanel wall = Lines();
        wall.Children.AddRange(cards.Select(c => c.View));
        void Stripes()
        {
            int n = 0;
            foreach (Card c in cards.Where(c => c.View.IsVisible))
                c.View.Background = Stripe(n++);
        }
        Stripes();
        var empty = new TextBlock { Text = "No plugin with that name.", FontSize = 17, Foreground = white, IsVisible = false };

        TextBox search = SearchBox();
        search.TextChanged += (_, _) => PluginMenu.Guard("search", () =>
        {
            string[] words = (search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
            foreach (Card c in cards)
                c.View.IsVisible = words.All(w => c.Plugin.Title.Contains(w, StringComparison.OrdinalIgnoreCase));
            Stripes();
            empty.IsVisible = cards.All(c => !c.View.IsVisible);
        });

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
        if (cards.Count > 0)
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
        apply.IsEnabled = usable.Count > 0;
        apply.IsVisible = cards.Count > 0;
        apply.Click += (_, _) => PluginMenu.Guard("apply", () =>
        {
            // All of them, also the ones the search hides.
            var wanted = usable.Select(c => (c.Plugin, On: c.Box.IsChecked == true)).ToList();
            apply.IsEnabled = choose.IsEnabled = false;
            foreach (Card c in usable)
                c.Box.IsEnabled = false;
            note.Text = "Applying...";
            PluginMenu.Apply(wanted, () =>
            {
                apply.IsEnabled = choose.IsEnabled = true;
                foreach (Card c in usable)
                {
                    c.Box.IsEnabled = true;
                    c.ShowState();
                }
                note.Text = PluginProblems.AnyUnshown
                    ? "Not everything could be applied."
                    : "Applied and saved. Your choice is kept for the next game start too. Close this and press Continue.";
                PluginMenu.ShowProblems();
            });
        });
        close.Click += (_, _) => PluginMenu.Guard("close", Dispose);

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
            Children = { heading, new Panel { Children = { mineTab, mineMark } }, new Panel { Children = { findTab, findMark } } },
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
        return new Border { Background = new SolidColorBrush(Color.FromRgb(20, 22, 26)), Child = page };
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
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 14,
                Margin = new Thickness(10, 0, 0, 0),
                Children = { Picture(p.Title), label },
            },
            VerticalAlignment = VerticalAlignment.Center,
        };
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

        void ShowState()
        {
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

        var line = new Grid { ColumnDefinitions = new ColumnDefinitions("620,80,*"), Children = { box, state, reason } };
        Grid.SetColumn(state, 1);
        Grid.SetColumn(reason, 2);
        var view = new Border
        {
            Padding = new Thickness(14, 6),
            Child = line,
        };
        return new Card(p, view, box, ShowState, n =>
        {
            news = n;
            ShowState();
        });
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
