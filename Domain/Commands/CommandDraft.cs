using System.Text.Json;
using Quanta.Core.Config;

namespace Quanta.Domain.Commands;

internal static class CommandDraft
{
    internal static bool HasChanges(IEnumerable<CommandConfig> original, IEnumerable<CommandConfig> draft) =>
        JsonSerializer.Serialize(original) != JsonSerializer.Serialize(draft);

    internal static List<CommandConfig>? Prepare(IEnumerable<CommandConfig> original,
        IEnumerable<CommandConfig> draft, DateTime now)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var result = new List<CommandConfig>();
        foreach (var item in draft)
        {
            if (string.IsNullOrWhiteSpace(item.Keyword) || string.IsNullOrWhiteSpace(item.Name) ||
                string.IsNullOrWhiteSpace(item.Path) || !names.Add(item.Keyword.Trim())) return null;
            var copy = item.Copy();
            copy.Keyword = copy.Keyword.Trim();
            var before = original.FirstOrDefault(x => x.Id == copy.Id);
            if (before == null || HasChanges([before], [copy])) copy.ModifiedAt = now;
            result.Add(copy);
        }
        return result;
    }
}
