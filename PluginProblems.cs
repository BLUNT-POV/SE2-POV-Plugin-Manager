using System.Diagnostics;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Keen.VRage.UI.Screens;

namespace SE2POVPluginManager;

/// <summary>
/// What went wrong, for the player (user go, 2026-12-25: nobody wants to dig in a log file). A plugin that fails to turn on or
/// off opens a window by itself: what happened in plain words, the short error, and Copy, which copies everything needed to
/// find the problem. The manager never sends anything; the player decides who gets the copied text.
/// </summary>
internal static class PluginProblems
{
    internal sealed record Problem(string Title, string Plain, Exception? Error);

    /// <summary>For a problem of the list itself, not of a plugin.</summary>
    public const string ListTitle = "Plugin list";

    private static readonly object Lock = new();
    private static readonly Dictionary<string, Problem> Latest = new(StringComparer.OrdinalIgnoreCase);
    private static readonly List<Problem> Unshown = new();

    /// <summary>Any thread. Writes it to the log and keeps it for the window.</summary>
    public static void Add(string title, string plain, Exception? error = null)
    {
        PluginManager.Write($"{title}: PROBLEM. {plain}{(error == null ? "" : " " + error)}");
        lock (Lock)
        {
            var p = new Problem(title, plain, error);
            Latest[title] = p;
            Unshown.RemoveAll(u => u.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
            Unshown.Add(p);
        }
    }

    public static void Clear(string title)
    {
        lock (Lock)
        {
            Latest.Remove(title);
            Unshown.RemoveAll(u => u.Title.Equals(title, StringComparison.OrdinalIgnoreCase));
        }
    }

    public static Problem? Of(string title) { lock (Lock) return Latest.GetValueOrDefault(title); }

    public static bool AnyUnshown { get { lock (Lock) return Unshown.Count > 0; } }

    public static List<Problem> TakeUnshown()
    {
        lock (Lock)
        {
            var all = Unshown.ToList();
            Unshown.Clear();
            return all;
        }
    }

    /// <summary>One line: the message of the error behind the error.</summary>
    public static string? Short(Exception? error)
    {
        while (error is TargetInvocationException or TypeInitializationException or AggregateException && error.InnerException != null)
            error = error.InnerException;
        return error?.Message.Split('\n')[0].Trim();
    }

    /// <summary>The text of the Copy button.</summary>
    public static string Report(IReadOnlyCollection<Problem> problems)
    {
        var text = new StringBuilder();
        text.AppendLine("SE2-POV Plugin Manager report");
        text.AppendLine($"Game version: {typeof(ScreenView).Assembly.GetName().Version}");
        text.AppendLine($"Plugin Manager version: {typeof(PluginProblems).Assembly.GetName().Version}");
        text.AppendLine($"Date: {DateTime.Now:yyyy-MM-dd HH:mm}");
        List<PluginManager.Found> folders = PluginManager.Scan();
        foreach (Problem p in problems)
        {
            text.AppendLine().AppendLine($"== {p.Title}").AppendLine(Version(folders, p.Title)).AppendLine(p.Plain);
            if (p.Error != null)
                text.AppendLine(p.Error.ToString());
        }
        text.AppendLine().AppendLine("Plugins that are on:");
        List<string> on = folders.Select(f => f.Title).Where(PluginSwitch.IsOn).ToList();
        foreach (string title in on)
            text.AppendLine($"- {title}, {Version(folders, title)}");
        if (on.Count == 0)
            text.AppendLine("- none");
        text.AppendLine().AppendLine("Plugin Manager log of this run:");
        foreach (string line in PluginManager.LogOfThisRun(300))
            text.AppendLine(line);
        return HideUser(text.ToString());
    }

    /// <summary>The Issues page of the plugin, from link.txt in its folder (the address of its GitHub page), or null.
    /// Only GitHub (user 2026-12-25), and only a plain project address: this text comes from a file and gets opened.</summary>
    public static string? IssuesPage(string title)
    {
        if (PluginManager.Folder is not { } folder)
            return null;
        try
        {
            string file = Path.Combine(folder, title, "link.txt");
            if (!File.Exists(file))
                return null;
            Match m = Regex.Match(File.ReadAllText(file).Trim(), @"\Ahttps://github\.com/([A-Za-z0-9-]+)/([A-Za-z0-9._-]+?)(\.git)?/?\z");
            if (m.Success)
                return $"https://github.com/{m.Groups[1].Value}/{m.Groups[2].Value}/issues";
            PluginManager.Write($"{title}: link.txt is not the address of a GitHub project, not used.");
        }
        catch (Exception ex) { PluginManager.Write($"{title}: link.txt could not be read. {ex.Message}"); }
        return null;
    }

    private static string Version(List<PluginManager.Found> folders, string title)
    {
        try
        {
            string dll = folders.First(f => f.Title.Equals(title, StringComparison.OrdinalIgnoreCase)).Dll!;
            return $"{Path.GetFileName(dll)} {AssemblyName.GetAssemblyName(dll).Version}, file of {File.GetLastWriteTime(dll):yyyy-MM-dd}, {new FileInfo(dll).Length} bytes";
        }
        catch (Exception) { return "version unknown"; }
    }

    /// <summary>Paths can hold the Windows user name, and a report may end up on a public page.</summary>
    internal static string HideUser(string text)
    {
        string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), user = Environment.UserName;
        if (profile.Length > 3)
            text = text.Replace(profile, "%USERPROFILE%", StringComparison.OrdinalIgnoreCase);
        // The folder can have another name than the user.
        foreach (string name in new[] { user, Path.GetFileName(profile) }.Where(n => n.Length > 1).Distinct())
            text = Regex.Replace(text, $@"(?<!\w){Regex.Escape(name)}(?!\w)", "<user>", RegexOptions.IgnoreCase);
        return text;
    }
}

