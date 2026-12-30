using Quanta.Presentation.ViewModels;

namespace Quanta.Views;

public partial class MainWindow
{
    private void HandleTabKey()
    {
        var (action, keyword) = _viewModel.GetTabAction();
        if (action == TabAction.SelectNext) _viewModel.SelectNextCommand.Execute(null);
        else _viewModel.SwitchToParamModeCommand.Execute(keyword);
        FocusInput();
    }

    private void FocusInput()
    {
        SearchBox.Focus();
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }
}
