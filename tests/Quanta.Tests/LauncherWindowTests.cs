using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Quanta.Core.Config;
using Quanta.Core.Interfaces;
using Quanta.Domain.Commands;
using Quanta.Domain.Search;
using Quanta.Infrastructure.Storage;
using Quanta.Infrastructure.System;
using Quanta.Presentation.ViewModels;
using Quanta.Views;
using Xunit;

namespace Quanta.Tests;

[CollectionDefinition("WPF", DisableParallelization = true)]
public sealed class WpfCollection { }

[Collection("WPF")]
public sealed class LauncherWindowTests
{
    // One dispatcher owns the application, resources and all three real window trees.
    // Never show the launcher: its Loaded hook installs the OS hotkey and clipboard listener.
    [Fact]
    public async Task VisibleSelectionParameterLockAndStaleResponses()
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            var dispatcher = Dispatcher.CurrentDispatcher;
            dispatcher.InvokeAsync(async () =>
            {
                try
                {
                    await VerifyAsync();
                    done.TrySetResult();
                }
                catch (Exception error) { done.TrySetException(error); }
                finally { dispatcher.InvokeShutdown(); }
            });
            Dispatcher.Run();
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        await done.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    private static ResourceDictionary Resources(string name) => new()
    {
        Source = new Uri("/Quanta;component/Resources/" + name + ".xaml", UriKind.Relative)
    };

    private static async Task VerifyAsync()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(Resources("Themes/LightTheme"));
        app.Resources.MergedDictionaries.Add(Resources("Controls"));
        using var recorder = new TestRecorder();
        using var hotkey = new HotkeyManager();
        var engine = new FakeLauncher();
        var vm = new MainViewModel(engine, new ConfigLoaderService(), recorder, hotkey);
        var main = new MainWindow(vm, hotkey, new ClipboardMonitor(), recorder);
        app.MainWindow = main;
        var list = (ListBox)main.FindName("ResultsList");
        var input = (TextBox)main.FindName("SearchBox");
        vm.SearchText = "g";
        await engine.Local.Task;
        Assert.Equal("g", input.Text);
        Assert.Equal(new[] { "g", "gh", "git" }, list.Items.Cast<SearchResult>().Select(r => r.Id));
        vm.SelectNextCommand.Execute(null);
        Assert.Equal("gh", vm.GetTabAction().Keyword);
        engine.Late.SetResult([Row("gitlab"), Row("g"), Row("gh"), Row("git")]);
        await WaitUntil(() => !vm.IsLoading);
        Assert.Equal(2, list.SelectedIndex);
        Assert.Equal("gh", vm.SelectedResult?.Id);
        Assert.Equal("Ctrl+3", vm.SelectedResult?.Shortcut);
        vm.SwitchToParamModeCommand.Execute("gh");
        vm.InputText = "C++ & 中文";
        vm.ExecuteByIndexCommand.Execute(0);
        Assert.Empty(engine.Invocations);
        await vm.ActivateAsync(false);
        Assert.Equal(("gh", "C++ & 中文"), Assert.Single(engine.Invocations));
        vm.SwitchToNormalModeCommand.Execute(null);
        await WaitUntil(() => !vm.IsLoading);
        Assert.Equal("g", input.Text);
        vm.ExecuteByIndexCommand.Execute(2);
        Assert.Equal("gh", engine.Invocations.Last().Id);
        vm.SearchText = "slow";
        await vm.ActivateAsync(false);
        Assert.Equal(2, engine.Invocations.Count);
        await engine.SlowStarted.Task;
        vm.SearchText = "fast";
        await WaitUntil(() => !vm.IsLoading);
        engine.Slow.SetResult([Row("obsolete")]);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Assert.Equal("fast", vm.SelectedResult?.Id);

