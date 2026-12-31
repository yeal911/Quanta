using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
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

    internal System.Drawing.Color? Selection { get; private set; }
    internal Exception? Failure { get; private set; }

    public ColorPickerWindow()
    {
        InitializeComponent();
        Title = LocalizationService.Get("BuiltinCmd_color");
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

        if (RefreshSample() == null) return;
        Opacity = 1;
        _timer.Start();
    }

    private System.Drawing.Color? RefreshSample()
    {
        if (_closing) return null;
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
            return color;
        }
        catch (Exception ex)
        {
            Failure = ex;
            Close();
            return null;
        }
    }

    protected override void OnPreviewMouseUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (e.ChangedButton == MouseButton.Left) Confirm();
        else if (e.ChangedButton == MouseButton.Right) Close();
    }

    protected override void OnPreviewKeyDown(System.Windows.Input.KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter))
        {
            base.OnPreviewKeyDown(e);
            return;
        }
        e.Handled = true;
        if (e.Key == Key.Escape) Close();
        else if (!e.IsRepeat) Confirm();
    }

    private void Confirm()
    {
        // 在确认时重新采样，避免快速移动后复制上一帧的颜色。
        Selection = RefreshSample();
        if (Selection.HasValue) DialogResult = true;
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
