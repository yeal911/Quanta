using System.Collections.Concurrent;
using System.IO;
using Quanta.Infrastructure.Logging;
using Quanta.Infrastructure.Storage;
using Quanta.Presentation.Helpers;

namespace Quanta.Domain.Search;

public class FileSearchProvider : ISearchProvider
{
    public string Name => "Files";
    private record Snapshot(DateTime Expires, string[] Paths);
    private readonly ConcurrentDictionary<(string, bool, int, bool), Snapshot> _cache = new();
    private readonly SemaphoreSlim _scan = new(1);

    public void Invalidate() => _cache.Clear();

    private async Task<string[]> EnumerateAsync(string folder, bool recursive, int limit, bool shortcuts, CancellationToken token)
    {
        var key = (folder, recursive, limit, shortcuts);
        if (_cache.TryGetValue(key, out var hit) && hit.Expires > DateTime.UtcNow) return hit.Paths;
        await _scan.WaitAsync(token);
        try
        {
            if (_cache.TryGetValue(key, out hit) && hit.Expires > DateTime.UtcNow) return hit.Paths;
            var paths = await Task.Run(() =>
            {
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = recursive, IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.System | FileAttributes.Hidden
                };
                var files = new List<string>();
                foreach (string path in Directory.EnumerateFiles(folder, shortcuts ? "*.lnk" : "*", options))
                {
                    token.ThrowIfCancellationRequested();
                    files.Add(path);
                    if (files.Count >= limit) break;
                }
                return files.ToArray();
            }, token);
            _cache[key] = new Snapshot(DateTime.UtcNow.AddSeconds(shortcuts ? 120 : 10), paths);
            return paths;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Logger.Debug($"File index skipped a directory ({ex.GetType().Name})");
            return [];
        }
        finally { _scan.Release(); }
    }

    public async Task<List<SearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query)) return [];
        var config = ConfigLoader.Load();
        var settings = config.FileSearchSettings;
        List<SearchResult> results = new();
        async Task SearchFolder(string folder, bool apps)
        {
            if (string.IsNullOrWhiteSpace(folder)) return;
            var files = await EnumerateAsync(folder, apps || settings.Recursive,
                apps ? 5000 : (settings.MaxFiles > 0 ? settings.MaxFiles : 300), apps, cancellationToken);
            foreach (var path in files)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string title = apps ? Path.GetFileNameWithoutExtension(path) : Path.GetFileName(path);
                const StringComparison cmp = StringComparison.OrdinalIgnoreCase;
                double score = title.Equals(query, cmp) ? .99 : title.StartsWith(query, cmp) ? .90
                    : title.Contains(query, cmp) ? .80
                    : apps && config.AppSettings.MatchInitials && NameMatcher.Initials(title).StartsWith(query, cmp) ? .84 : 0;
                if (score == 0) continue;
                var group = apps ? "GroupApp" : "GroupFile";
                results.Add(new SearchResult
                {
                    Id = path, Title = title, Path = path, MatchScore = score, QueryMatch = query,
                    Subtitle = Path.GetDirectoryName(path) ?? "",
                    GroupLabel = LocalizationService.Get(group), GroupOrder = SearchEngine.GetGroupOrder(group),
                    Type = apps ? SearchResultType.Application : SearchResultType.File
                });
            }
        }

        if (config.AppSettings.IndexStartMenu)
        {
            await SearchFolder(Environment.GetFolderPath(Environment.SpecialFolder.Programs), true);
            await SearchFolder(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), true);
        }
        if (settings.Enabled)
        {
            var dirs = settings.Directories is { Count: > 0 } ? settings.Directories :
                new List<string> { Environment.GetFolderPath(Environment.SpecialFolder.Desktop),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads") };
            foreach (var folder in dirs.Distinct(StringComparer.OrdinalIgnoreCase)) await SearchFolder(folder, false);
        }
        return results.DistinctBy(r => r.Id, StringComparer.OrdinalIgnoreCase)
            .OrderByDescending(r => r.MatchScore).Take(settings.MaxResults > 0 ? settings.MaxResults : 8).ToList();
    }
}
