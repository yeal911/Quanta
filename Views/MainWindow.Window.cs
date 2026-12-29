using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using Quanta.Infrastructure.System;
using Quanta.Infrastructure.Storage;
using Quanta.Presentation.Helpers;

namespace Quanta.Views;

public partial class MainWindow
{
    public void ToggleVisibility()
    {
        if (OwnedWindows.Count != 0) return;
        if (_isVisible) HideWindow();
        else ShowWindow();
    }

    public void ShowWindow()
    {
        if (_isVisible) { Activate(); FocusInput(); return; }
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _previousTarget = PasteTarget.Capture();
        WindowPlacement.Place(this, _previousTarget.Window);
        _viewModel.ClearSearch();
        _isVisible = true;
        Show();
        Activate();
        SearchBox.Focus();
        ToastService.Instance.SetMainWindow(this);
        Infrastructure.Logging.Logger.Debug($"Launcher focus requested: {timer.ElapsedMilliseconds}ms");
        MainBorder.BeginAnimation(OpacityProperty, null);
        var scale = new ScaleTransform();
        MainBorder.RenderTransform = scale;
        if (!SystemParameters.ClientAreaAnimation || ConfigLoader.Load().AppSettings.ReduceMotion) return;
        var duration = TimeSpan.FromMilliseconds(100);
        var zoom = new DoubleAnimation(.98, 1, duration) { EasingFunction = new QuadraticEase() };
        scale.BeginAnimation(ScaleTransform.ScaleXProperty, zoom);
        scale.BeginAnimation(ScaleTransform.ScaleYProperty, zoom);
        MainBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, duration));
    }

    private async void HideWindow()
    {
        if (!_isVisible) return;
        _isVisible = false;
        var target = _previousTarget;
        uint sequence = _viewModel.ConsumePendingPaste();
        Hide();
        _viewModel.ClearSearch();
        if (sequence == 0) return;
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        if (_isVisible || !target.TryPaste(sequence))
            ToastService.Instance.ShowWarning(LocalizationService.Get("PasteCancelled"));
    }
}
