// ============================================================================
// 文件名：CommandSettingsWindow.Settings.cs
// 文件用途：通用设置面板逻辑：主题切换、开机启动、语言选择、数值验证等。
// ============================================================================

using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using Quanta.Core;
using Quanta.Core.Config;
using Quanta.Infrastructure.Storage;
using Quanta.Infrastructure.System;
using Quanta.Presentation.Helpers;

namespace Quanta.Views;

public partial class CommandSettingsWindow
{
    private const string StartupRegistryKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string AppRegistryName = "Quanta";

    /// <summary>
    /// 加载期抑制事件回写标志（参照 _suppressRecordingEvents 模式）。
    /// LoadAppSettings / LoadFileSearchSettings 填充控件时会触发 Checked/Unchecked 事件，
    /// 置为 true 可避免加载过程以未填充完的控件值回写配置。
    /// </summary>
    private bool _suppressSettingsEvents = false;

    /// <summary>
    /// 设置当前主题（明/暗）。
    /// 颜色由 DynamicResource + ThemeService 统一处理，此处只记录状态。
    /// </summary>
    public void SetDarkTheme(bool isDark)
    {
        _isDarkTheme = isDark;
    }

    /// <summary>
    /// 从配置和注册表加载通用设置，填充对应控件。
    /// StartWithWindows 以注册表为准（真实状态），MaxResults 从配置读取。
    /// </summary>
    private void LoadAppSettings()
    {
        _suppressSettingsEvents = true;
        try
        {
            var config = ConfigLoader.Load();
            StartWithWindowsCheck.IsChecked = IsStartWithWindowsEnabled();
            MaxResultsBox.Text = config.AppSettings.MaxResults.ToString();
            QRCodeThresholdBox.Text = config.AppSettings.QRCodeThreshold.ToString();
            DarkThemeCheck.IsChecked = ThemeService.IsDark(config.Theme);
            SystemThemeCheck.IsChecked = config.Theme == "System";
            DarkThemeCheck.IsEnabled = config.Theme != "System";
            ReduceMotionCheck.IsChecked = config.AppSettings.ReduceMotion;
            StartMenuCheck.IsChecked = config.AppSettings.IndexStartMenu;
            InitialsCheck.IsChecked = config.AppSettings.MatchInitials;
            PauseHistory.IsChecked = config.AppSettings.ClipboardPaused;
            ProtectHistory.IsChecked = config.AppSettings.ProtectClipboardHistory;
            RetentionBox.Text = config.AppSettings.ClipboardRetentionDays.ToString();
        }
        finally
        {
            _suppressSettingsEvents = false;
        }
    }

