using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Quanta.Core.Config;
using Quanta.Presentation.Helpers;
using Button = System.Windows.Controls.Button;

namespace Quanta.Views;

internal static class ActionDialog
{
    public static bool Confirm(Window owner, CommandConfig cmd)
    {
        string description = cmd.Keyword == "emptybin" ? LocalizationService.Get("EmptyBinWarning")
            : cmd.Description;
        return Show(owner, $"{cmd.Name}  ·  {cmd.Keyword}", description, cmd.Name, "Cancel",
            cmd.Keyword is "shutdown" or "restart");
    }

    public static bool SaveAndExit(Window owner) => Show(owner, LocalizationService.Get("TrayExit"),
        LocalizationService.Get("RecordingInProgress"), LocalizationService.Get("SaveAndExit"), "KeepRecording");

    public static bool Show(Window owner, string title, string message, string action, string cancelKey, bool countdown = false)
    {
        var panel = new StackPanel { Margin = new Thickness(22) };
        var dialog = new Window
        {
            Owner = owner, Title = title, Content = panel, Width = 420, SizeToContent = SizeToContent.Height,
            WindowStartupLocation = owner.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
            ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true,
            FlowDirection = owner.FlowDirection
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "WindowBackground");
        dialog.SetResourceReference(Window.ForegroundProperty, "PrimaryText");
        var text = new TextBlock { Text = message, FontSize = 15, TextWrapping = TextWrapping.Wrap };
        panel.Children.Add(text);
        var buttons = new WrapPanel { HorizontalAlignment = System.Windows.HorizontalAlignment.Right, Margin = new Thickness(0,20,0,0) };
        var cancel = new Button { IsCancel = true, IsDefault = true, Content = LocalizationService.Get(cancelKey) };
        var accept = new Button { Content = action, Margin = new Thickness(8,0,0,0) };
        foreach (var button in new[] { cancel, accept })
        {
            button.MinWidth = 84;
            button.Padding = new Thickness(12,7,12,7);
            button.SetResourceReference(Button.StyleProperty, "QuietAction");
            buttons.Children.Add(button);
        }
        panel.Children.Add(buttons);
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        int left = 10;
        timer.Tick += (_, _) =>
        {
            if (--left <= 0) { timer.Stop(); dialog.DialogResult = true; }
            else text.Text = $"{action}  ·  {left} s";
        };
        accept.Click += (_, _) =>
        {
            if (!countdown) { dialog.DialogResult = true; return; }
            accept.IsEnabled = false;
            text.Text = $"{action}  ·  {left} s";
            cancel.Focus();
            timer.Start();
        };
        dialog.Loaded += (_, _) => cancel.Focus();
        try { return dialog.ShowDialog() == true; }
        finally { timer.Stop(); }
    }
}
