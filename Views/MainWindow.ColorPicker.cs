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
            // 保留模态窗口的所有者与当前查询，但让启动器完全退出取样画面。
            BeginAnimation(OpacityProperty, null);
            Opacity = 0;
            await Dispatcher.Yield(DispatcherPriority.Background);

            if (_colorPicker.ShowDialog() == true && _colorPicker.Selection is { } color)
                _viewModel.ShowPickedColor(color.R, color.G, color.B);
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
            Opacity = 1;
            SearchBox.Focus();
            SearchBox.SelectAll();
        }
    }
}
