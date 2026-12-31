using System.Windows.Threading;
using Quanta.Services;

namespace Quanta.Views;

public partial class MainWindow
{
    private ColorPickerWindow? _colorPicker;

    private async Task PickScreenColorAsync()
    {
        if (_colorPicker != null) return;
        try
        {
            _colorPicker = new ColorPickerWindow { Owner = this };
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            await Dispatcher.Yield(DispatcherPriority.Background);

            if (_colorPicker.ShowDialog() == true)
            {
                // 剪贴板写入成功后直接隐藏透明的启动器。普通淡出动画会先把它恢复为不透明。
                _isVisible = false;
                _pendingPaste = false;
                Hide();
                _viewModel.ClearSearch();
            }
            else if (_colorPicker.Failure is { } failure)
                throw failure;
        }
        catch (Exception ex)
        {
            Logger.Error("Screen color picker failed", ex);
            ToastService.Instance.ShowError(LocalizationService.Get("ColorPickerFailed"));
        }
        finally
        {
            _colorPicker = null;
            if (IsVisible)
            {
                Opacity = 1;
                SearchBox.Focus();
                SearchBox.SelectAll();
            }
        }
    }
}
