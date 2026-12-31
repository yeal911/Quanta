// ============================================================================
// 文件名：MainWindow.UI.cs
// 文件用途：主题切换、本地化刷新、搜索图标菜单、颜色复制事件处理。
// ============================================================================

using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Quanta.Helpers;
using Quanta.Services;
using Quanta.Core.Interfaces;
using WpfButton = System.Windows.Controls.Button;

namespace Quanta.Views;

public partial class MainWindow
{
    // ── IMainWindowService 接口实现 ───────────────────────────────────

    /// <summary>是否处于暗色主题（实现 IMainWindowService）</summary>
    public bool IsDarkTheme => _viewModel.IsDarkTheme;

    /// <summary>切换主题（实现 IMainWindowService，委托给 ViewModel）</summary>
    public void ToggleTheme()
    {
        _viewModel.ToggleThemeCommand.Execute(null);
    }

    // ── 主题 ─────────────────────────────────────────────────────────

    /// <summary>
    /// 主题切换按钮点击事件处理。
    /// </summary>
    private void ThemeToggleButton_Click(object sender, RoutedEventArgs e)
    {
        _viewModel.ToggleThemeCommand.Execute(null);
    }

    /// <summary>
    /// 应用主题：通过 ThemeService 切换 MergedDictionaries，所有使用 DynamicResource 的控件自动刷新。
    /// </summary>
    public void ApplyTheme(bool isDark)
    {
        ThemeService.ApplyTheme(isDark ? "Dark" : "Light");
        UpdateThemeIcon(isDark);
    }

    /// <summary>更新主题切换按钮的图标文字（☀ / 🌙）</summary>
    public void UpdateThemeIcon(bool isDark)
    {
        if (FindName("ThemeIcon") is TextBlock icon)
            icon.Text = isDark ? "☀" : "🌙";
    }

    /// <summary>
    /// 主题切换按钮右键点击，显示上下文菜单（与托盘菜单相同）。
    /// </summary>
    private void ThemeToggleButton_RightClick(object sender, MouseButtonEventArgs e)
    {
        var menu = new ContextMenu();

        var settingsItem = new MenuItem { Header = LocalizationService.Get("TraySettings") };
        settingsItem.Click += (s, args) => OpenCommandSettings();
        menu.Items.Add(settingsItem);

        var langItem = new MenuItem { Header = LocalizationService.Get("TrayLanguage") };
        foreach (var lang in LocalizationService.GetSupportedLanguages())
        {
            var langMenuItem = new MenuItem
            {
                Header = LocalizationService.Get(LocalizationService.GetLanguageDisplayKey(lang.Code)),
                IsChecked = LocalizationService.CurrentLanguage == lang.Code
            };
            langMenuItem.Click += (s, args) =>
            {
                LocalizationService.CurrentLanguage = lang.Code;
                RefreshLocalization();
                _trayService?.Initialize();
            };
            langItem.Items.Add(langMenuItem);
        }
        menu.Items.Add(langItem);

        menu.Items.Add(new Separator());

        var aboutItem = new MenuItem { Header = LocalizationService.Get("TrayAbout") };
        aboutItem.Click += (s, args) => ToastService.Instance.ShowInfo(
            $"{LocalizationService.Get("Author")}: yeal911\n{LocalizationService.Get("Email")}: yeal91117@gmail.com", 3.0);
        menu.Items.Add(aboutItem);

        var exitItem = new MenuItem { Header = LocalizationService.Get("TrayExit") };
        exitItem.Click += (s, args) =>
        {
            if (_recordingService != null && _recordingService.State != RecordingState.Idle)
            {
                ToastService.Instance.ShowWarning(LocalizationService.Get("RecordAlreadyRecording"));
                return;
            }
            _trayService?.Dispose();
            System.Windows.Application.Current.Shutdown();
        };
        menu.Items.Add(exitItem);

        menu.IsOpen = true;
        e.Handled = true;
    }

    // ── 本地化 ───────────────────────────────────────────────────────

    /// <summary>
    /// 刷新界面的本地化文本（如搜索框占位符、菜单项文字等）。
    /// 在语言切换后调用。
    /// </summary>
    public void RefreshLocalization()
    {
        UpdatePlaceholderWithHotkey();
        BuildSearchIconMenu();
        UpdateTooltips();
    }

