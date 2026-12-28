using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace SE2POVPluginManager;

/// <summary>
/// The "Find plugins" tab (user go, 2026-12-25): the user's public list, alphabetical, a scrolling list; a click on a plugin shows its
/// text and all versions, and a button opens the author's page. Never downloads or installs a plugin (user has not decided).
/// The My plugins tab uses the same list for its update notice (user go, 2026-12-25). Goes online only when the window is opened.
/// </summary>
internal sealed class PluginFinder
{
    /// <summary>The user's words (approved 2026-12-25). Do not change.</summary>
    public const string Reminder = "Not tested. May not work with your game version or other plugins. Plugins have full access to your PC. Scan every download for viruses and threats before you use it. Use at your own risk.";

    internal static string Address = "https://raw.githubusercontent.com/BLUNT-POV/SE2-Plugin-List/main/plugins.json";

    internal sealed record Asset(string? Name);
    internal sealed record Release(string? Version, string? Date, List<Asset?>? Files = null);
    internal sealed record Entry(string? Name, string? Author, string? Page, List<string?>? Tags, string? Text, List<Release?>? Versions)
    {
        public IEnumerable<string> TagWords => (Tags ?? []).Where(t => !string.IsNullOrWhiteSpace(t)).Select(t => $"[{t}]");
        public string TagLine => string.Concat(TagWords);
    }
    private sealed record Listing(List<Entry?>? Plugins);
    private sealed record Row(Entry Plugin, Border View) { public IBrush? Plain; }

    private static List<Entry>? _list;   // kept for an hour, so opening the tab again does not go online again
    private static DateTime _read;

    private static readonly IBrush White = new SolidColorBrush(Colors.White);
    private static readonly IBrush Grey = new SolidColorBrush(Color.FromRgb(170, 178, 188));
    internal static readonly IBrush Yellow = new SolidColorBrush(Color.FromRgb(255, 210, 63));
    internal static readonly IBrush Lit = new SolidColorBrush(Color.FromRgb(48, 54, 64));

    private readonly StackPanel _wall = PluginListScreen.Lines();
    private readonly Avalonia.Controls.Shapes.Path[] _arrows = new Avalonia.Controls.Shapes.Path[5];
    private readonly Control _heading;
    private int _sorted;
    private bool _reversed;
    private readonly TextBlock _message = new() { FontSize = 17, Foreground = White, TextWrapping = TextWrapping.Wrap, IsVisible = false };
    private readonly TextBox _search = PluginListScreen.SearchBox();
    private readonly Grid _all;
    private readonly Panel _one = new() { IsVisible = false };
    private List<Row> _rows = [];
    private bool _busy;

    public Control View { get; }

    public PluginFinder()
    {
        _heading = Heading();
        _search.IsVisible = _heading.IsVisible = false;   // until there is something to search
        _search.TextChanged += (_, _) => PluginMenu.Guard("find search", Filter);
        _all = PluginListScreen.Body(_search, _heading, _wall, _message);
        View = new Panel { Children = { _all, _one } };
    }

    /// <summary>UI thread. The tab was opened.</summary>
    public void Open()
    {
        if (_busy || _rows.Count > 0)
            return;
        _busy = true;
        Say("Getting the list...");
        GetList(list =>
        {
            _busy = false;
            if (list == null)
                Say("The list could not be opened. Check your internet connection, then open this tab again.");
            else
                Fill(list);
        });
    }

    private static List<Action<List<Entry>?>>? _waiting;

