using MeowSSH.Core.Models;

namespace MeowSSH.App.ViewModels;

public enum CommandPaletteAction
{
    NewProfile,
    FocusSessionSearch,
    FocusQuickConnect,
    OpenSettings,
    OpenKnownHosts,
    ImportProfiles,
    ExportProfiles,
    ToggleSidebar,
    SearchTerminal,
    ConnectProfile,
    EditProfile,
    DuplicateProfile,
    ToggleFavoriteProfile,
    DisconnectSelectedTab,
    ReconnectSelectedTab,
    CloseSelectedTab,
    ThemeSystem,
    ThemeLight,
    ThemeDark,
}

public sealed record CommandPaletteItem(
    CommandPaletteAction Action,
    string Title,
    string Category,
    string? Description = null,
    string? Shortcut = null,
    string? Keywords = null,
    ConnectionProfile? Profile = null)
{
    public bool HasShortcut => !string.IsNullOrWhiteSpace(Shortcut);

    public string SearchText => string.Join(
        ' ',
        new[] { Title, Category, Description, Shortcut, Keywords, Profile?.Host, Profile?.Username }
            .Where(value => !string.IsNullOrWhiteSpace(value)));
}

public static class CommandPaletteMatcher
{
    public static IReadOnlyList<CommandPaletteItem> Filter(
        IEnumerable<CommandPaletteItem> items,
        string? query,
        int limit = 40)
    {
        ArgumentNullException.ThrowIfNull(items);
        if (limit <= 0)
        {
            return Array.Empty<CommandPaletteItem>();
        }

        var terms = (query ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (terms.Length == 0)
        {
            return items.Take(limit).ToArray();
        }

        return items
            .Select(item => (Item: item, Score: Score(item, terms)))
            .Where(result => result.Score >= 0)
            .OrderByDescending(result => result.Score)
            .ThenBy(result => result.Item.Category, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(result => result.Item.Title, StringComparer.CurrentCultureIgnoreCase)
            .Take(limit)
            .Select(result => result.Item)
            .ToArray();
    }

    private static int Score(CommandPaletteItem item, IReadOnlyList<string> terms)
    {
        var title = item.Title;
        var searchable = item.SearchText;
        var total = 0;

        foreach (var term in terms)
        {
            var titleIndex = title.IndexOf(term, StringComparison.CurrentCultureIgnoreCase);
            var searchIndex = searchable.IndexOf(term, StringComparison.CurrentCultureIgnoreCase);
            if (searchIndex < 0)
            {
                return -1;
            }

            total += titleIndex switch
            {
                0 => 120,
                > 0 => 80 - Math.Min(titleIndex, 40),
                _ => 35 - Math.Min(searchIndex, 25),
            };
        }

        if (string.Equals(title, string.Join(' ', terms), StringComparison.CurrentCultureIgnoreCase))
        {
            total += 200;
        }

        return total;
    }
}
