using System.Text.RegularExpressions;
using Quanta.Core.Config;

namespace Quanta.Domain.Search;

internal static class CommandPolicy
{
    public static bool IsProtected(CommandConfig? cmd) =>
        cmd?.Keyword.ToLowerInvariant() is "shutdown" or "restart" or "sleep" or "lock" or "emptybin";

    public static bool IsExact(SearchResult row, string query) =>
        string.Equals(row.CommandConfig?.Keyword, query.Trim(), StringComparison.OrdinalIgnoreCase);

    public static bool Authorize(SearchResult row, string query, Func<CommandConfig, bool> confirm) =>
        row.CanExecute && (!row.RequiresConfirmation || (IsExact(row, query) && confirm(row.CommandConfig!)));

    private static IEnumerable<string> Tokens(CommandConfig cmd) =>
        new[] { cmd.ParamPlaceholder, "{param}", "{query}", "{%p}" }
            .Where(t => !string.IsNullOrEmpty(t)).Distinct().OrderByDescending(t => t.Length);

    public static bool HasParameter(CommandConfig? cmd) => cmd != null && !IsProtected(cmd) &&
        Tokens(cmd).Any(t => cmd.Path.Contains(t) || cmd.Arguments.Contains(t));

    // Single pass: never expand placeholder-like text inside the user's input.
    public static (string Path, string Arguments) Expand(CommandConfig cmd, string value)
    {
        string pattern = string.Join("|", Tokens(cmd).Select(Regex.Escape));
        var pathValue = cmd.Type.Equals("url", StringComparison.OrdinalIgnoreCase)
            ? Uri.EscapeDataString(value) : value;
        return (Regex.Replace(cmd.Path, pattern, _ => pathValue),
            Regex.Replace(cmd.Arguments, pattern, _ => value));
    }
}
