using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Runtime.CompilerServices;
using Quanta.Helpers;
using Quanta.Models;
using Quanta.Services;
using Quanta.ViewModels;
using Quanta.Views;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Resources.MergedDictionaries.Add(Theme("Light"));
        app.Startup += async (_, _) =>
        {
            try
            {
                await Verify().WaitAsync(TimeSpan.FromSeconds(30));
                app.Shutdown(0);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine(ex);
                app.Shutdown(1);
            }
        };
        return app.Run();
    }

    private static ResourceDictionary Theme(string name) => new()
    {
        Source = new Uri($"/Quanta;component/Resources/Themes/{name}Theme.xaml", UriKind.Relative)
    };

    private static void Check(bool passed, string test)
    {
        if (!passed) throw new InvalidOperationException(test);
        Console.WriteLine("[check] " + test);
    }

    private static async Task Verify()
    {
        using var usage = new UsageTracker();
        var router = new CommandRouter(usage);
        var engine = new SearchEngine(usage, router, new FileSearchProvider());
        var vm = new MainViewModel(engine, usage);
        vm.SearchText = "col";
        vm.SearchText = " COLOR ";
        Check(vm.SelectedResult is { Type: SearchResultType.ColorPicker, HasColor: false, Index: 1 },
            "Exact command is ready for immediate Enter");
        await Task.Delay(100);
        Check(vm.Results.Count(r => r.Type == SearchResultType.ColorPicker) == 1, "No stale or duplicate results");
        Check((await engine.SearchAsync("colo")).Any(r => r.Type == SearchResultType.ColorPicker), "Prefix discovery");
        foreach (var (hex, rgb) in new[] { ("#000000", "rgb(0, 0, 0)"), ("#FFFFFF", "rgb(255, 255, 255)"),
                     ("#0180FE", "rgb(1, 128, 254)") })
        {
            var result = await router.TryHandleCommandAsync(hex);
            Check(result?.ColorInfo is { Hsl.Length: > 0 } info && info.Hex == hex && info.Rgb == rgb &&
                  result.Data is CommandResult { Success: true } data && data.Output == hex, "Format " + hex);
        }

        // 仅在一次性托管 Windows 运行器上打开窗口和使用系统剪贴板。
        if (Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted") return;
        using var hotkey = new HotkeyManager();
        using var recording = new RecordingService();
        var main = new MainWindow(vm, hotkey, new ClipboardMonitor(), recording);
        Application.Current.MainWindow = main;
        var backdrop = new Window
        {
            WindowStyle = WindowStyle.None, WindowState = WindowState.Maximized,
            ResizeMode = ResizeMode.NoResize, Background = new SolidColorBrush(Color.FromRgb(66, 133, 244))
        };
        backdrop.Show();
        main.Show();
        await Task.Delay(300);
        main.ShowWindow();
        await Task.Delay(200);

        var input = (TextBox)main.FindName("SearchBox");
        var list = (ListBox)main.FindName("ResultsList");
        Clipboard.SetText("unchanged");
        input.Text = "color";
        Check(list.SelectedItem is SearchResult { Type: SearchResultType.ColorPicker }, "Launcher selects color");
        KeyDown(main, Key.Enter);
        var picker = await WaitForPicker();
        Check(Clipboard.GetText() == "unchanged", "Starting the picker does not copy");
        KeyDown(picker, Key.Escape);
        await WaitUntil(() => main.Opacity == 1);
        Check(Clipboard.GetText() == "unchanged" && vm.SelectedResult?.Type == SearchResultType.ColorPicker,
            "Escape preserves clipboard and command");

        KeyDown(main, Key.Enter);
        picker = await WaitForPicker();
        mouse_event(0x0008, 0, 0, 0, UIntPtr.Zero); // right down
        mouse_event(0x0010, 0, 0, 0, UIntPtr.Zero); // right up
        await WaitUntil(() => main.Opacity == 1);
        Check(Clipboard.GetText() == "unchanged" && !picker.IsMouseCaptured,
            "Right-click releases capture without copying");

        // 用鼠标点击启动器的命令行，确保这一击不会立即确认颜色。
        await Click((ListBoxItem)list.ItemContainerGenerator.ContainerFromIndex(0));
        picker = await WaitForPicker();
        var hexPreview = (TextBlock)picker.FindName("Hex");
        await WaitUntil(() => hexPreview.Text == "#4285F4");
        Check(picker.IsMouseCaptured && main.Opacity == 0, "Live preview samples the test surface with launcher hidden");
        SetCursorPos(1, 1);
        await WaitUntil(() => picker.PointToScreen(new Point()) is { X: < 50, Y: < 50 });
        Check(picker.PointToScreen(new Point()) is { X: > 1, Y: > 1 } && hexPreview.Text == "#4285F4",
            "Top-left edge keeps the center pixel and preview in bounds");
        backdrop.Background = new SolidColorBrush(Color.FromRgb(3, 127, 244));
        await WaitUntil(() => hexPreview.Text == "#037FF4");
        Check(((TextBlock)picker.FindName("Rgb")).Text == "rgb(3, 127, 244)", "Live RGB follows screen changes");
        backdrop.Background = new SolidColorBrush(Color.FromRgb(66, 133, 244));
        var bottom = backdrop.PointToScreen(new Point(backdrop.ActualWidth - 40, backdrop.ActualHeight - 40));
        SetCursorPos((int)bottom.X, (int)bottom.Y);
        await WaitUntil(() => hexPreview.Text == "#4285F4");
        await WaitUntil(() => picker.PointToScreen(new Point()) is { X: > 50, Y: > 50 });
        var corner = picker.PointToScreen(new Point(picker.ActualWidth, picker.ActualHeight));
        Check(corner.X < bottom.X && corner.Y < bottom.Y, "Preview flips away from the lower-right edge");
        Check(Shortcut(picker, "Hex") == "Ctrl+1" && Shortcut(picker, "Rgb") == "Ctrl+2",
            "Default shortcuts shown beside the live values");
        ClickAtPointer();
        await Task.Delay(120);
        KeyDown(picker, Key.Enter);
        await Press(0x11, 0x33); // Ctrl+3
        Check(picker.IsMouseCaptured && main.Opacity == 0 && Clipboard.GetText() == "unchanged",
            "Left-click, Enter and unbound keys do not copy or exit");

        async Task CopyAndExit(ColorPickerWindow window, string expected, params byte[] keys)
        {
            bool flashed = false;
            void DetectFlash(object? sender, EventArgs args) => flashed |= main.IsVisible && main.Opacity > 0;
            CompositionTarget.Rendering += DetectFlash;
            try
            {
                await Press(keys);
                await WaitUntil(() => !main.IsVisible && !window.IsVisible);
                await Task.Delay(150);
                Check(!flashed && !window.IsMouseCaptured && vm.SearchText == "" && Clipboard.GetText() == expected,
                    $"Copy {expected} and exit without showing the launcher");
            }
            finally { CompositionTarget.Rendering -= DetectFlash; }
        }

        async Task<ColorPickerWindow> Reopen()
        {
            main.ToggleVisibility();
            await WaitUntil(() => main.IsVisible && main.Opacity == 1);
            input.Text = "color";
            KeyDown(main, Key.Enter);
            var active = await WaitForPicker();
            await WaitUntil(() => ((TextBlock)active.FindName("Hex")).Text == "#4285F4");
            return active;
        }

        await CopyAndExit(picker, "#4285F4", 0x11, 0x31); // Ctrl+1
        Application.Current.Resources.MergedDictionaries[0] = Theme("Dark");
        await CopyAndExit(await Reopen(), "rgb(66, 133, 244)", 0x11, 0x32); // Ctrl+2

        var settings = new CommandSettingsWindow(engine);
        settings.Show();
        await WaitUntil(() => ((Grid)settings.FindName("PanelCommands")).Opacity == 1 &&
            ((Grid)settings.FindName("PanelCommands")).IsVisible);
        await Click((Button)settings.FindName("MenuGeneral"));
        var hexBox = (TextBox)settings.FindName("ColorHexShortcutBox");
        var rgbBox = (TextBox)settings.FindName("ColorRgbShortcutBox");
        await WaitUntil(() => hexBox.IsVisible && ((Grid)settings.FindName("PanelGeneral")).Opacity == 1);
        Check(hexBox.Text == "Ctrl+1" && rgbBox.Text == "Ctrl+2", "Old config gets both defaults in General");
        await Click(hexBox);
        await WaitUntil(() => hexBox.IsKeyboardFocused);
        await Press(0x11, 0x32);
        Check(hexBox.Text == "Ctrl+1" && rgbBox.Text == "Ctrl+2" &&
            ((TextBlock)settings.FindName("ColorShortcutHelp")).Text == LocalizationService.Get("ColorShortcutConflict"),
            "Conflicting shortcut rejected without losing either setting");
        await Press(0x11, 0x10, 0x48); // Ctrl+Shift+H
        await WaitUntil(() => hexBox.Text == "Ctrl+Shift+H");
        await Click(rgbBox);
        await WaitUntil(() => rgbBox.IsKeyboardFocused);
        await Press(0x77); // F8
        await WaitUntil(() => rgbBox.Text == "F8");
        settings.Close();
        var saved = ConfigLoader.Reload().AppSettings;
        Check(saved.ColorHexShortcut == "Ctrl+Shift+H" && saved.ColorRgbShortcut == "F8",
            "Both customized shortcuts persist after a config reload");

        picker = await Reopen();
        Check(Shortcut(picker, "Hex") == "Ctrl+Shift+H" && Shortcut(picker, "Rgb") == "F8",
            "Custom bindings shown without restarting");
        await Press(0x11, 0x31);
        await Press(0x11, 0x32);
        Check(picker.IsMouseCaptured && Clipboard.GetText() == "rgb(66, 133, 244)", "Previous bindings inactive");
        await CopyAndExit(picker, "#4285F4", 0x11, 0x10, 0x48);
        await CopyAndExit(await Reopen(), "rgb(66, 133, 244)", 0x77);

        // 手动输入色值的转换和复制仍然可用。
        main.ToggleVisibility();
        await WaitUntil(() => main.IsVisible && main.Opacity == 1);
        input.Text = "#4285F4";
        await WaitUntil(() => vm.SelectedResult?.HasColor == true);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        var buttons = Descendants(list).OfType<Button>().Where(b => b.IsVisible &&
            b.DataContext is SearchResult { HasColor: true }).ToArray();
        Check(buttons.Length == 3, "Typed colors still show HEX, RGB and HSL");
        foreach (var button in buttons)
        {
            await Click(button);
            await WaitUntil(() => Clipboard.GetText() == (string)button.Content);
            Check((string)button.Tag == "Copied" && main.IsVisible, "Typed color still copies " + button.Content);
        }
        main.Close();
        backdrop.Close();
    }

    private static string Shortcut(ColorPickerWindow window, string format) =>
        ((TextBlock)window.FindName(format + "Shortcut")).Text;

    private static async Task Press(params byte[] keys)
    {
        try
        {
            foreach (var key in keys) keybd_event(key, 0, 0, UIntPtr.Zero);
            await Task.Delay(50);
        }
        finally
        {
            foreach (var key in keys.Reverse()) keybd_event(key, 0, 2, UIntPtr.Zero);
        }
        await Task.Delay(50);
    }

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

    private static async Task Click(FrameworkElement target)
    {
        var point = target.PointToScreen(new Point(target.ActualWidth / 2, target.ActualHeight / 2));
        SetCursorPos((int)point.X, (int)point.Y);
        await WaitUntil(() => target.IsMouseOver);
        ClickAtPointer();
    }

    private static void ClickAtPointer()
    {
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero); // left down
        mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); // left up
    }

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extra);

    private static async Task<ColorPickerWindow> WaitForPicker()
    {
        ColorPickerWindow? Picker() => Application.Current.Windows.OfType<ColorPickerWindow>().FirstOrDefault();
        await WaitUntil(() => Picker() is { IsMouseCaptured: true, Opacity: 1 });
        return Picker()!;
    }

    private static void KeyDown(Window target, Key key) =>
        target.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, key)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static async Task WaitUntil(Func<bool> ready, [CallerArgumentExpression("ready")] string? check = null)
    {
        var end = DateTime.UtcNow.AddSeconds(5);
        while (!ready())
        {
            if (DateTime.UtcNow >= end) throw new TimeoutException($"WPF state did not settle: {check}");
            await Task.Delay(30);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var item in Descendants(child)) yield return item;
        }
    }
}