        // Render only synthetic rows. Settings captures are opt-in for disposable CI runners.
        var path = Environment.GetEnvironmentVariable("QUANTA_SNAPSHOT_DIR");
        foreach (string theme in new[] { "Light", "Dark" })
        {
            app.Resources.MergedDictionaries[0] = Resources("Themes/" + theme + "Theme");
            main.UpdateThemeIcon(theme == "Dark");
            vm.SearchText = "g";
            await WaitUntil(() => !vm.IsLoading);
            vm.SelectedIndex = 2;
            Capture(main, 540, 326, path, theme + "-launcher");
            vm.SearchText = "record";
            await WaitUntil(() => !vm.IsLoading);
            Capture(main, 540, 196, path, theme + "-options");
            if (string.IsNullOrEmpty(path)) continue;
            var settings = new CommandSettingsWindow();
            settings.Commands.Clear();
            foreach (var cmd in FakeLauncher.Sample()) settings.Commands.Add(cmd.CommandConfig!);
            ((Grid)settings.FindName("PanelGeneral")).Visibility = Visibility.Collapsed;
            ((Grid)settings.FindName("PanelCommands")).Visibility = Visibility.Visible;
            Capture(settings, 940, 590, path, theme + "-commands");
            Assert.Equal(Visibility.Collapsed, ((TextBlock)settings.FindName("AutoSaveIndicator")).Visibility);
            Assert.True(((DataGrid)settings.FindName("CommandsGrid")).Columns[3].ActualWidth >= 200);
            var overlay = new RecordingOverlayWindow(recorder, "");
            overlay.ApplyLocalization();
            ((FrameworkElement)overlay.FindName("LoadingOverlay")).Visibility = Visibility.Collapsed;
            ((FrameworkElement)overlay.FindName("MainContent")).Opacity = 1;
            ((TextBlock)overlay.FindName("InfoTextBlock")).Text = "02:14 | 1.05 MB";
            ((ProgressBar)overlay.FindName("Level")).Value = .58;
            var recording = Path.Combine(AppContext.BaseDirectory, "Resources", "imgs", "recording.gif");
            if (File.Exists(recording))
                ((Image)overlay.FindName("RecordingIcon")).Source = new BitmapImage(new Uri(recording));
            ((Border)overlay.FindName("DeviceInfoBorder")).Visibility = Visibility.Visible;
            var device = (TextBlock)overlay.FindName("MicDeviceText");
            device.Text = "Mic · USB Audio";
            device.Visibility = Visibility.Visible;
            Capture(overlay, 238, 228, path, theme + "-recording");
            overlay.Close();
        }
        if (!string.IsNullOrEmpty(path)) await MeasureLocalSearchAsync(path);
        main.Close();
    }

    // CI diagnostics, with the real launcher pipeline but without opening a window, launching
    // processes or contacting any service. Timing is informational on shared Windows hosts.
    private static async Task MeasureLocalSearchAsync(string output)
    {
        var directory = Directory.CreateTempSubdirectory("quanta-timing-");
        try
        {
            using var usage = new UsageTracker(Path.Combine(directory.FullName, "usage.json"));
            var engine = new SearchEngine(usage, new CommandRouter(usage), new FileSearchProvider(),
                new WindowManager(), SearchResultScorer.Instance, ExecutablePathCache.Instance);
            using var recorder = new TestRecorder();
            using var hotkey = new HotkeyManager();
            var model = new MainViewModel(engine, new ConfigLoaderService(), recorder, hotkey);
            var elapsed = new List<double>();
            for (int i = 0; i < 42; i++)
            {
                string keyword = i % 2 == 0 ? "notepad" : "calc";
                var ready = new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
                var timer = System.Diagnostics.Stopwatch.StartNew();
                void Changed(object? sender, System.ComponentModel.PropertyChangedEventArgs args)
                {
                    if (args.PropertyName == nameof(model.SelectedResult) && model.SelectedResult?.CanExecute == true)
                        ready.TrySetResult(timer.Elapsed.TotalMilliseconds);
                }
                model.PropertyChanged += Changed;
                model.SearchText = keyword;
                double ms = await ready.Task.WaitAsync(TimeSpan.FromSeconds(5));
                model.PropertyChanged -= Changed;
                Assert.Equal(keyword, model.SelectedResult!.CommandConfig?.Keyword);
                if (i >= 2) elapsed.Add(ms);
            }
            elapsed.Sort();
            string content = string.Concat(Enumerable.Repeat("北京 México · ", 32));
            long before = GC.GetTotalAllocatedBytes(true);
            var qr = Assert.Single(await engine.SearchAsync("qr " + content));
            long bytes = GC.GetTotalAllocatedBytes(true) - before;
            Assert.True(qr.CanExecute);
            File.WriteAllText(Path.Combine(output, "search-timing.txt"), FormattableString.Invariant(
                $"40 warm exact matches (30 ms debounce included): P50 {elapsed[19]:F1} ms, P95 {elapsed[37]:F1} ms.\nQR preview, {content.Length} chars, process allocation delta: {bytes} bytes.\n"));
        }
        finally { directory.Delete(true); }
    }

    private static void Capture(Window window, int width, int height, string? output, string name)
    {
        var content = (FrameworkElement)window.Content;
        content.Measure(new Size(width, height));
        content.Arrange(new Rect(0, 0, width, height));
        content.UpdateLayout();
        Assert.True(content.ActualWidth > 0);
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        var pixels = new byte[width * height * 4];
        bitmap.CopyPixels(pixels, width * 4, 0);
        Assert.True(pixels.Distinct().Count() > 10, "Blank render: " + name);
        if (string.IsNullOrWhiteSpace(output)) return;
        Directory.CreateDirectory(output);
        using var file = File.Create(Path.Combine(output, name + ".png"));
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        encoder.Save(file);
    }

    private static async Task WaitUntil(Func<bool> predicate)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (!predicate()) await Task.Delay(10, limit.Token);
    }

    private static SearchResult Row(string key) => new()
    {
        Id = key, Title = key, GroupLabel = key == "gh" ? "Git" : "Web",
        Type = SearchResultType.CustomCommand, QueryMatch = "g",
        CommandConfig = new CommandConfig
        {
            Keyword = key, Name = key switch { "g" => "Google", "gh" => "GitHub", "gitlab" => "GitLab", _ => "Git" },
            Path = "https://" + (key == "gh" ? "github" : key == "g" ? "google" : key) + ".com/search?q={param}"
        }
    };

    private sealed class FakeLauncher : ILauncher
    {
        internal TaskCompletionSource Local { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource SlowStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<List<SearchResult>> Late { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal TaskCompletionSource<List<SearchResult>> Slow { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        internal List<(string Id, string Input)> Invocations { get; } = [];
        internal static List<SearchResult> Sample() => [Row("g"), Row("gh"), Row("git")];

        public Task<List<SearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default,
            Action<List<SearchResult>>? publishLocal = null)
        {
            if (query == "record") return Task.FromResult(new List<SearchResult>
            {
                new() { Type = SearchResultType.RecordCommand, Title = "record",
                    RecordData = new RecordCommandData { OutputPath = @"C:\Recordings" } }
            });
            if (query == "slow") { SlowStarted.TrySetResult(); return Slow.Task; }
            if (query != "g") return Task.FromResult(new List<SearchResult> { Row(query) });
            publishLocal?.Invoke(Sample());
            Local.TrySetResult();
            return Late.Task;
        }

        public Task<bool> ExecuteResultAsync(SearchResult result, string param = "", string query = "",
            bool alternate = false, Func<CommandConfig, bool>? confirm = null)
        {
            Invocations.Add((result.Id, param));
            return Task.FromResult(false);
        }
    }
}
