using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Quanta.Helpers;
using Quanta.Services;
using Media = System.Windows.Media;

namespace Quanta.Views;

/// <summary>前台取色浮窗。只在本窗口激活期间捕获鼠标，不安装全局钩子。</summary>
public partial class ColorPickerWindow : Window
{
    private readonly ScreenColorSampler _sampler = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(33) };
    private readonly Media.SolidColorBrush _brush = new();
    private IntPtr _handle;
    private bool _closing;

    private readonly (ColorPickerShortcut Hex, ColorPickerShortcut Rgb) _shortcuts;
    internal Exception? Failure { get; private set; }

    public ColorPickerWindow()
    {
        InitializeComponent();
        Title = LocalizationService.Get("BuiltinCmd_color");
        _shortcuts = ColorPickerShortcut.Read(ConfigLoader.Load().AppSettings);
        HexShortcut.Text = _shortcuts.Hex.ToString();
        RgbShortcut.Text = _shortcuts.Rgb.ToString();
        Hint.Text = LocalizationService.Get("ColorPickerHint");
        Magnifier.Source = _sampler.Preview;
        Swatch.Background = _brush;
        _timer.Tick += (_, _) => RefreshSample();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        if (_closing) return;
        _handle = new WindowInteropHelper(this).Handle;
        Focus();
        if (!IsActive || !CaptureMouse())
        {
            Failure = new InvalidOperationException("Could not capture the pointer.");
            Close();
            return;
        }

        if (!RefreshSample()) return;
        Opacity = 1;
        _timer.Start();
    }

    private bool RefreshSample()
    {
        if (_closing) return false;
        try
        {
            var color = _sampler.Sample(_handle);
            var current = Media.Color.FromRgb(color.R, color.G, color.B);
            if (current != _brush.Color)
            {
                _brush.Color = current;
                Hex.Text = $"#{color.R:X2}{color.G:X2}{color.B:X2}";
                Rgb.Text = $"rgb({color.R}, {color.G}, {color.B})";
            }
            return true;
        }
        catch (Exception ex)
        {
            Failure = ex;
            Close();
            return false;
        }
    }

    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Right) Close();
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }

        var shortcut = ColorPickerShortcut.FromEvent(e);
        if (shortcut != _shortcuts.Hex && shortcut != _shortcuts.Rgb)
        {
            base.OnPreviewKeyDown(e);
            return;
        }

        e.Handled = true;
        if (e.IsRepeat || !_timer.IsEnabled || !RefreshSample()) return;

        // 在按键时取最新像素，复制与预览完全一致的字符串。写入失败时允许原地重试。
        try
        {
            System.Windows.Clipboard.SetText(shortcut == _shortcuts.Hex ? Hex.Text : Rgb.Text);
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            Logger.Warn($"[Color] Clipboard unavailable: {ex.Message}");
            Hint.Text = LocalizationService.Get("CopyFailed");
            return;
        }
        DialogResult = true;
    }

    protected override void OnLostMouseCapture(System.Windows.Input.MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (!_closing && _timer.IsEnabled) Close();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (!_closing) Close();
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        _closing = true;
        _timer.Stop();
        if (IsMouseCaptured) ReleaseMouseCapture();
        base.OnClosing(e);
    }
}
