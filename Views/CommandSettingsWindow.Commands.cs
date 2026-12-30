// ============================================================================
// 文件名：CommandSettingsWindow.Commands.cs
// 文件用途：命令管理面板的 CRUD、导入/导出、测试及配置加载逻辑。
// ============================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using Quanta.Core.Config;
using Quanta.Domain.Commands;
using Quanta.Domain.Search;
using Quanta.Infrastructure.Logging;
using Quanta.Infrastructure.Storage;
using Quanta.Presentation.Helpers;

namespace Quanta.Views;

public partial class CommandSettingsWindow
{
    /// <summary>
    /// 命令列表的过滤器函数。根据搜索文本对命令的关键字、名称、类型、路径进行模糊匹配。
    /// </summary>
    private bool CommandFilter(object obj)
    {
        if (obj is not CommandConfig cmd) return false;
        if (string.IsNullOrWhiteSpace(_commandSearchText)) return true;
        var q = _commandSearchText;
        return cmd.Aliases.Contains(q, StringComparison.OrdinalIgnoreCase)
            || cmd.Keyword.Contains(q, StringComparison.OrdinalIgnoreCase)
            || cmd.Name.Contains(q, StringComparison.OrdinalIgnoreCase)
            || cmd.Type.Contains(q, StringComparison.OrdinalIgnoreCase)
            || cmd.Path.Contains(q, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// DataGrid 加载行事件处理，为每行设置序号。
    /// </summary>
    private void CommandsGrid_LoadingRow(object sender, DataGridRowEventArgs e)
    {
        e.Row.Header = (e.Row.GetIndex() + 1).ToString();
        if (e.Row.Item is CommandConfig cmd)
            cmd.Index = e.Row.GetIndex() + 1;
    }

    private readonly Stack<(CommandConfig Command, int Index)> _deleted = new();
    private List<CommandConfig> _original = [];

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!CommitGrid() || (CommandDraft.HasChanges(_original, Commands) &&
            !ActionDialog.Show(this, Title, LocalizationService.Get("Unsaved"), LocalizationService.Get("Discard"), "Cancel")))
            e.Cancel = true;
        base.OnClosing(e);
    }

    private bool CommitGrid() =>
        CommandsGrid.CommitEdit(DataGridEditingUnit.Cell, true) && CommandsGrid.CommitEdit(DataGridEditingUnit.Row, true);

    private void LoadConfig()
    {
        Logger.Debug("Loading config...");
        _config = ConfigLoader.Load();

        _original = _config.Commands.OrderByDescending(c => c.ModifiedAt).Select(c => c.Copy()).ToList();
        Commands = new ObservableCollection<CommandConfig>(_original.Select(c => c.Copy()));

        if (_config?.Hotkey != null)
        {
            _currentHotkey = FormatHotkey(_config.Hotkey.Modifier, _config.Hotkey.Key);
            HotkeyTextBox.Text = string.IsNullOrEmpty(_currentHotkey)
                ? LocalizationService.Get("HotkeyPress") : _currentHotkey;
        }
        else
        {
            HotkeyTextBox.Text = LocalizationService.Get("HotkeyPress");
        }

        LoadAppSettings();

        _suppressRecordingEvents = true;
        LoadRecordingSettings();
        _suppressRecordingEvents = false;

        LoadExchangeRateSettings();
    }

    // ── CRUD ──────────────────────────────────────────────────────────

    /// <summary>
    /// 添加命令按钮点击事件处理。
    /// 创建一个空白命令插入到列表顶部，并自动进入编辑模式。
    /// </summary>
    private void AddCommand_Click(object sender, RoutedEventArgs e)
    {
        var cmd = new CommandConfig
        {
            Keyword = "",
            Name = "",
            Type = "Url",
            Path = "",
            Enabled = true,
            RunAsAdmin = false,
            RunHidden = false,
            ModifiedAt = DateTime.Now
        };
        if (!CommitGrid()) return;
        CommandSearchBox.Clear();
        Commands.Insert(0, cmd);
        CommandsGrid.SelectedItem = cmd;
        CommandsGrid.ScrollIntoView(cmd);

        CommandsGrid.Dispatcher.BeginInvoke(
            System.Windows.Threading.DispatcherPriority.Loaded, () =>
        {
            CommandsGrid.Focus();
            CommandsGrid.CurrentCell = new DataGridCellInfo(cmd, CommandsGrid.Columns[0]);
            CommandsGrid.BeginEdit();
        });


    }

