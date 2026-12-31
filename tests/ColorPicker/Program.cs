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
        ClickAtPointer();
        await WaitUntil(() => main.Opacity == 1 && vm.SelectedResult?.HasColor == true);
        Check(Clipboard.GetText() == "unchanged", "Picking alone does not copy");
        foreach (var theme in new[] { "Light", "Dark" })
        {
            Application.Current.Resources.MergedDictionaries[0] = Theme(theme);
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            var buttons = Descendants(list).OfType<Button>().Where(b => b.IsVisible).ToArray();
            Check(buttons.Select(b => b.Content).SequenceEqual(new[] { "#4285F4", "rgb(66, 133, 244)" }),
                theme + " displays only HEX and RGB");
            foreach (var button in buttons)
            {
                await Click(button);
                await WaitUntil(() => Clipboard.GetText() == (string)button.Content);
                Check((string)button.Tag == "Copied" && main.IsVisible && vm.SelectedResult?.HasColor == true,
                    theme + " copies only " + button.Content);
            }
        }
        main.Close();
        backdrop.Close();
    }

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

    private static async Task WaitUntil(Func<bool> ready)
    {
        var end = DateTime.UtcNow.AddSeconds(5);
        while (!ready())
        {
            if (DateTime.UtcNow >= end) throw new TimeoutException("WPF state did not settle");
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