    /// <summary>
    /// 更新所有界面元素的 ToolTip 文本。
    /// </summary>
    private void UpdateTooltips()
    {
        if (FindName("ThemeToggleButton") is WpfButton themeBtn)
            themeBtn.ToolTip = LocalizationService.Get("ThemeSwitch");
    }

    /// <summary>
    /// 更新搜索框占位符，包含当前快捷键信息。
    /// </summary>
    private void UpdatePlaceholderWithHotkey()
    {
        var config = ConfigLoader.Load();
        var hotkey = config.Hotkey;
        var hotkeyStr = $"{hotkey.Modifier}+{hotkey.Key}";
        PlaceholderText.Text = LocalizationService.Get("SearchPlaceholder") + " | " + hotkeyStr;
    }

    // ── 搜索图标菜单 ─────────────────────────────────────────────────

    /// <summary>
    /// 构建搜索图标的右键上下文菜单，包含设置、语言切换、关于、退出等菜单项。
    /// </summary>
    private void BuildSearchIconMenu()
    {
        SearchIconMenu.Items.Clear();

        var settingsItem = new MenuItem { Header = LocalizationService.Get("TraySettings") };
        settingsItem.Click += (s, e) => OpenCommandSettings();
        SearchIconMenu.Items.Add(settingsItem);

        var langItem = new MenuItem { Header = LocalizationService.Get("TrayLanguage") };
        foreach (var lang in LocalizationService.GetSupportedLanguages())
        {
            var langMenuItem = new MenuItem
            {
                Header = LocalizationService.Get(LocalizationService.GetLanguageDisplayKey(lang.Code)),
                IsChecked = LocalizationService.CurrentLanguage == lang.Code
            };
            langMenuItem.Click += (s, e) =>
            {
                LocalizationService.CurrentLanguage = lang.Code;
                RefreshLocalization();
                _trayService?.Initialize();
            };
            langItem.Items.Add(langMenuItem);
        }
        SearchIconMenu.Items.Add(langItem);

        SearchIconMenu.Items.Add(new Separator());

        var aboutItem = new MenuItem { Header = LocalizationService.Get("TrayAbout") };
        aboutItem.Click += (s, e) => ToastService.Instance.ShowInfo(
            $"{LocalizationService.Get("Author")}: yeal911\n{LocalizationService.Get("Email")}: yeal91117@gmail.com", 3.0);
        SearchIconMenu.Items.Add(aboutItem);

        var exitItem = new MenuItem { Header = LocalizationService.Get("TrayExit") };
        exitItem.Click += (s, e) =>
        {
            if (_recordingService != null && _recordingService.State != RecordingState.Idle)
            {
                ToastService.Instance.ShowWarning(LocalizationService.Get("RecordAlreadyRecording"));
                return;
            }
            _trayService?.Dispose();
            System.Windows.Application.Current.Shutdown();
        };
        SearchIconMenu.Items.Add(exitItem);
    }

    /// <summary>
    /// 搜索图标右键点击事件处理，打开上下文菜单。
    /// </summary>
    private void SearchIcon_RightClick(object sender, MouseButtonEventArgs e)
    {
        BuildSearchIconMenu();
        SearchIconMenu.IsOpen = true;
        e.Handled = true;
    }

    // ── 颜色复制事件处理 ──────────────────────────────────────────────

    private void CopyColor_Click(object sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is WpfButton { Content: string value } button)
            CopyColor(button, value);
    }

    private void CopyColor_RightClick(object sender, MouseButtonEventArgs e) => CopyColor_Click(sender, e);

    private static async void CopyColor(WpfButton button, string value)
    {
        try
        {
            System.Windows.Clipboard.SetText(value);
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            Logger.Warn($"[Color] Clipboard unavailable: {ex.Message}");
            ToastService.Instance.ShowError(LocalizationService.Get("CopyFailed"));
            return;
        }

        // 原地给出反馈，不抢焦点，方便连续复制不同格式。
        button.Tag = "Copied";
        await Task.Delay(1200);
        button.Tag = null;
    }
}
