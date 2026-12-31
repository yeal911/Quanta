using System.Windows.Input;
using Quanta.Helpers;
using Quanta.Services;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Quanta.Views;

public partial class CommandSettingsWindow
{
    private void RefreshColorShortcuts(string hint = "ColorShortcutHelp")
    {
        var keys = ColorPickerShortcut.Read(ConfigLoader.Load().AppSettings);
        ColorHexShortcutBox.Text = keys.Hex.ToString();
        ColorRgbShortcutBox.Text = keys.Rgb.ToString();
        ColorShortcutHelp.Text = LocalizationService.Get(hint);
    }

    private void ColorShortcut_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        ColorShortcutHelp.Text = LocalizationService.Get("ColorShortcutHelp");
    }

    private void ColorShortcut_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape || (e.Key == Key.Tab && Keyboard.Modifiers is ModifierKeys.None or ModifierKeys.Shift))
            return;

        e.Handled = true;
        if (e.IsRepeat || ColorPickerShortcut.FromEvent(e) is not { } shortcut) return;

        var config = ConfigLoader.Load();
        var settings = config.AppSettings;
        var keys = ColorPickerShortcut.Read(settings);
        bool hex = sender == ColorHexShortcutBox;
        var launcher = ColorPickerShortcut.Parse(FormatHotkey(config.Hotkey.Modifier, config.Hotkey.Key));
        if (shortcut == (hex ? keys.Rgb : keys.Hex) || shortcut == launcher)
        {
            RefreshColorShortcuts("ColorShortcutConflict");
            return;
        }

        var previous = (settings.ColorHexShortcut, settings.ColorRgbShortcut);
        settings.ColorHexShortcut = (hex ? shortcut : keys.Hex).ToString();
        settings.ColorRgbShortcut = (hex ? keys.Rgb : shortcut).ToString();
        if (!ConfigLoader.TrySave(config))
        {
            (settings.ColorHexShortcut, settings.ColorRgbShortcut) = previous;
            RefreshColorShortcuts("ColorShortcutSaveFailed");
            return;
        }
        RefreshColorShortcuts();
        ShowAutoSaveToast();
    }
}