public sealed class PluginProblemScreen : ScreenView
{
    /// <summary>UI thread: what the next window shows. The game makes the window itself, without arguments.</summary>
    internal static List<PluginProblems.Problem> Next = new();

    public PluginProblemScreen()
    {
        List<PluginProblems.Problem> problems = Next;
        var white = new SolidColorBrush(Colors.White);
        var grey = new SolidColorBrush(Color.FromRgb(170, 178, 188));
        TextBlock Text(string text, double size, IBrush colour, double below) => new()
        {
            Text = text, FontSize = size, Foreground = colour, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, below),
        };

        var rows = new StackPanel();
        foreach (PluginProblems.Problem p in problems)
        {
            rows.Children.Add(Text(p.Title, 26, white, 6));
            rows.Children.Add(Text(p.Plain, 20, white, 8));
            if (PluginProblems.Short(p.Error) is { } details)
                rows.Children.Add(Text("Details: " + PluginProblems.HideUser(details), 16, grey, 0));
            rows.Children.Add(new Border { Height = 20 });
        }
        if (problems.Any(p => p.Title != PluginProblems.ListTitle))
            rows.Children.Add(Text("To stop using this plugin, untick it and press Apply.", 18, white, 12));
        TextBlock note = Text("Copy takes everything needed to find the problem.", 16, grey, 16);
        List<string> pages = problems.Select(p => PluginProblems.IssuesPage(p.Title)).OfType<string>().Distinct().ToList();

        Button Button(string word, Action click)
        {
            var b = new Button { Classes = { "Menu", "FixedSize" }, Width = 200, Height = 60, Content = word };
            b.Click += (_, _) => PluginMenu.Guard(word, click);
            return b;
        }
        StackPanel Row(params Button[] buttons)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, HorizontalAlignment = HorizontalAlignment.Right };
            row.Children.AddRange(buttons);
            return row;
        }

        // Two views in one window: the problem, and after Copy the question (user 2026-12-25).
        StackPanel problem = new(), question = new() { IsVisible = false };
        void Show(bool ask) => (problem.IsVisible, question.IsVisible) = (!ask, ask);

        Button copy = Button("Copy", () => _ = Copy(problems, note, () =>
        {
            if (pages.Count > 0)
                Show(ask: true);
            else
                note.Text = "Report copied. Paste it on the page where you got the plugin.";
        }));
        problem.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 460 });
        problem.Children.Add(note);
        problem.Children.Add(Row(copy, Button("Close", Dispose)));

        question.Children.Add(Text("Report copied.", 26, white, 6));
        question.Children.Add(Text("Do you want to report this to the author?", 20, white, 12));
        question.Children.Add(Text("Yes opens the plugin's Issues page on GitHub in your browser. Press New issue there, paste the report (Ctrl+V) and submit it. Everyone can read it; your Windows user name was taken out.", 16, grey, 20));
        question.Children.Add(Row(
            Button("Yes", () =>
            {
                Show(ask: false);
                note.Text = "The page did not open. The report is still copied, you can paste it anywhere.";
                foreach (string page in pages)
                    Process.Start(new ProcessStartInfo(page) { UseShellExecute = true });
                note.Text = "The page is open in your browser. Paste the report there.";
                PluginManager.Write($"Problem window: opened {string.Join(", ", pages)}.");
            }),
            Button("No", () =>
            {
                Show(ask: false);
                note.Text = "The report is still copied, in case you want to paste it somewhere.";
            })));

        Content = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)),   // covers what is below, so no click gets through
            Child = new Border
            {
                Width = 700,
                Padding = new Thickness(28),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                Background = new SolidColorBrush(Color.FromRgb(20, 22, 26)),
                BorderBrush = new SolidColorBrush(Color.FromArgb(90, 255, 255, 255)),
                BorderThickness = new Thickness(1),
                Child = new Panel { Children = { problem, question } },
            },
        };
    }

    private async Task Copy(List<PluginProblems.Problem> problems, TextBlock note, Action copied)
    {
        try
        {
            string text = PluginProblems.Report(problems);
            await TopLevel.GetTopLevel(this)!.Clipboard!.SetTextAsync(text);
            Dispatcher.UIThread.Post(() => PluginMenu.Guard("copied", copied));
            PluginManager.Write("Problem window: report copied.");
        }
        catch (Exception ex)
        {
            PluginManager.Write("Problem window: copy failed. " + ex);
            Dispatcher.UIThread.Post(() => note.Text = "Copy did not work.");
        }
    }
}