    /// <summary>UI thread. The public list, from memory or from the internet. Null = it could not be read.</summary>
    internal static void GetList(Action<List<Entry>?> done)
    {
        if (_list != null && DateTime.UtcNow - _read < TimeSpan.FromHours(1))
        {
            done(_list);
            return;
        }
        if (_waiting != null)
        {
            _waiting.Add(done);   // both tabs, one download
            return;
        }
        _waiting = [done];
        Task.Run(async () =>
        {
            List<Entry>? list = null;
            try
            {
                using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 5_000_000 };
                list = Read(await web.GetStringAsync(Address).ConfigureAwait(false));
                PluginManager.Write($"Find plugins: list read, {list.Count} plugins.");
            }
            catch (Exception ex) { PluginManager.Write("Find plugins: the list could not be read. " + ex.GetBaseException().Message); }
            Dispatcher.UIThread.Post(() => PluginMenu.Guard("find", () =>
            {
                if (list != null)
                    (_list, _read) = (list, DateTime.UtcNow);
                List<Action<List<Entry>?>> waiting = _waiting!;
                _waiting = null;
                foreach (Action<List<Entry>?> w in waiting)
                    PluginMenu.Guard("list", () => w(list));
            }));
        });
    }

    /// <summary>Update = the name of a newer version, or null. Old = the installed file is more than 6 months old.</summary>
    internal sealed record News(string? Update, string Page, bool Old);

    /// <summary>What the public list says about an installed plugin, or null. Its folder is known by its name: Windows unzips
    /// X.zip into a folder X. A renamed folder, or a name that several plugins use, is left alone.</summary>
    internal static News? About(string folder, List<Entry> list)
    {
        bool Has(Release? v) => (v?.Files ?? []).Any(f => string.Equals(Path.GetFileNameWithoutExtension(f?.Name), folder, StringComparison.OrdinalIgnoreCase));
        List<Entry> found = list.Where(p => (p.Versions ?? []).Any(Has)).Take(2).ToList();
        if (found.Count != 1)
            return null;
        List<Release> versions = found[0].Versions!.OfType<Release>().OrderByDescending(v => Day(v.Date)).ToList();
        int mine = versions.FindIndex(Has);   // some authors give every version the same file name: then the newest counts, no notice
        string newest = Regex.Replace(versions[0].Version ?? "", @"\s+", " ").Trim();
        return new News(mine == 0 || newest == "" ? null : newest.Length > 30 ? newest[..30] : newest, found[0].Page!,
            IsOld([(versions[mine].Version, Day(versions[mine].Date))]));
    }

    /// <summary>This manager's own number (see the project file). The check puts another one here.</summary>
    internal static Version Mine = typeof(PluginFinder).Assembly.GetName().Version!;

    /// <summary>A newer release of the manager itself, or null (user go, 2026-12-27). By number, so it also works when the list does
    /// not know the version that is running. Test versions (v1.1-test1) do not count.</summary>
    internal static (string Version, string Page)? OwnUpdate(List<Entry> list)
    {
        Entry? me = list.FirstOrDefault(p => Regex.IsMatch(p.Page!, @"\Ahttps://github\.com/BLUNT-POV/(SE2-POV-Plugin-Manager|SE2-Plugin-Loader)\z", RegexOptions.IgnoreCase));
        static Version? Number(string? tag) => Regex.Match((tag ?? "").Trim(), @"\Av?(\d{1,5})\.(\d{1,5})(?:\.(\d{1,5}))?\z") is { Success: true } m
            ? new Version(int.Parse(m.Groups[1].Value), int.Parse(m.Groups[2].Value), m.Groups[3].Success ? int.Parse(m.Groups[3].Value) : 0) : null;
        Version mine = new(Mine.Major, Mine.Minor, Math.Max(0, Mine.Build));
        var newest = (me?.Versions ?? []).OfType<Release>().Select(v => (Number: Number(v.Version), v.Version)).Where(v => v.Number != null).OrderByDescending(v => v.Number).FirstOrDefault();
        return newest.Number != null && newest.Number > mine ? (newest.Version!.Trim(), me!.Page!) : null;
    }

    /// <summary>The text comes from the internet: only entries with a name and a plain GitHub project address are kept.</summary>
    internal static List<Entry> Read(string json) =>
        (JsonSerializer.Deserialize<Listing>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))?.Plugins
            ?? throw new InvalidDataException("There is no plugin list in it."))
        .OfType<Entry>()
        .Where(p => !string.IsNullOrWhiteSpace(p.Name) && Regex.IsMatch(p.Page ?? "", @"\Ahttps://github\.com/[A-Za-z0-9-]+/[A-Za-z0-9._-]+\z"))
        .OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Author, StringComparer.OrdinalIgnoreCase)
        .ToList();

    private void Say(string text)
    {
        _message.Text = text;
        _message.IsVisible = true;
    }

    private void Fill(List<Entry> list)
    {
        _rows = list.Select(MakeRow).ToList();
        Sort(0, reversed: false);
        _search.IsVisible = _heading.IsVisible = _rows.Count > 0;
        Say("The list is empty.");
        _message.IsVisible = _rows.Count == 0;
    }

    private void Stripes()
    {
        int n = 0;
        foreach (Row r in _rows.Where(r => r.View.IsVisible))
            r.View.Background = r.Plain = PluginListScreen.Stripe(n++);
    }

    private void Filter()
    {
        string[] words = (_search.Text ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (p, view) in _rows)
            view.IsVisible = words.All(w => $"{p.Name}\n{p.Author}\n{p.TagLine}\n{p.Text}".Contains(w, StringComparison.OrdinalIgnoreCase));
        Stripes();
        Say("No plugin found for that.");
        _message.IsVisible = _rows.All(c => !c.View.IsVisible);
    }

    private static readonly IBrush Name = new SolidColorBrush(Color.FromRgb(0x7D, 0xB8, 0xF0));

    /// <summary>Plugin and author, tags, description, date, version: the user's order (2026-12-25). Tags wrap in their narrow column.</summary>
    private static Grid Columns(params Control[] five)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("325,32,120,32,*,32,90,32,145") };
        for (int i = 0; i < five.Length; i++)
        {
            Grid.SetColumn(five[i], i * 2);
            row.Children.Add(five[i]);
        }
        return row;
    }

    /// <summary>The column names. A click sorts by that column, a second click the other way round (user, 2026-12-25).</summary>
    private Control Heading()
    {
        string[] words = ["Plugin", "Tags", "About", "Date", "Version"];
        var names = new Control[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            int column = i;
            _arrows[i] = new Avalonia.Controls.Shapes.Path { VerticalAlignment = VerticalAlignment.Center };
            var name = new Border
            {
                Background = Brushes.Transparent,   // the whole cell takes the click
                Padding = new Thickness(0, 0, 0, 6),
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { Line(words[i], 15, Grey, TextWrapping.NoWrap), _arrows[i] } },
            };
            name.PointerPressed += (_, _) => PluginMenu.Guard("find sort", () => Sort(column, _sorted == column ? !_reversed : column == 3));   // dates: newest first
            names[i] = name;
        }
        var heading = new StackPanel
        {
            HorizontalAlignment = HorizontalAlignment.Left,
            Children = { new Border { Padding = new Thickness(14, 0), Child = Columns(names) }, new Border { Height = 1, Background = PluginListScreen.RowLine } },
        };
        // Always as wide as the list, whatever the scroll bar takes, so the names stay above their columns.
        _wall.SizeChanged += (_, e) => heading.Width = e.NewSize.Width;
        return heading;
    }

    private void Sort(int column, bool reversed)
    {
        (_sorted, _reversed) = (column, reversed);
        string Key(Row r) => column switch
        {
            0 => r.Plugin.Name!,
            1 => r.Plugin.TagLine,
            2 => r.Plugin.Text ?? "",
            3 => Newest(r.Plugin).FirstOrDefault().Date ?? "",
            // Numbers by size, so v0.10 comes after v0.9.
            _ => Regex.Replace(Newest(r.Plugin).FirstOrDefault().Version ?? "", @"\d+", m => m.Value.PadLeft(8, '0')).TrimStart('v', 'V'),
        };
        // Empty ones always at the end; the same value: alphabetical by name.
        var keyed = _rows.Select(r => (Row: r, Key: Key(r))).OrderBy(r => string.IsNullOrWhiteSpace(r.Key));
        _rows = (reversed ? keyed.ThenByDescending(r => r.Key, StringComparer.OrdinalIgnoreCase) : keyed.ThenBy(r => r.Key, StringComparer.OrdinalIgnoreCase))
            .ThenBy(r => r.Row.Plugin.Name, StringComparer.OrdinalIgnoreCase).Select(r => r.Row).ToList();
        _wall.Children.Clear();
        _wall.Children.AddRange(_rows.Select(r => r.View));
        Stripes();
        // Every column has an arrow, so it shows that it can be sorted: faint, and bright on the one that is sorted (user, 2026-12-25).
        for (int i = 0; i < _arrows.Length; i++)
        {
            bool down = i == column ? reversed : i == 3;   // faint: the way a first click sorts
            _arrows[i].Data = Geometry.Parse(down ? "F1 M0,0L10,0 5,6z" : "F1 M0,6L10,6 5,0z");
            _arrows[i].Fill = i == column ? Name : Grey;
            _arrows[i].Opacity = i == column ? 1 : 0.4;
        }
        (_wall.Parent?.Parent as ScrollViewer)?.ScrollToHome();
    }

    private Row MakeRow(Entry p)
    {
        List<(string? Version, string Date)> versions = Newest(p);
        var tags = new WrapPanel { VerticalAlignment = VerticalAlignment.Top };
        foreach (string tag in p.TagWords)
        {
            TextBlock word = Line(tag, 12.5, Grey, TextWrapping.Wrap);
            word.MaxWidth = 120;
            tags.Children.Add(word);
        }
        var version = new StackPanel { Children = { Line(versions.FirstOrDefault().Version ?? "", 15, Grey, TextWrapping.Wrap) } };
        if (versions.Count > 1)
        {
            var older = new StackPanel { IsVisible = false };
            foreach (var (v, date) in versions.Skip(1))
                older.Children.Add(Line($"{v}  {Short(date)}", 13, Grey, TextWrapping.Wrap));
            string count = $" {versions.Count - 1} older";
            TextBlock words = Line("+" + count, 13, Grey, TextWrapping.NoWrap);
            var open = new Border { Background = Brushes.Transparent, Child = words };   // the whole line takes the click
            open.PointerPressed += (_, e) => PluginMenu.Guard("find older", () =>
            {
                e.Handled = true;   // not a click on the plugin
                older.IsVisible = !older.IsVisible;
                words.Text = (older.IsVisible ? "-" : "+") + count;
            });
            version.Children.Add(open);
            version.Children.Add(older);
        }
        var view = new Border
        {
            Padding = new Thickness(14, 8),
            Child = Columns(
                new StackPanel { Children = { Line(p.Name!, 17, Name, TextWrapping.Wrap), Line("by " + p.Author, 14, Grey, TextWrapping.Wrap) } },
                tags,
                Line(p.Text ?? "", 16, White, TextWrapping.Wrap),
                Line(Short(versions.FirstOrDefault().Date), 15, IsOld(versions) ? Yellow : Grey, TextWrapping.NoWrap),
                version),
        };
        var row = new Row(p, view);
        view.PointerEntered += (_, _) => view.Background = Lit;
        view.PointerExited += (_, _) => view.Background = row.Plain;
        view.PointerPressed += (_, _) => PluginMenu.Guard("find row", () => ShowOne(p));
        return row;
    }

    /// <summary>Newest on top, by date.</summary>
    private static List<(string? Version, string Date)> Newest(Entry p) =>
        (p.Versions ?? []).OfType<Release>().Select(v => (v.Version, Date: Day(v.Date))).OrderByDescending(v => v.Date).ToList();

    /// <summary>The newest version is more than 6 months old (user, 2026-12-25). No date: not old.</summary>
    private static bool IsOld(List<(string? Version, string Date)> newest) =>
        newest.FirstOrDefault().Date is { Length: > 0 } date && string.CompareOrdinal(date, DateTime.UtcNow.AddMonths(-6).ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture)) < 0;

    private static string Short(string? date) => date is { Length: > 10 } ? date[..10] : "";

    private void ShowOne(Entry p)
    {
        var note = Line("", 16, Grey, TextWrapping.Wrap);
        Button back = PluginListScreen.MenuButton("Back"), page = PluginListScreen.MenuButton("Open author's page");
        page.Width = 210;
        back.Click += (_, _) => PluginMenu.Guard("find back", ShowAll);
        page.Click += (_, _) => PluginMenu.Guard("find page", () =>
        {
            note.Text = "The page did not open. Its address: " + p.Page;
            Process.Start(new ProcessStartInfo(p.Page!) { UseShellExecute = true });
            note.Text = "The page is open in your browser.";
            PluginManager.Write($"Find plugins: opened {p.Page}.");
        });
        var text = new StackPanel
        {
            Spacing = 10,
            Margin = new Thickness(0, 0, 24, 0),
            Children =
            {
                Line(p.Name!, 24, White, TextWrapping.Wrap),
                Line("by " + p.Author, 16, Grey, TextWrapping.Wrap),
                Line(p.TagLine, 15, Grey, TextWrapping.Wrap),
                Line(p.Text ?? "", 17, White, TextWrapping.Wrap),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 16, Children = { page, note } },
                Line("Versions", 19, White, TextWrapping.NoWrap),
            },
        };
        note.VerticalAlignment = VerticalAlignment.Center;
        List<(string? Version, string Date)> versions = Newest(p);
        if (IsOld(versions))
            text.Children.Add(Line("Older file, may not work with the current game version.", 15, Yellow, TextWrapping.Wrap));
        foreach (var (version, date) in versions)
            text.Children.Add(Line($"{version}    {date}", 15, Grey, TextWrapping.Wrap));
        back.HorizontalAlignment = HorizontalAlignment.Left;

        _one.Children.Clear();
        _one.Children.Add(PluginListScreen.Body(back, null, text));
        _one.IsVisible = true;
        _all.IsVisible = false;   // hidden, not removed: Back keeps the place in the list
    }

    private void ShowAll()
    {
        _one.IsVisible = false;
        _all.IsVisible = true;
    }

    private static string Day(string? date) =>
        DateTimeOffset.TryParse(date, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out DateTimeOffset d)
            ? d.ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture) : "";

    private static TextBlock Line(string text, double size, IBrush colour, TextWrapping wrap, int lines = 0) => new()
    {
        Text = text,
        FontSize = size,
        Foreground = colour,
        TextWrapping = wrap,
        TextTrimming = TextTrimming.CharacterEllipsis,
        MaxLines = lines,
    };
}
