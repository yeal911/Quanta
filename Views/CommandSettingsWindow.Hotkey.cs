// ============================================================================
// 文件名：CommandSettingsWindow.Hotkey.cs
// 文件用途：全局快捷键配置面板的交互逻辑（录入、格式化、保存快捷键）。
// ============================================================================

using System.Windows;
using System.Windows.Input;
using Quanta.Core.Config;
using Quanta.Infrastructure.Storage;
using Quanta.Infrastructure.System;
using Quanta.Presentation.Helpers;

namespace Quanta.Views;

public partial class CommandSettingsWindow
{
    /// <summary>
    /// 将修饰键和主键格式化为可读的快捷键字符串（如 "Alt+Space"）。
    /// </summary>
    private string FormatHotkey(string modifier, string key)
    {
        if (string.IsNullOrEmpty(modifier) && string.IsNullOrEmpty(key))
            return "";
        return $"{modifier}+{key}".TrimStart('+');
    }

    /// <summary>
    /// 快捷键输入框获取焦点事件处理，显示提示文本并全选。
    /// </summary>
    private void HotkeyTextBox_GotFocus(object sender, RoutedEventArgs e)
    {
        HotkeyTextBox.Text = LocalizationService.Get("HotkeyPress");
        HotkeyTextBox.SelectAll();
    }

    /// <summary>
    /// 快捷键输入框双击事件处理，清除快捷键。
    /// </summary>
    private void HotkeyTextBox_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        TryApplyHotkey(new HotkeyConfig { Modifier = "", Key = "" });
    }

    private void HotkeyTextBox_LostFocus(object sender, RoutedEventArgs e) =>
        HotkeyTextBox.Text = string.IsNullOrEmpty(_currentHotkey) ? LocalizationService.Get("HotkeyPress") : _currentHotkey;

    private void HotkeyTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e)
    {
        e.Handled = true;

        var modifiers = Keyboard.Modifiers;
        var key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Tab) { e.Handled = false; return; }
        if (key == Key.Escape) { HotkeyTextBox_LostFocus(sender, e); Keyboard.ClearFocus(); return; }
        if (modifiers == ModifierKeys.None)
        {
            HotkeyTextBox.Text = LocalizationService.Get("HotkeyPress");
            return;
        }

        if (key == Key.LeftCtrl || key == Key.RightCtrl ||
            key == Key.LeftAlt || key == Key.RightAlt ||
            key == Key.LeftShift || key == Key.RightShift ||
            key == Key.LWin || key == Key.RWin)
        {
            return;
        }

        string modifierStr = "";
        if (modifiers.HasFlag(ModifierKeys.Control)) modifierStr += "Ctrl+";
        if (modifiers.HasFlag(ModifierKeys.Alt)) modifierStr += "Alt+";
        if (modifiers.HasFlag(ModifierKeys.Shift)) modifierStr += "Shift+";
        if (modifiers.HasFlag(ModifierKeys.Windows)) modifierStr += "Win+";

        string keyStr = key >= Key.D0 && key <= Key.D9 ? (key - Key.D0).ToString() : key.ToString();

        // 无法注册的按键（如无法映射为虚拟键码的键）给出提示，不做静默回退
        if (!HotkeyManager.IsSupportedKey(keyStr))
        {
            HotkeyTextBox.Text = LocalizationService.Get("HotkeyPress");
            ToastService.Instance.ShowWarning(LocalizationService.Get("HotkeyUnsupportedKey"));
            return;
        }

        TryApplyHotkey(new HotkeyConfig { Modifier = modifierStr.TrimEnd('+'), Key = keyStr });
    }

    private void TryApplyHotkey(HotkeyConfig next)
    {
        if (Owner is not MainWindow main) return;
        var config = ConfigLoader.Draft();
        config.Hotkey = next;
        bool attempted = false;
        bool applied = main.TryChangeHotkey(next, () =>
        {
            attempted = true;
            return ConfigLoader.TrySave(config);
        });
        if (applied)
        {
            _currentHotkey = FormatHotkey(next.Modifier, next.Key);
            HotkeyStatus.Text = "";
            ShowAutoSaveToast();
        }
        else HotkeyStatus.Text = LocalizationService.Get(attempted ? "ConfigSaveFailed" : "HotkeyRegisterFailed");
        HotkeyTextBox_LostFocus(this, new RoutedEventArgs());
    }
}
