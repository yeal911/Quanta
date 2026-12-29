using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Quanta.Core.Config;
using Quanta.Core.Interfaces;
using Quanta.Domain.Search;
using Quanta.Infrastructure.Logging;
using Quanta.Presentation.Helpers;

namespace Quanta.Infrastructure.System;

public record ClipboardEntry(string Text, DateTime Time)
{
    public Guid Id { get; init; } = Guid.NewGuid();
}

public sealed class ClipboardHistoryService : IClipboardHistoryService
{
    public static readonly ClipboardHistoryService Instance = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quanta"));

    private readonly List<ClipboardEntry> _history = [];
    private readonly string _storagePath;
    private readonly string _legacy;
    private readonly object _gate = new();
    private int _days = 7;
    private bool _persist;
    public bool Paused { get; private set; }
    public bool HasLegacyFile => File.Exists(_legacy);

    internal ClipboardHistoryService(string directory)
    {
        _storagePath = Path.Combine(directory, "clipboard_history.dpapi");
        _legacy = Path.Combine(directory, "clipboard_history.json");
    }

    public void Configure(AppSettings settings)
    {
        lock (_gate)
        {
            Paused = settings.ClipboardPaused;
            _days = Math.Clamp(settings.ClipboardRetentionDays, 1, 365);
            bool wasProtected = _persist;
            _persist = settings.ProtectClipboardHistory;
            if (_persist && !wasProtected && File.Exists(_storagePath))
            {
                try
                {
                    var bytes = ProtectedData.Unprotect(File.ReadAllBytes(_storagePath), null, DataProtectionScope.CurrentUser);
                    _history.AddRange(JsonSerializer.Deserialize<List<ClipboardEntry>>(bytes) ?? []);
                }
                catch (Exception ex) when (ex is CryptographicException or JsonException or IOException or UnauthorizedAccessException)
                {
                    // Do not overwrite an unreadable archive when changing machines or accounts.
                    _persist = false;
                    Logger.Warn($"Clipboard archive unavailable ({ex.GetType().Name})");
                    ToastService.Instance.ShowWarning(LocalizationService.Get("ConfigSaveFailed"));
                    return;
                }
            }
            if (wasProtected && !_persist) File.Delete(_storagePath);
            _history.RemoveAll(x => x.Time < DateTime.UtcNow.AddDays(-_days));
            if (_persist && _history.Count > 0) Save();
            else if (_persist && File.Exists(_storagePath)) File.Delete(_storagePath);
        }
    }

    public void Add(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > 65536) return;
        lock (_gate)
        {
            if (Paused) return;
            _history.RemoveAll(e => e.Text == text || e.Time < DateTime.UtcNow.AddDays(-_days));
            _history.Insert(0, new ClipboardEntry(text, DateTime.UtcNow));
            if (_history.Count > 50) _history.RemoveRange(50, _history.Count - 50);
            Save();
        }
    }

    public void Remove(string id)
    {
        lock (_gate)
        {
            _history.RemoveAll(x => x.Id.ToString() == id);
            Save();
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _history.Clear();
            File.Delete(_storagePath);
            File.Delete(_storagePath + ".tmp");
            File.Delete(_legacy);
        }
    }

    public List<SearchResult> Search(string keyword)
    {
        lock (_gate)
        {
            if (_history.RemoveAll(x => x.Time < DateTime.UtcNow.AddDays(-_days)) > 0) Save();
            return _history.Where(x => x.Text.Contains(keyword, StringComparison.OrdinalIgnoreCase)).Take(20)
                .Select((entry, index) =>
                {
                    var preview = entry.Text.ReplaceLineEndings(" ").Trim();
                    return new SearchResult
                    {
                        Type = SearchResultType.Clipboard, Id = entry.Id.ToString(), Index = index + 1,
                        Title = preview.Length > 80 ? preview[..80] + "…" : preview,
                        Subtitle = entry.Time.ToLocalTime().ToString("g"), Data = entry.Text,
                        GroupLabel = LocalizationService.Get("GroupClip")
                    };
                }).ToList();
        }
    }

    // All persistent mutations run under the same lock, including deletion.
    private void Save()
    {
        if (!_persist) return;
        var bytes = ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(_history), null, DataProtectionScope.CurrentUser);
        Directory.CreateDirectory(Path.GetDirectoryName(_storagePath)!);
        File.WriteAllBytes(_storagePath + ".tmp", bytes);
        File.Move(_storagePath + ".tmp", _storagePath, true);
    }
}