    /// <summary>
    /// 删除命令按钮点击事件处理，移除当前选中的命令。
    /// </summary>
    private void DeleteCommand_Click(object sender, RoutedEventArgs e)
    {
        if (CommitGrid() && CommandsGrid.SelectedItem is CommandConfig selected)
        {
            _deleted.Push((selected, Commands.IndexOf(selected)));
            Commands.Remove(selected);
            UndoButton.IsEnabled = true;
        }
    }

    private void UndoCommand_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitGrid() || !_deleted.TryPop(out var entry)) return;
        Commands.Insert(Math.Min(entry.Index, Commands.Count), entry.Command);
        CommandsGrid.SelectedItem = entry.Command;
        UndoButton.IsEnabled = _deleted.Count != 0;
    }

    private void SaveCommand_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitGrid()) return;
        var next = CommandDraft.Prepare(_original, Commands, DateTime.Now);
        if (next == null)
        {
            ToastService.Instance.ShowWarning(LocalizationService.Get("InvalidCommand"), 4);
            return;
        }
        var config = ConfigLoader.Draft();
        config.Commands = next;
        if (!ConfigLoader.TrySave(config)) return;
        _original = next.Select(c => c.Copy()).ToList();
        Commands.Clear();
        foreach (var cmd in _original) Commands.Add(cmd.Copy());
        _deleted.Clear();
        UndoButton.IsEnabled = false;
        ShowAutoSaveToast();
    }

    private void More_Click(object sender, RoutedEventArgs e)
    {
        MoreButton.ContextMenu.PlacementTarget = MoreButton;
        MoreButton.ContextMenu.IsOpen = true;
    }

    private async void ExportCommands_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.SaveFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".json",
            FileName = "quanta-commands"
        };

        if (dialog.ShowDialog() == true)
        {
            var userCommands = Commands.ToList();
            var success = await CommandService.ExportCommandsAsync(dialog.FileName, userCommands);
            if (success)
                ToastService.Instance.ShowSuccess(LocalizationService.Get("ExportSuccess"));
            else
                ToastService.Instance.ShowError(LocalizationService.Get("ExportFailed"));
        }
    }

    /// <summary>
    /// 导入命令按钮点击事件处理。
    /// 打开文件选择对话框，从 JSON 文件导入命令。
    /// 自动跳过已存在的同名关键字命令，避免重复。
    /// </summary>
    private async void ImportCommands_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "JSON files (*.json)|*.json",
            DefaultExt = ".json"
        };

        if (dialog.ShowDialog() == true)
        {
            var (success, importedCommands, error) = await CommandService.ImportCommandsAsync(dialog.FileName);
            if (!success || importedCommands == null)
            {
                ToastService.Instance.ShowError(LocalizationService.Get("ImportFailed"));
                return;
            }

            int added = 0;
            int skipped = 0;
            var existingKeywords = new HashSet<string>(
                Commands.Select(c => c.Keyword.Trim()),
                StringComparer.OrdinalIgnoreCase);

            foreach (var cmd in importedCommands)
            {
                if (existingKeywords.Contains(cmd.Keyword.Trim()))
                {
                    skipped++;
                }
                else
                {
                    cmd.Id = Guid.NewGuid().ToString();
                    cmd.IsBuiltIn = false;
                    Commands.Insert(0, cmd);
                    existingKeywords.Add(cmd.Keyword.Trim());
                    added++;
                }
            }


            ToastService.Instance.ShowSuccess(LocalizationService.Get("ImportResult", added, skipped));
        }
    }

    // ── 测试 ──────────────────────────────────────────────────────────

    private void TestCommand_Click(object sender, RoutedEventArgs e)
    {
        if (!CommitGrid() || CommandsGrid.SelectedItem is not CommandConfig cmd) return;
        var (path, args) = CommandPolicy.Expand(cmd, "Quanta + 123");
        System.Windows.MessageBox.Show(this, $"{path} {args}".Trim(), LocalizationService.Get("Preview"),
            MessageBoxButton.OK, MessageBoxImage.Information);
    }
}
