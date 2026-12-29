using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Quanta.Domain.Search;
using Quanta.Presentation.Helpers;
using WpfKeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Quanta.Views;

public partial class MainWindow
{
    private async void Window_PreviewKeyDown(object sender, WpfKeyEventArgs e)
    {
        if (e.Key == Key.E && Keyboard.Modifiers == ModifierKeys.Control && ExpandButton.IsVisible)
        {
            e.Handled = true;
            if (!e.IsRepeat) Expand_Click(sender, e);
            return;
        }
        if (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control)
        {
            e.Handled = true;
            if (!e.IsRepeat) OpenCommandSettings();
            return;
        }
        if (!SearchBox.IsKeyboardFocusWithin)
        {
            if (e.Key == Key.Escape && e.OriginalSource is not System.Windows.Controls.ComboBox { IsDropDownOpen: true })
            {
                e.Handled = true;
                FocusInput();
            }
            return;
        }
        if (Keyboard.Modifiers == ModifierKeys.Control &&
            ((e.Key >= Key.D1 && e.Key <= Key.D9) || (e.Key >= Key.NumPad1 && e.Key <= Key.NumPad9)))
        {
            e.Handled = true;
            if (e.IsRepeat || _viewModel.IsParamMode) return;
            int index = e.Key >= Key.NumPad1 ? e.Key - Key.NumPad1 : e.Key - Key.D1;
            _viewModel.ExecuteByIndexCommand.Execute(index);
            FocusInput();
            return;
        }
        switch (e.Key)
        {
            case Key.Back when _viewModel.IsParamMode && SearchBox.Text.Length == 0:
            case Key.Escape:
                e.Handled = true;
                if (_viewModel.IsParamMode) { _viewModel.SwitchToNormalModeCommand.Execute(null); FocusInput(); }
                else HideWindow();
                break;
            case Key.Down when !_viewModel.IsParamMode && SearchBox.LineCount <= 1:
                _viewModel.SelectNextCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Up when !_viewModel.IsParamMode && SearchBox.LineCount <= 1:
                _viewModel.SelectPreviousCommand.Execute(null);
                e.Handled = true;
                break;
            case Key.Enter:
                e.Handled = true;
                if (!e.IsRepeat) await _viewModel.ActivateAsync(Keyboard.Modifiers == ModifierKeys.Shift);
                if (_isVisible) FocusInput();
                break;
            case Key.Tab when Keyboard.Modifiers == ModifierKeys.None && !_viewModel.IsParamMode:
                e.Handled = true;
                HandleTabKey();
                break;
            case Key.Delete when _viewModel.SelectedResult?.Type == SearchResultType.Clipboard && SearchBox.SelectionLength == 0 && SearchBox.CaretIndex == SearchBox.Text.Length:
                e.Handled = true;
                if (!e.IsRepeat) _viewModel.DeleteHistoryItem();
                break;
        }
    }

    private void Expand_Click(object sender, RoutedEventArgs e)
    {
        SetExpanded(SearchBox.MaxLines == 4);
        SearchBox.Focus();
    }

    private void SetExpanded(bool expanded)
    {
        SearchBox.MaxLines = expanded ? 12 : 4;
        SearchBox.MaxHeight = expanded ? 288 : 106;
        ExpandButton.Content = expanded ? "\uE73F" : "\uE740";
    }

    private void ResultsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (ResultsList.SelectedItem != null) ResultsList.ScrollIntoView(ResultsList.SelectedItem);
    }

    private async void ResultsList_MouseClick(object sender, MouseButtonEventArgs e)
    {
        // Preview events from nested editors and buttons must never activate the row.
        var row = ItemsControl.ContainerFromElement(ResultsList, e.OriginalSource as DependencyObject) as ListBoxItem;
        if (row?.DataContext is not SearchResult item || item.Type is SearchResultType.RecordCommand or SearchResultType.Color)
            return;
        _viewModel.SelectedIndex = _viewModel.Results.IndexOf(item);
        await _viewModel.ActivateAsync(false);
        if (_isVisible) FocusInput();
    }

    private async void RecordStart_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { DataContext: SearchResult row }) return;
        _viewModel.SelectedIndex = _viewModel.Results.IndexOf(row);
        await _viewModel.ActivateAsync(false);
    }

    private void CopyColor_Click(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { DataContext: SearchResult row, Tag: string format })
            _viewModel.CopyColor(row, format);
    }

    private void OpenCommandSettings(object? sender = null, RoutedEventArgs? e = null)
    {
        var existing = OwnedWindows.OfType<CommandSettingsWindow>().FirstOrDefault();
        if (existing != null) { existing.Activate(); return; }
        var win = new CommandSettingsWindow() { Owner = this };
        win.SetDarkTheme(_viewModel.IsDarkTheme);
        win.ShowDialog();
        _viewModel.Refresh();
        if (_isVisible) FocusInput();
    }
}