    /// <summary>查询注册表，判断 Quanta 是否已设置为开机启动。</summary>
    private bool IsStartWithWindowsEnabled()
    {
        using var key = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Default)
                                   .OpenSubKey(StartupRegistryKeyPath);
        return key?.GetValue(AppRegistryName) != null;
    }

    /// <summary>暗色主题 CheckBox 状态变更。</summary>
    private void DarkThemeCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;

        var config = ConfigLoader.Draft();
        config.Theme = SystemThemeCheck.IsChecked == true ? "System" : DarkThemeCheck.IsChecked == true ? "Dark" : "Light";
        if (!ConfigLoader.TrySave(config)) { LoadAppSettings(); return; }
        bool dark = ThemeService.IsDark(config.Theme);
        SetDarkTheme(dark);
        if (Owner is MainWindow mainWindow) mainWindow.ApplyTheme(dark);
        LoadAppSettings();
        ShowAutoSaveToast();
    }

    private void PreferencesChanged(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;
        var config = ConfigLoader.Draft();
        var settings = config.AppSettings;
        settings.ReduceMotion = ReduceMotionCheck.IsChecked == true;
        settings.IndexStartMenu = StartMenuCheck.IsChecked == true;
        settings.MatchInitials = InitialsCheck.IsChecked == true;
        settings.ClipboardPaused = PauseHistory.IsChecked == true;
        settings.ProtectClipboardHistory = ProtectHistory.IsChecked == true;
        if (int.TryParse(RetentionBox.Text, out int days)) settings.ClipboardRetentionDays = Math.Clamp(days, 1, 365);
        RetentionBox.Text = settings.ClipboardRetentionDays.ToString();
        if (!ConfigLoader.TrySave(config)) { LoadAppSettings(); return; }
        if (Owner is MainWindow main) main.ConfigureClipboard();
        UpdateHistoryInfo();
        ShowAutoSaveToast();
    }

    private void UpdateHistoryInfo()
    {
        HistoryInfo.Text = LocalizationService.Get(ClipboardHistoryService.Instance.HasLegacyFile ? "LegacyHistory" : "ClipHint");
    }

    private void ClearHistory_Click(object sender, RoutedEventArgs e)
    {
        if (!ActionDialog.Show(this, ClipboardSection.Text, LocalizationService.Get("ClearHistory"),
            LocalizationService.Get("Delete"), "Cancel")) return;
        try
        {
            ClipboardHistoryService.Instance.Clear();
            if (Owner is MainWindow main) main.ConfigureClipboard();
            UpdateHistoryInfo();
            ToastService.Instance.ShowSuccess(LocalizationService.Get("Deleted"));
        }
        catch (Exception) { ToastService.Instance.ShowError(LocalizationService.Get("ConfigSaveFailed")); }
    }

    /// <summary>
    /// 向注册表写入或删除开机启动项，并同步保存到配置文件。
    /// </summary>
    private void ApplyStartWithWindows(bool enable)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(StartupRegistryKeyPath, writable: true);
            if (key == null) return;

            if (enable)
            {
                var exePath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                if (!string.IsNullOrEmpty(exePath))
                    key.SetValue(AppRegistryName, $"\"{exePath}\"");
            }
            else
            {
                key.DeleteValue(AppRegistryName, throwOnMissingValue: false);
            }

            var config = ConfigLoader.Draft();
            config.AppSettings.StartWithWindows = enable;
            if (!ConfigLoader.TrySave(config)) return;
            ShowAutoSaveToast();
        }
        catch (Exception ex)
        {
            ToastService.Instance.ShowError(LocalizationService.Get("ConfigSaveFailed") + " " + ex.Message);
        }
    }

    /// <summary>开机启动 CheckBox 状态变更，立即写入注册表。</summary>
    private void StartWithWindowsCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;

        ApplyStartWithWindows(StartWithWindowsCheck.IsChecked == true);
    }

    /// <summary>
    /// 动态填充语言选择 ComboBox
    /// </summary>
    private void PopulateLanguageComboBox()
    {
        var currentLang = LocalizationService.CurrentLanguage;
        LanguageComboBox.Items.Clear();

        foreach (var lang in LanguageManager.GetEnabledLanguages())
        {
            var item = new ComboBoxItem
            {
                Content = lang.NativeName,
                Tag = lang.Code
            };
            LanguageComboBox.Items.Add(item);

            if (lang.Code.Equals(currentLang, StringComparison.OrdinalIgnoreCase))
                LanguageComboBox.SelectedItem = item;
        }
    }

    /// <summary>语言切换 ComboBox 选择变更，立即切换语言并刷新界面。</summary>
    private void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LanguageComboBox.SelectedItem is ComboBoxItem selectedItem && selectedItem.Tag is string langCode)
        {
            if (LocalizationService.CurrentLanguage != langCode)
            {
                LocalizationService.CurrentLanguage = langCode;
                ApplyLocalization();

                if (Owner is MainWindow mainWindow)
                    mainWindow.RefreshLocalization();
            }
        }
    }

    /// <summary>最多显示条数输入框：只允许输入数字。</summary>
    private void MaxResultsBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    /// <summary>最多显示条数输入框失焦时保存（范围 1-50，非法值还原）。</summary>
    private void MaxResultsBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(MaxResultsBox.Text, out int val) && val >= 1 && val <= 50)
        {
            var config = ConfigLoader.Draft();
            config.AppSettings.MaxResults = val;
            if (!ConfigLoader.TrySave(config)) return;
            ShowAutoSaveToast();
        }
        else
        {
            var config = ConfigLoader.Load();
            MaxResultsBox.Text = config.AppSettings.MaxResults.ToString();
        }
    }

    /// <summary>二维码阈值输入框：只允许输入数字。</summary>
    private void QRCodeThresholdBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    /// <summary>二维码阈值输入框失焦时保存（范围 5-100，非法值还原）。</summary>
    private void QRCodeThresholdBox_LostFocus(object sender, RoutedEventArgs e)
    {
        if (int.TryParse(QRCodeThresholdBox.Text, out int val) && val >= 5 && val <= 100)
        {
            var config = ConfigLoader.Draft();
            config.AppSettings.QRCodeThreshold = val;
            if (!ConfigLoader.TrySave(config)) return;
            ShowAutoSaveToast();
        }
        else
        {
            var config = ConfigLoader.Load();
            QRCodeThresholdBox.Text = config.AppSettings.QRCodeThreshold.ToString();
        }
    }

    // ═══════════════════════════════════════════════════════════════════════════
    // 文件搜索设置
    // ═══════════════════════════════════════════════════════════════════════════

    /// <summary>加载文件搜索设置到控件</summary>
    private void LoadFileSearchSettings()
    {
        _suppressSettingsEvents = true;
        try
        {
            var config = ConfigLoader.Load();
            var fs = config.FileSearchSettings;

            FileSearchEnabledCheck.IsChecked = fs.Enabled;

            // 如果没有自定义目录，使用默认值显示
            if (fs.Directories == null || fs.Directories.Count == 0)
            {
                var desktop = Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                var downloads = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile) + "\\Downloads";
                FileSearchDirectoriesBox.Text = $"{desktop}\n{downloads}";
            }
            else
            {
                FileSearchDirectoriesBox.Text = string.Join("\n", fs.Directories);
            }

            FileSearchMaxFilesBox.Text = fs.MaxFiles.ToString();
            FileSearchMaxResultsBox.Text = fs.MaxResults.ToString();
            FileSearchRecursiveCheck.IsChecked = fs.Recursive;
        }
        finally
        {
            _suppressSettingsEvents = false;
        }
    }

    /// <summary>保存文件搜索设置到配置</summary>
    private void SaveFileSearchSettings()
    {
        var config = ConfigLoader.Draft();

        config.FileSearchSettings.Enabled = FileSearchEnabledCheck.IsChecked == true;

        // 解析目录列表并验证
        var dirs = new List<string>();
        var invalidLines = new List<string>();
        var lines = FileSearchDirectoriesBox.Text.Split('\n', StringSplitOptions.None);
        for (int i = 0; i < lines.Length; i++)
        {
            var line = lines[i].Trim();
            // 跳过空行
            if (string.IsNullOrEmpty(line))
                continue;
            
            // 验证目录是否存在
            if (!Directory.Exists(line))
            {
                invalidLines.Add($"{i + 1} · {line}");
            }
            else
            {
                dirs.Add(line);
            }
        }

        // 如果有无效目录，显示错误提示并阻止保存
        if (invalidLines.Count > 0)
        {
            FileSearchDirectoriesError.Text = LocalizationService.Get("FileSearchInvalidDirs") + "\n" + string.Join("\n", invalidLines);
            FileSearchDirectoriesError.Visibility = Visibility.Visible;
            FileSearchDirectoriesBox.BorderBrush = (System.Windows.Media.SolidColorBrush)FindResource("AccentRedText");
            return; // 不保存配置
        }

        // 验证通过，清除错误提示
        FileSearchDirectoriesError.Visibility = Visibility.Collapsed;
        FileSearchDirectoriesBox.BorderBrush = (System.Windows.Media.SolidColorBrush)FindResource("InputBorder");

        config.FileSearchSettings.Directories = dirs;

        if (int.TryParse(FileSearchMaxFilesBox.Text, out int maxFiles) && maxFiles > 0)
            config.FileSearchSettings.MaxFiles = maxFiles;

        if (int.TryParse(FileSearchMaxResultsBox.Text, out int maxResults) && maxResults > 0)
            config.FileSearchSettings.MaxResults = maxResults;

        config.FileSearchSettings.Recursive = FileSearchRecursiveCheck.IsChecked == true;

        if (!ConfigLoader.TrySave(config)) return;
        ShowAutoSaveToast();
    }

    /// <summary>启用文件搜索 CheckBox 变更</summary>
    private void FileSearchEnabledCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;

        SaveFileSearchSettings();
    }

    /// <summary>搜索目录 TextBox 失焦保存</summary>
    private void FileSearchDirectoriesBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SaveFileSearchSettings();
    }

    /// <summary>搜索目录 TextBox 获得焦点时清除错误提示</summary>
    private void FileSearchDirectoriesBox_GotFocus(object sender, RoutedEventArgs e)
    {
        FileSearchDirectoriesError.Visibility = Visibility.Collapsed;
        FileSearchDirectoriesBox.ClearValue(System.Windows.Controls.Border.BorderBrushProperty);
    }

    /// <summary>每个目录最多扫描文件数 - 只允许数字</summary>
    private void FileSearchMaxFilesBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    /// <summary>每个目录最多扫描文件数 - 失焦保存</summary>
    private void FileSearchMaxFilesBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SaveFileSearchSettings();
    }

    /// <summary>最多显示结果数 - 只允许数字</summary>
    private void FileSearchMaxResultsBox_PreviewTextInput(object sender, System.Windows.Input.TextCompositionEventArgs e)
    {
        e.Handled = !e.Text.All(char.IsDigit);
    }

    /// <summary>最多显示结果数 - 失焦保存</summary>
    private void FileSearchMaxResultsBox_LostFocus(object sender, RoutedEventArgs e)
    {
        SaveFileSearchSettings();
    }

    /// <summary>递归搜索 CheckBox 变更</summary>
    private void FileSearchRecursiveCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_suppressSettingsEvents) return;

        SaveFileSearchSettings();
    }


}