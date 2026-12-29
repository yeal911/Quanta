global using System.IO;
using System.Globalization;
using Quanta.Core.Config;
using Quanta.Core.Interfaces;
using Quanta.Domain.Commands;
using Quanta.Domain.Search;
using Quanta.Infrastructure.System;
using Quanta.Presentation.Helpers;
using Quanta.Presentation.ViewModels;
using Xunit;

namespace Quanta.Tests;

public sealed class LauncherPolicyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "quanta-" + Guid.NewGuid().ToString("N"));
    private readonly UsageTracker _usage;

    public LauncherPolicyTests() => _usage = new UsageTracker(Path.Combine(_dir, "usage.json"));
    public void Dispose()
    {
        _usage.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }

    [Theory]
    [InlineData("shutdown")]
    [InlineData("restart")]
    [InlineData("emptybin")]
    [InlineData("sleep")]
    [InlineData("lock")]
    public void OnlyExplicitCommandsCanReachConfirmation(string keyword)
    {
        var row = new SearchResult { Type = SearchResultType.CustomCommand,
            CommandConfig = SearchEngine.GetBuiltInCommands().Single(c => c.Keyword == keyword) };
        int prompts = 0, calls = 0;
        void Attempt(string query, bool accept)
        {
            if (CommandPolicy.Authorize(row, query, _ => { prompts++; return accept; })) calls++;
        }
        Attempt(keyword[..2], true);
        Attempt("", true);
        Assert.Equal(0, prompts);
        Attempt(keyword, false);
        Assert.Equal(0, calls);
        Attempt(keyword.ToUpperInvariant(), true);
        Assert.Equal(1, calls);
        Assert.Equal(2, prompts);
    }

    [Theory]
    [InlineData("255,165,0", "#FFA500")]
    [InlineData("rgb(230, 126, 34)", "#E67E22")]
    [InlineData("hsl(28,79%,52%)", "#E57E24")]
    [InlineData("0, 0%, 50%", "#808080")]
    [InlineData("#123", "#112233")]
    public async Task ColorSamplesProvideThreeFormats(string input, string hex)
    {
        var row = await new CommandRouter(_usage).TryHandleCommandAsync(input);
        Assert.Equal(SearchResultType.Color, row!.Type);
        Assert.Equal(hex, row.CopyValue);
        Assert.StartsWith("rgb(", row.ColorInfo!.Rgb);
        Assert.StartsWith("hsl(", row.ColorInfo.Hsl);
    }

    [Theory]
    [InlineData("my-app")]
    [InlineData("quanta-v2")]
    [InlineData("rgb(0,0,0")]
    [InlineData("rgb(256,0,0)")]
    [InlineData("hsl(0,101%,50%)")]
    public async Task NonToolQueriesRemainSearchable(string input) =>
        Assert.Null(await new CommandRouter(_usage).TryHandleCommandAsync(input));

    [Theory]
    [InlineData("123", "123", 123)]
    [InlineData("2^-3", "0.125", .125)]
    [InlineData("log(100)", "4.60517018598809", 4.60517018598809)]
    [InlineData("1 kg to lbs", "2.2 lbs", 2.2046226218)]
    [InlineData("-5 c to f", "23 f", 23)]
    [InlineData("36 km/h to mph", "22.37 mph", 22.3693629205)]
    [InlineData("1 gallon to l", "3.79 l", 3.785411784)]
    [InlineData("1 acre to m2", "4046.86 m2", 4046.8564224)]
    [InlineData("1 acre to m²", "4046.86 m²", 4046.8564224)]
    public async Task ReadmeSamplesRouteToCorrectDisplayAndCopy(string query, string display, double value)
    {
        var row = await new CommandRouter(_usage).TryHandleCommandAsync(query);
        Assert.NotNull(row);
        Assert.Equal(display, row.Title.TrimStart('≈', ' '));
        Assert.True(row.CanExecute);
        Assert.Equal(value, double.Parse(row.CopyValue!, CultureInfo.InvariantCulture), 8);
    }

    [Theory]
    [InlineData("json {bad}")]
    [InlineData("base64d !!!")]
    [InlineData("calc 3+")]
    [InlineData("calc sqrt(-1)")]
    public async Task ErrorRowsNeverChangeClipboard(string query)
    {
        var row = await new CommandRouter(_usage).TryHandleCommandAsync(query);
        Assert.NotNull(row);
        Assert.False(row.CanExecute);
        Assert.False(ResultClipboard.TryCopy(row, false, _ => Assert.Fail("unexpected clipboard write")));
    }

    private sealed class Rates(bool available) : IExchangeRateService
    {
        public Dictionary<string, string> SupportedCurrencies => new();
        public Task<ExchangeRateResult> ConvertAsync(double amount, string fromCurrency, string toCurrency,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult(new ExchangeRateResult
            {
                Success = available, Amount = amount * 18.25, Result = available ? "1,825.00" : "unavailable",
                UnitRate = "1 USD = 18.25 MXN"
            });
        }
    }

    [Fact]
    public async Task CurrencyCopyNeverUsesTheRateOrAnError()
    {
        var router = new CommandRouter(_usage, new Rates(true));
        var row = await router.TryHandleCommandAsync("100 USD to MXN");
        Assert.NotNull(row);
        Assert.Equal("1825.00", row.CopyValue);
        Assert.Equal("1,825.00 MXN", row.AlternateCopy);
        var missing = await new CommandRouter(_usage, new Rates(false)).TryHandleCommandAsync("100 USD to MXN");
        Assert.False(missing!.CanExecute);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            router.TryHandleCommandAsync("100 USD to MXN", new CancellationToken(true)));
    }

    [Fact]
    public void ParameterExpansionIsEncodedOnce()
    {
        var cmd = new CommandConfig { Type = "Url", Path = "https://example.org/?q={%p}" };
        Assert.True(CommandPolicy.HasParameter(cmd));
        Assert.Equal("https://example.org/?q=%E4%B8%AD%20%2B%26%23", CommandPolicy.Expand(cmd, "中 +&#").Path);
        cmd.Type = "Program";
        cmd.Arguments = "{query}";
        Assert.Equal("{%p}", CommandPolicy.Expand(cmd, "{%p}").Arguments);
    }

    [Fact]
    public void InitialsAndPinsCannotOutrankExplicitKeywords()
    {
        Assert.Equal("jsb", NameMatcher.Initials("记事本"));
        var cmd = new CommandConfig { Keyword = "notes", Name = "记事本", Aliases = "pad, memo", Pinned = true };
        var score = NameMatcher.Match(cmd, "jsb", true, SearchResultScorer.Instance);
        Assert.True(score > 0);
        Assert.Equal(0, NameMatcher.Match(cmd, "jsb", false, SearchResultScorer.Instance));
        Assert.True(NameMatcher.Match(cmd, "memo", false, SearchResultScorer.Instance) > 0);
        var exact = new SearchResult { CommandConfig = new() { Keyword = "jsb" }, MatchScore = 1 };
        var pinned = new SearchResult { CommandConfig = cmd, MatchScore = score };
        Assert.Equal(new[] { exact, pinned }, SearchEngine.OrderResults([pinned, exact], 2));
    }

    [Fact]
    public void SessionHistoryIsLosslessAndClearRemovesLegacyCopies()
    {
        var history = new ClipboardHistoryService(_dir);
        const string raw = "  \tline 1\r\n  line 2 \n";
        history.Add(raw);
        var row = Assert.Single(history.Search("LINE 2"));
        Assert.Equal(raw, row.CopyValue);
        Assert.Empty(new ClipboardHistoryService(_dir).Search(""));
        history.Configure(new AppSettings { ClipboardPaused = true });
        history.Add("unwanted");
        Assert.Single(history.Search(""));
        history.Remove(row.Id);
        Assert.Empty(history.Search(""));
        Directory.CreateDirectory(_dir);
        var legacy = Path.Combine(_dir, "clipboard_history.json");
        Assert.False(File.Exists(legacy));
        File.WriteAllText(legacy, "old file");
        history.Clear();
        Assert.False(File.Exists(legacy));
    }

    [Fact]
    public void ProtectedHistoryRoundTripsAndCanBeDisabled()
    {
        var history = new ClipboardHistoryService(_dir);
        var options = new AppSettings { ProtectClipboardHistory = true };
        history.Configure(options);
        history.Add("  test text\n");
        var reopened = new ClipboardHistoryService(_dir);
        reopened.Configure(options);
        Assert.Equal("  test text\n", Assert.Single(reopened.Search("")).CopyValue);
        reopened.Configure(new AppSettings());
        Assert.False(File.Exists(Path.Combine(_dir, "clipboard_history.dpapi")));
    }

    [Fact]
    public void PasteRequiresSameWindowControlProcessAndClipboardVersion()
    {
        var target = new PasteTarget((IntPtr)11, (IntPtr)22, uint.MaxValue);
        Assert.True(target.Matches(target, 42, 42));
        Assert.False(target.Matches(target with { Focus = (IntPtr)44 }, 42, 42));
        Assert.False(target.Matches(target with { Window = (IntPtr)55 }, 42, 42));
        Assert.False(target.Matches(target with { ProcessId = 99 }, 42, 42));
        Assert.False(target.Matches(target, 42, 43));
    }

    [Fact]
    public void ConflictingOrUnsavedHotkeyPreservesRegistration()
    {
        var active = new HashSet<int>();
        using var manager = new HotkeyManager
        {
            Register = (_, id, _, vk) => vk != 'Q' && active.Add(id),
            Release = (_, id) => active.Remove(id)
        };
        Assert.True(manager.Reregister(new HotkeyConfig { Key = "R" }));
        int original = Assert.Single(active);
        Assert.False(manager.TryChange(new HotkeyConfig { Key = "Q" }, () => throw new Exception()));
        Assert.False(manager.TryChange(new HotkeyConfig { Key = "B" }, () => false));
        Assert.Equal(original, Assert.Single(active));
        Assert.True(manager.TryChange(new HotkeyConfig { Key = "B" }, () => true));
        Assert.NotEqual(original, Assert.Single(active));
        Assert.True(manager.TryChange(new HotkeyConfig { Key = "", Modifier = "" }, () => true));
        Assert.Empty(active);
    }

    [Fact]
    public void EditingDraftCannotChangeLiveCommandOrStampSelection()
    {
        var cmd = new CommandConfig { Name = "Notes", Keyword = "n", Path = "notes.exe" };
        var draft = cmd.Copy();
        var later = cmd.ModifiedAt.AddDays(1);
        var unchanged = Assert.Single(CommandDraft.Prepare([cmd], [draft], later)!);
        Assert.Equal(cmd.ModifiedAt, unchanged.ModifiedAt);
        draft.Name = "Edited";
        Assert.Equal("Notes", cmd.Name);
        Assert.Equal(later, Assert.Single(CommandDraft.Prepare([cmd], [draft], later)!).ModifiedAt);
        draft.Keyword = " N ";
        Assert.Null(CommandDraft.Prepare([cmd], [cmd, draft], later));
    }

    [Fact]
    public void WindowUsesNegativeMonitorOriginAndTaskbarOffset()
    {
        var area = new System.Drawing.Rectangle(-1920, 70, 1920, 1010);
        Assert.Equal((-1365, 315), WindowPlacement.Position(area, 810, 765, false));
    }

    [Theory]
    [InlineData(RecordingState.Recording)]
    [InlineData(RecordingState.Paused)]
    [InlineData(RecordingState.Stopping)]
    public async Task ExitWaitsForRealSaveCompletion(RecordingState state)
    {
        using var recorder = new TestRecorder { State = state };
        if (state != RecordingState.Stopping)
        {
            Assert.False(await RecordingExit.CanExitAsync(recorder, () => false));
            Assert.Equal(0, recorder.Stops);
        }
        var exit = RecordingExit.CanExitAsync(recorder, () => true);
        Assert.False(exit.IsCompleted);
        recorder.Saved.SetResult(true);
        Assert.True(await exit);
        Assert.Equal(1, recorder.Stops);
        using var failing = new TestRecorder { State = state };
        failing.Saved.SetResult(false);
        Assert.False(await RecordingExit.CanExitAsync(failing, () => true));
    }
}

internal sealed class TestRecorder : IRecordingService
{
    public RecordingState State { get; set; }
    public int Stops { get; private set; }
    public TaskCompletionSource<bool> Saved { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public string OutputFilePath => "";
    public event EventHandler<RecordingProgressEventArgs>? ProgressUpdated { add { } remove { } }
    public event EventHandler<string>? ErrorOccurred { add { } remove { } }
    public event EventHandler<RecordingState>? StateChanged { add { } remove { } }
    public event EventHandler<string>? RecordingSaved { add { } remove { } }
    public event EventHandler<(string? MicName, string? SpeakerName)>? DeviceChanged { add { } remove { } }
    public Task<bool> StartAsync(RecordingSettings settings, string path) => throw new NotSupportedException();
    public void Pause() { }
    public void Resume() { }
    public async Task<bool> StopAsync()
    {
        Stops++;
        var success = await Saved.Task;
        State = RecordingState.Idle;
        return success;
    }
    public Task<bool> DiscardAsync() => throw new NotSupportedException();
    public void Dispose() { }
}
