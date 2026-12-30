/// <summary>
/// 搜索引擎核心模块
/// 负责处理用户输入的搜索查询，匹配自定义命令、内置命令、应用程序、文件和最近使用的文件。
/// 提供模糊匹配评分、命令执行、文件启动等功能。
/// </summary>

using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Quanta.Core.Config;
using Quanta.Domain.Commands;
using Quanta.Infrastructure.Logging;
using Quanta.Infrastructure.Storage;
using Quanta.Infrastructure.System;
using Quanta.Presentation.Helpers;
using Quanta.Views;

namespace Quanta.Domain.Search;

/// <summary>
/// 搜索提供程序接口
/// 所有搜索提供程序（如应用搜索、文件搜索、最近文件搜索）均需实现此接口。
/// </summary>
public interface ISearchProvider
{
    /// <summary>
    /// 根据查询字符串异步执行搜索
    /// </summary>
    /// <param name="query">用户输入的搜索关键词</param>
    /// <param name="cancellationToken">取消令牌，用于支持搜索取消操作</param>
    /// <returns>匹配的搜索结果列表</returns>
    Task<List<SearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default);

    /// <summary>
    /// 搜索提供程序的名称标识
    /// </summary>
    string Name { get; }
}

// ═════════════════════════════════════════════════════════════════════════════
// 辅助方法
// ═════════════════════════════════════════════════════════════════════════════

/// <summary>
/// 根据关键字获取对应的语言代码
/// </summary>
internal static partial class SearchEngineHelper
{
    public static string? GetLanguageCodeFromKeyword(string keyword)
    {
        return keyword.ToLower() switch
        {
            "english" or "en" or "eng" => "en-US",
            "chinese" or "zh" or "中文" => "zh-CN",
            "spanish" or "espanol" or "español" or "西班牙语" => "es-ES",
            _ => null
        };
    }
}

/// <summary>
/// 搜索引擎核心类
/// 负责统一调度各种搜索源（自定义命令、内置命令、命令路由等），
/// 并对搜索结果进行评分排序，最终返回给用户界面展示。
/// </summary>
public interface ILauncher
{
    Task<List<SearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default,
        Action<List<SearchResult>>? publishLocal = null);
    Task<bool> ExecuteResultAsync(SearchResult result, string param = "", string query = "",
        bool alternate = false, Func<CommandConfig, bool>? confirm = null);
}

public class SearchEngine : ILauncher
{
    /// <summary>
    /// 使用频率追踪器，用于记录和查询命令/文件的使用次数，辅助搜索结果排序
    /// </summary>
    private readonly UsageTracker _usageTracker;

    /// <summary>
    /// 命令路由器，负责处理特殊命令（如数学计算、网页搜索等）
    /// </summary>
    private readonly CommandRouter _commandRouter;

    /// <summary>
    /// 窗口管理器，负责枚举并切换到系统中的可见应用窗口
    /// </summary>
    private readonly WindowManager _windowManager;

    /// <summary>
    /// 文件搜索提供程序，在桌面和下载目录中搜索文件
    /// </summary>
    private readonly FileSearchProvider _fileSearchProvider;

    /// <summary>
    /// 用户自定义命令列表，从配置文件 config.json 中加载
    /// </summary>
    private List<CommandConfig> _customCommands = new();

    /// <summary>
    /// 搜索结果最大显示条数，从配置文件 AppSettings.MaxResults 读取
    /// </summary>
    private int _maxResults = 10;

    /// <summary>
    /// 自动生成二维码的文本长度阈值，超过此长度自动生成二维码
    /// </summary>
    private int _qrCodeThreshold = 20;

    /// <summary>
    /// 搜索结果评分器
    /// </summary>
    private readonly ISearchResultScorer _scorer;

    /// <summary>
    /// 可执行文件路径缓存
    /// </summary>
    private readonly IExecutablePathCache _pathCache;

    /// <summary>
    /// Windows 系统内置命令列表（静态模板，不含本地化文本）
    /// Keyword 为唯一标识，Name/Description 通过 LocalizationService 动态获取
    /// GroupKey 用于确定搜索结果分组（国际化 key）
    /// </summary>
    private static readonly List<CommandConfig> BuiltInCommandsTemplate = new()
    {
        // ── 常用系统工具（GroupCommand） ──────────────────────────
        new() { Keyword = "cmd",       Type = "Program", Path = "cmd.exe",      Arguments = "/k {param}", IsBuiltIn = true, GroupKey = "GroupCommand" },
        new() { Keyword = "powershell",Type = "Program", Path = "powershell.exe",Arguments = "-NoExit -Command \"{param}\"", IsBuiltIn = true, GroupKey = "GroupCommand" },
        new() { Keyword = "notepad",   Type = "Program", Path = "notepad.exe",  Arguments = "{param}",    IsBuiltIn = true, GroupKey = "GroupApp" },
        new() { Keyword = "calc",      Type = "Program", Path = "calc.exe",                               IsBuiltIn = true, GroupKey = "GroupApp" },
        new() { Keyword = "mspaint",   Type = "Program", Path = "mspaint.exe",                            IsBuiltIn = true, GroupKey = "GroupApp" },
        new() { Keyword = "explorer",  Type = "Program", Path = "explorer.exe", Arguments = "{param}",    IsBuiltIn = true, GroupKey = "GroupFile" },
        new() { Keyword = "taskmgr",   Type = "Program", Path = "taskmgr.exe",                            IsBuiltIn = true, GroupKey = "GroupSystem" },
        new() { Keyword = "devmgmt",   Type = "Program", Path = "devmgmt.msc",                            IsBuiltIn = true, GroupKey = "GroupSystem" },
        new() { Keyword = "services",  Type = "Program", Path = "services.msc",                           IsBuiltIn = true, GroupKey = "GroupSystem" },
        new() { Keyword = "regedit",   Type = "Program", Path = "regedit.exe",                            IsBuiltIn = true, GroupKey = "GroupSystem" },
        new() { Keyword = "control",   Type = "Program", Path = "control.exe",                            IsBuiltIn = true, GroupKey = "GroupSystem" },
        // ── 网络诊断（GroupNetwork） ──────────────────────────────
        new() { Keyword = "ipconfig",  Type = "Shell",   Path = "ipconfig {param}",                       IsBuiltIn = true, GroupKey = "GroupNetwork" },
        new() { Keyword = "ping",      Type = "Shell",   Path = "ping {param}",                           IsBuiltIn = true, GroupKey = "GroupNetwork" },
        new() { Keyword = "tracert",   Type = "Shell",   Path = "tracert {param}",                        IsBuiltIn = true, GroupKey = "GroupNetwork" },
        new() { Keyword = "nslookup",  Type = "Shell",   Path = "nslookup {param}",                       IsBuiltIn = true, GroupKey = "GroupNetwork" },
        new() { Keyword = "netstat",   Type = "Shell",   Path = "netstat -an",                            IsBuiltIn = true, GroupKey = "GroupNetwork" },
        // ── 系统控制（GroupPower） ────────────────────────────────
        new() { Keyword = "lock",      Type = "Program", Path = "rundll32.exe", Arguments = "user32.dll,LockWorkStation", IsBuiltIn = true, IconPath = "🔒", RunHidden = true, GroupKey = "GroupPower" },
        new() { Keyword = "shutdown",   Type = "Shell",   Path = "shutdown /s /t 0",                      IsBuiltIn = true, IconPath = "⏻", RunHidden = true, GroupKey = "GroupPower" },
        new() { Keyword = "restart",   Type = "Shell",   Path = "shutdown /r /t 0",                      IsBuiltIn = true, IconPath = "🔄", RunHidden = true, GroupKey = "GroupPower" },
        new() { Keyword = "sleep",     Type = "Shell",   Path = "rundll32.exe powrprof.dll,SetSuspendState 0,1,0", IsBuiltIn = true, IconPath = "💤", RunHidden = true, GroupKey = "GroupPower" },
        new() { Keyword = "emptybin",  Type = "Shell",   Path = "Clear-RecycleBin -Force -ErrorAction Stop", IsBuiltIn = true, IconPath = "🗑", RunHidden = true, GroupKey = "GroupSystem" },
        // ── Quanta 应用功能（GroupQuanta） ───────────────────────
        new() { Keyword = "setting",   Type = "SystemAction", Path = "setting",   IsBuiltIn = true, IconPath = "⚙",  GroupKey = "GroupQuanta" },
        new() { Keyword = "exit",      Type = "SystemAction", Path = "exit",      IsBuiltIn = true, IconPath = "✕",  GroupKey = "GroupQuanta" },
        new() { Keyword = "about",     Type = "SystemAction", Path = "about",     IsBuiltIn = true, IconPath = "ℹ",  GroupKey = "GroupQuanta" },
        new() { Keyword = "english",   Type = "SystemAction", Path = "english",   IsBuiltIn = true, IconPath = "EN", GroupKey = "GroupQuanta" },
        new() { Keyword = "chinese",   Type = "SystemAction", Path = "chinese",   IsBuiltIn = true, IconPath = "中", GroupKey = "GroupQuanta" },
        new() { Keyword = "spanish",   Type = "SystemAction", Path = "spanish",   IsBuiltIn = true, IconPath = "ES", GroupKey = "GroupQuanta" },
        new() { Keyword = "winrecord", Type = "SystemAction", Path = "winrecord", IsBuiltIn = true, IconPath = "🎤", GroupKey = "GroupApp" },
        // ── Quanta 特色功能（GroupFeature）──────────────────────
        // record/clip 加入模板仅用于模糊匹配发现；实际执行逻辑由 SearchAsync 短路处理
        // clip 使用 SystemAction，点击无效果但不会报错；用户需输入 "clip" 进入剪贴板历史
        new() { Keyword = "record",    Type = "RecordCommand", Path = "record",   IsBuiltIn = true, IconPath = "🎙", GroupKey = "GroupFeature" },
        new() { Keyword = "clip",      Type = "SystemAction",  Path = "clip",     IsBuiltIn = true, IconPath = "📋", GroupKey = "GroupFeature" },
    };

    /// <summary>
    /// 获取本地化后的内置命令列表
    /// </summary>
    internal static List<CommandConfig> GetBuiltInCommands()
    {
        return BuiltInCommandsTemplate.Select(cmd =>
        {
            var localized = new CommandConfig
            {
                Keyword = cmd.Keyword,
                Type = cmd.Type,
                Path = cmd.Path,
                Arguments = cmd.Arguments,
                IconPath = cmd.IconPath,
                RunHidden = cmd.RunHidden,
                IsBuiltIn = true,
                GroupKey = cmd.GroupKey,
                Name = LocalizationService.Get($"BuiltinCmd_{cmd.Keyword}"),
                Description = LocalizationService.Get($"BuiltinDesc_{cmd.Keyword}")
            };
            return localized;
        }).ToList();
    }

    /// <summary>
    /// 根据分组 key 返回分组排序权重
    /// </summary>
    internal static int GetGroupOrder(string groupKey) => groupKey switch
    {
        "GroupCalc"    => 0,
        "GroupQRCode"  => 0,
        "GroupCommand" => 1,
        "GroupApp"     => 2,
        "GroupSystem"  => 3,
        "GroupNetwork" => 4,
        "GroupPower"   => 5,
        "GroupFeature" => 6,
        "GroupQuanta"  => 7,
        "GroupFile"    => 8,
        "GroupWindow"  => 9,
        _              => 10,
    };

    /// <summary>
    /// 搜索引擎构造函数，通过 DI 注入所有依赖
    /// </summary>
    /// <param name="usageTracker">使用频率追踪器实例</param>
    /// <param name="commandRouter">命令路由器实例</param>
    /// <param name="fileSearchProvider">文件搜索提供程序</param>
    /// <param name="windowManager">窗口管理器实例</param>
    /// <param name="scorer">搜索结果评分器实例</param>
    /// <param name="pathCache">可执行文件路径缓存实例</param>
    public SearchEngine(UsageTracker usageTracker, CommandRouter commandRouter, FileSearchProvider fileSearchProvider,
        WindowManager windowManager, ISearchResultScorer scorer, IExecutablePathCache pathCache)
    {
        _usageTracker = usageTracker;
        _commandRouter = commandRouter;
        _windowManager = windowManager;
        _fileSearchProvider = fileSearchProvider;
        _scorer = scorer;
        _pathCache = pathCache;

        LoadCustomCommands();
        ConfigLoader.ConfigChanged += OnConfigChanged;
    }


    /// <summary>
    /// 从配置文件加载用户自定义命令到内存
    /// 使用 ConfigLoader.Load() 读取（带缓存）
    /// </summary>
    private void LoadCustomCommands()
    {
        var config = ConfigLoader.Load();
        _customCommands = config.Commands ?? new List<CommandConfig>();
        _maxResults = config.AppSettings?.MaxResults > 0 ? config.AppSettings.MaxResults : 10;
        _qrCodeThreshold = config.AppSettings?.QRCodeThreshold > 0 ? config.AppSettings.QRCodeThreshold : 20;
    }

    /// <summary>
    /// 重新加载命令到内存（强制清除配置缓存后重新读取文件）
    /// 通常在关闭设置界面后调用，确保内存中的命令与配置文件同步
    /// </summary>
    public void ReloadCommands()
    {
        var config = ConfigLoader.Reload();
        _customCommands = config.Commands ?? new List<CommandConfig>();
        _maxResults = config.AppSettings?.MaxResults > 0 ? config.AppSettings.MaxResults : 10;
        _qrCodeThreshold = config.AppSettings?.QRCodeThreshold > 0 ? config.AppSettings.QRCodeThreshold : 20;
    }


    /// <summary>
    /// 配置变更时同步刷新内存中的命令与搜索参数。
    /// </summary>
    private void OnConfigChanged(object? sender, AppConfig config)
    {
        _fileSearchProvider.Invalidate();
        _customCommands = config.Commands ?? new List<CommandConfig>();
        _maxResults = config.AppSettings?.MaxResults > 0 ? config.AppSettings.MaxResults : 10;
        _qrCodeThreshold = config.AppSettings?.QRCodeThreshold > 0 ? config.AppSettings.QRCodeThreshold : 20;
    }

    /// <summary>
    /// 执行异步搜索的核心方法。
    /// 当查询为空时返回最近使用的命令；否则并发搜索自定义命令、应用程序、文件和窗口，
    /// 最终按分组优先级和匹配分数排序，返回前 N 条结果（N 由配置决定）。
    /// </summary>
    /// <param name="query">用户输入的搜索关键词</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>按分组+分数排序的搜索结果列表</returns>
    public async Task<List<SearchResult>> SearchAsync(string query, CancellationToken cancellationToken = default,
        Action<List<SearchResult>>? publishLocal = null)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(query)) return GetDefaultResults();

        var parts = query.TrimStart().Split(' ', 2);
        string keyword = parts[0].ToLowerInvariant();
        string? argument = parts.Length == 2 ? parts[1] : null;
        if (keyword == "clip") return ClipboardHistoryService.Instance.Search(argument?.Trim() ?? "");
        if (keyword == "record") return [BuildRecordCommandResult(argument?.Trim() ?? "")];

        var commands = BuildCommandIndex(_customCommands.Where(c => c.Enabled).Concat(GetBuiltInCommands()));
        if (argument != null && commands.TryGetValue($"cmd:{keyword}", out var inline)
            && inline.Type.Equals("url", StringComparison.OrdinalIgnoreCase) && CommandPolicy.HasParameter(inline))
        {
            var web = BuildRow(inline, 1, keyword);
            web.InlineParameter = argument;
            return [web];
        }

        var local = new List<SearchResult>();
        if (query.Length < 256)
        {
            bool initials = ConfigLoader.Load().AppSettings.MatchInitials;
            foreach (var cmd in commands.Values)
            {
                double score = NameMatcher.Match(cmd, query, initials, _scorer);
                if (score > 0) local.Add(BuildRow(cmd, score, query));
            }
            local.AddRange(_commandRouter.GetTextCommandSuggestions(query));
        }
        if (local.Count > 0 && query.Length >= 2 && !local.Any(r => CommandPolicy.IsExact(r, query)))
            publishLocal?.Invoke(Rank(local));

        bool explicitQr = keyword == "qr" && !string.IsNullOrWhiteSpace(argument);
        if (!explicitQr)
        {
            var tool = await _commandRouter.TryHandleCommandAsync(query, cancellationToken);
            if (tool != null)
            {
                if (string.IsNullOrEmpty(tool.GroupLabel) || tool.GroupLabel == "Command")
                    tool.GroupLabel = LocalizationService.Get(tool.Type == SearchResultType.Command ? "GroupCommand" : "GroupCalc");
                tool.Index = 1;
                tool.Id = "tool:" + tool.Type;
                // A configured keyword such as "abc" takes precedence over implicit hex input.
                if (local.Any(x => CommandPolicy.IsExact(x, query))) return Rank(local.Append(tool));
                return [tool];
            }
        }

        if (explicitQr || (query.Length > _qrCodeThreshold && local.Count == 0))
        {
            string content = explicitQr ? argument! : query;
            var service = QRCodeService.Instance;
            var image = service.CanGenerateQRCode(content)
                ? await Task.Run(() => service.GenerateQRCode(content, 4), cancellationToken) : null;
            return [new SearchResult
            {
                Index = 1, Id = "tool:qr", QRCodeContent = content, QRCodeImage = image,
                Title = LocalizationService.Get(image == null ? "QRCodeTooLong" : "QRCodeGenerate"),
                Subtitle = content.Length > 60 ? content[..60] + "…" : content,
                Type = image == null ? SearchResultType.Notice : SearchResultType.QRCode,
                GroupLabel = LocalizationService.Get("GroupQRCode")
            }];
        }

        if (query.Length < 2 || local.Any(r => CommandPolicy.IsExact(r, query))) return Rank(local);
        var files = Task.Run(() => _fileSearchProvider.SearchAsync(query, cancellationToken), cancellationToken);
        var windows = Task.Run(() => FindWindows(query, cancellationToken), cancellationToken);
        await Task.WhenAll(files, windows);
        cancellationToken.ThrowIfCancellationRequested();
        return Rank(local.Concat(await files).Concat(await windows));
    }

    private List<SearchResult> FindWindows(string query, CancellationToken token)
    {
        var matches = new List<SearchResult>();
        foreach (var w in _windowManager.GetVisibleWindows())
        {
            token.ThrowIfCancellationRequested();
            if (!w.Title.Contains(query, StringComparison.OrdinalIgnoreCase)) continue;
            w.Id = $"window:{w.WindowHandle}";
            w.MatchScore = w.Title.Equals(query, StringComparison.OrdinalIgnoreCase) ? .99
                : w.Title.StartsWith(query, StringComparison.OrdinalIgnoreCase) ? .91 : .8;
            w.GroupLabel = LocalizationService.Get("GroupWindow");
            w.GroupOrder = GetGroupOrder("GroupWindow");
            w.QueryMatch = query;
            matches.Add(w);
        }
        return matches;
    }

    private List<SearchResult> Rank(IEnumerable<SearchResult> results)
    {
        var rows = results.ToList();
        foreach (var row in rows) row.LastUsedTime = _usageTracker.GetLastUsedTime(row.Id);
        return OrderResults(rows, _maxResults, _usageTracker.GetUsageCount);
    }

    internal static List<SearchResult> OrderResults(
        IEnumerable<SearchResult> results, int maxResults, Func<string, int>? usageCountProvider = null)
    {
        usageCountProvider ??= _ => 0;
        var sorted = results
            .OrderByDescending(r => r.MatchScore == 1 && r.CommandConfig != null)
            .ThenByDescending(r => r.CommandConfig?.Pinned == true)
            .ThenByDescending(r => r.MatchScore)
            .ThenBy(r => r.GroupOrder)
            .ThenByDescending(r => r.LastUsedTime)
            .ThenByDescending(r => usageCountProvider(r.Id))
            .Take(maxResults)
            .ToList();
        for (int i = 0; i < sorted.Count; i++) sorted[i].Index = i + 1;
        return sorted;
    }

    private static SearchResult BuildRow(CommandConfig cmd, double score, string query)
    {
        if (cmd.Type.Equals("RecordCommand", StringComparison.OrdinalIgnoreCase))
        {
            var record = BuildRecordCommandResult("");
            record.MatchScore = score;
            return record;
        }
        var group = string.IsNullOrEmpty(cmd.GroupKey) ? "GroupCommand" : cmd.GroupKey;
        var type = cmd.Type.Equals("SystemAction", StringComparison.OrdinalIgnoreCase)
            ? SearchResultType.SystemAction : SearchResultType.CustomCommand;
        if (cmd.Keyword == "clip") type = SearchResultType.Suggestion;
        return new SearchResult
        {
            Id = $"cmd:{cmd.Keyword}", Title = cmd.Keyword, Subtitle = cmd.Name,
            Type = type, Path = cmd.Path, CommandConfig = cmd, MatchScore = score,
            GroupLabel = LocalizationService.Get(group), GroupOrder = GetGroupOrder(group),
            QueryMatch = query, Index = 1
        };
    }

    private List<SearchResult> GetDefaultResults() =>
        Rank(BuildCommandIndex(_customCommands.Concat(GetBuiltInCommands())).Values
            .Where(c => c.Enabled && !CommandPolicy.IsProtected(c))
            .Select(c => BuildRow(c, .5, "")));

    /// <summary>
    /// 构建关键字 → 命令 的索引，方便按使用记录 ID（cmd:{Keyword}）查找。
    /// 冲突安全构造：自定义命令优先于内置命令（Concat 在前），重复关键字时取先出现者，
    /// 行为确定且不抛 ArgumentException（大小写不敏感，与搜索匹配规则一致）。
    /// 抽取为独立方法便于单元测试重复关键字场景。
    /// </summary>
    /// <param name="commands">待索引的命令列表（顺序即优先级，先出现者优先）</param>
    /// <returns>以 cmd:{Keyword} 为键的命令索引</returns>
    internal static Dictionary<string, CommandConfig> BuildCommandIndex(IEnumerable<CommandConfig> commands)
    {
        return commands
            .GroupBy(c => $"cmd:{c.Keyword}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    public static double CalculateFuzzyScore(string query, string target) =>
        SearchResultScorer.Instance.CalculateFuzzyScore(query, target);

    public async Task<bool> ExecuteResultAsync(SearchResult result, string param = "", string query = "",
        bool alternate = false, Func<CommandConfig, bool>? confirm = null)
    {
        if (!CommandPolicy.Authorize(result, query, confirm ?? (_ => false))) return false;
        switch (result.Type)
        {
            case SearchResultType.Application:
            case SearchResultType.File:
            case SearchResultType.RecentFile:
                return await LaunchFileAsync(result);
            case SearchResultType.Window:
                return alternate ? _windowManager.OpenAnother(result) : _windowManager.ActivateWindow(result);
            case SearchResultType.Clipboard:
            case SearchResultType.Color:
            case SearchResultType.Calculator:
                return ResultClipboard.Copy(result, alternate);
            case SearchResultType.Command:
                return await ExecutePowerShellResultAsync(result);
            case SearchResultType.CustomCommand:
                return await RunCommandAsync(result, param);
            case SearchResultType.QRCode:
                var image = await Task.Run(() => QRCodeService.Instance.GenerateQRCodeAutoSize(result.QRCodeContent));
                if (image == null) return false;
                System.Windows.Clipboard.SetImage(image);
                ToastService.Instance.ShowSuccess(LocalizationService.Get("QRCodeCopied"));
                return true;
            case SearchResultType.SystemAction:
                return ExecuteSystemAction(result.Path);
            default:
                return false;
        }
    }

    private async Task<bool> ExecutePowerShellResultAsync(SearchResult result)
    {
        var command = result.Path;
        if (string.IsNullOrEmpty(command)) return false;

        CommandResult commandResult;
        try
        {
            commandResult = await _commandRouter.ExecutePowerShellCommandAsync(command);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        result.Data = commandResult;

        if (!commandResult.Success)
        {
            // 错误输出可能非常长（如向 stderr 写大量内容的命令），截断后再提示
            var message = string.IsNullOrEmpty(commandResult.Error)
                ? LocalizationService.Get("PowerShellExecuteFailed")
                : commandResult.Error.Length > 200
                    ? commandResult.Error.Substring(0, 200) + "..."
                    : commandResult.Error;
            ToastService.Instance.ShowError(message);
            return false;
        }

        // 输出非空时复制到剪贴板，与计算器结果的行为保持一致
        if (!string.IsNullOrEmpty(commandResult.Output))
        {
            System.Windows.Application.Current.Dispatcher.Invoke(() =>
                System.Windows.Clipboard.SetText(commandResult.Output));
            ToastService.Instance.ShowSuccess(LocalizationService.Get("CopiedToClipboard"));
        }
        return true;
    }

    /// <summary>
    /// 构建录音命令的搜索结果，加载当前录音配置
    /// </summary>
    private static SearchResult BuildRecordCommandResult(string filePrefix)
    {
        var config = ConfigLoader.Load();
        var recSettings = config.RecordingSettings ?? new RecordingSettings();

        var outputDir = string.IsNullOrEmpty(recSettings.OutputPath)
            ? Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
            : recSettings.OutputPath;

        var recordData = new RecordCommandData
        {
            FilePrefix = filePrefix,
            Source = recSettings.Source,
            Format = recSettings.Format,
            SampleRate = recSettings.SampleRate,
            Bitrate = recSettings.Bitrate,
            Channels = recSettings.Channels,
            OutputPath = recSettings.OutputPath
        };

        return new SearchResult
        {
            Index = 1,
            Id = "cmd:record",
            Title = string.IsNullOrEmpty(filePrefix) ? "record" : $"record {filePrefix}",
            Subtitle = LocalizationService.Get("RecordCommandDesc"),
            Path = "record",
            IconText = "🎙",
            Type = SearchResultType.RecordCommand,
            MatchScore = 1.0,
            GroupLabel = LocalizationService.Get("GroupFeature"),
            GroupOrder = GetGroupOrder("GroupFeature"),
            QueryMatch = "record",
            RecordData = recordData
        };
    }

    /// <summary>
    /// 执行系统操作（设置、关于、切换语言）
    /// </summary>
    private bool ExecuteSystemAction(string action)
    {
        var app = System.Windows.Application.Current;
        var mainWindow = app.MainWindow;

        // 先检查是否是语言切换关键字
        var langCode = SearchEngineHelper.GetLanguageCodeFromKeyword(action ?? "");
        if (!string.IsNullOrEmpty(langCode))
        {
            LocalizationService.CurrentLanguage = langCode;
            app.Dispatcher.Invoke(() =>
            {
                if (mainWindow is Views.MainWindow mw)
                {
                    mw.RefreshLocalization();
                }
            });
            ToastService.Instance.ShowSuccess(LocalizationService.Get("LanguageChanged"));
            return true;
        }

        switch (action?.ToLower())
        {
            case "about":
                // 显示关于信息（使用 Toast）
                app.Dispatcher.Invoke(() =>
                {
                    ToastService.Instance.ShowInfo($"{LocalizationService.Get("Author")}: yeal911\n{LocalizationService.Get("Email")}: yeal91117@gmail.com", 3.0);
                });
                return true;

            case "winrecord":
                // 打开 Windows 内置录音机
                Logger.Debug("[winrecord] 开始尝试打开 Windows 录音机...");

                bool started = false;

                // 方法1: 使用 explorer.exe 打开 AppsFolder 中的录音机
                // 这是最可靠的方法，兼容性最好
                try
                {
                    Logger.Debug("[winrecord] 方法1: explorer.exe shell:AppsFolder...");
                    var psi1 = new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = "explorer.exe",
                        Arguments = "shell:AppsFolder\\Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe!App",
                        UseShellExecute = false
                    };
                    System.Diagnostics.Process.Start(psi1);
                    Logger.Debug("[winrecord] 方法1 启动成功!");
                    started = true;
                }
                catch (Exception ex)
                {
                    Logger.Debug($"[winrecord] 方法1 失败: {ex.Message}");
                }

                // 方法2: 尝试 ms-voicesRecorder: URI
                if (!started)
                {
                    try
                    {
                        Logger.Debug("[winrecord] 方法2: ms-voicesRecorder:");
                        var psi2 = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "ms-voicesRecorder:",
                            UseShellExecute = true
                        };
                        System.Diagnostics.Process.Start(psi2);
                        Logger.Debug("[winrecord] 方法2 启动成功!");
                        started = true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug($"[winrecord] 方法2 失败: {ex.Message}");
                    }
                }

                // 方法3: 尝试 ms-soundrecorder: URI
                if (!started)
                {
                    try
                    {
                        Logger.Debug("[winrecord] 方法3: ms-soundrecorder:");
                        var psi3 = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "ms-soundrecorder:",
                            UseShellExecute = true
                        };
                        System.Diagnostics.Process.Start(psi3);
                        Logger.Debug("[winrecord] 方法3 启动成功!");
                        started = true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug($"[winrecord] 方法3 失败: {ex.Message}");
                    }
                }

                // 方法4: 通过 cmd start 命令
                if (!started)
                {
                    try
                    {
                        Logger.Debug("[winrecord] 方法4: cmd /c start shell:AppsFolder...");
                        var psi4 = new System.Diagnostics.ProcessStartInfo
                        {
                            FileName = "cmd.exe",
                            Arguments = "/c start shell:AppsFolder\\Microsoft.WindowsSoundRecorder_8wekyb3d8bbwe!App",
                            UseShellExecute = false,
                            CreateNoWindow = true
                        };
                        System.Diagnostics.Process.Start(psi4);
                        Logger.Debug("[winrecord] 方法4 启动成功!");
                        started = true;
                    }
                    catch (Exception ex)
                    {
                        Logger.Debug($"[winrecord] 方法4 失败: {ex.Message}");
                    }
                }

                if (!started)
                {
                    Logger.Debug("[winrecord] 所有方法都失败，显示提示");
                    System.Windows.Application.Current.Dispatcher.Invoke(() =>
                        ToastService.Instance.ShowWarning(LocalizationService.Get("RecorderMissing")));
                }
                return true;

            default:
                return false;
        }
    }

    /// <summary>
    /// 执行自定义命令
    /// 根据命令类型（url/program/directory/shell/calculator）执行不同的操作逻辑。
    /// 支持参数占位符替换（{param}、{query}、{%p}），支持管理员权限运行和隐藏窗口模式。
    /// </summary>
    /// <param name="result">包含命令配置的搜索结果</param>
    /// <param name="param">用户传入的参数，用于替换命令路径和参数中的占位符</param>
    /// <returns>命令执行是否成功</returns>
    private async Task<bool> RunCommandAsync(SearchResult result, string param)
    {
        if (result.CommandConfig is not { Enabled: true } cmd) return false;
        try
        {
            var (processedPath, processedArgs) = CommandPolicy.Expand(cmd, param);
            switch (cmd.Type.ToLower())
            {
                // URL 类型：使用默认浏览器打开网址
                case "url":
                    var url = processedPath;
                    Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
                    _usageTracker.RecordUsage(result.Id);
                    return true;

                // 程序类型：启动可执行程序
                case "program":
                    var programPath = processedPath;

                    // 如果文件不存在且不是绝对路径，尝试在 PATH 环境变量中查找
                    if (!File.Exists(programPath) && !Path.IsPathRooted(programPath))
                    {
                        programPath = _pathCache.FindInPath(programPath) ?? programPath;
                    }

                    var psi = new ProcessStartInfo
                    {
                        FileName = programPath,
                        Arguments = processedArgs,
                        UseShellExecute = !cmd.RunHidden,
                        WorkingDirectory = string.IsNullOrEmpty(cmd.WorkingDirectory)
                            ? Path.GetDirectoryName(programPath)
                            : cmd.WorkingDirectory,
                        CreateNoWindow = cmd.RunHidden
                    };

                    // 以管理员身份运行
                    if (cmd.RunAsAdmin)
                    {
                        psi.Verb = "runas";
                    }

                    Process.Start(psi);
                    _usageTracker.RecordUsage(result.Id);
                    return true;

                // 目录类型：使用资源管理器打开文件夹
                case "directory":
                    var dirPath = processedPath;
                    if (System.IO.Directory.Exists(dirPath))
                    {
                        Process.Start(new ProcessStartInfo
                        {
                            FileName = "explorer.exe",
                            Arguments = dirPath,
                            UseShellExecute = true,
                            WorkingDirectory = cmd.WorkingDirectory
                        });
                        _usageTracker.RecordUsage(result.Id);
                        return true;
                    }
                    Logger.Warn($"Directory not found: {dirPath}");
                    return false;

                // Shell 类型：通过 PowerShell 执行命令行命令
                case "shell":
                    {
                        var shellCmd = processedPath;
                        if (!string.IsNullOrEmpty(processedArgs))
                            shellCmd += " " + processedArgs;


                        ProcessStartInfo shellPsi;
                        if (cmd.RunHidden)
                        {
                            // 隐藏窗口执行
                            shellPsi = new ProcessStartInfo
                            {
                                FileName = "powershell.exe",
                                Arguments = $"-NoProfile -ExecutionPolicy Bypass -Command \"{shellCmd}\"",
                                UseShellExecute = false,
                                CreateNoWindow = true,
                                WorkingDirectory = string.IsNullOrEmpty(cmd.WorkingDirectory)
                                    ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                                    : cmd.WorkingDirectory
                            };
                        }
                        else
                        {
                            // 显示窗口执行（以便查看输出）
                            shellPsi = new ProcessStartInfo
                            {
                                FileName = "cmd.exe",
                                Arguments = $"/c {shellCmd}",
                                UseShellExecute = true,
                                CreateNoWindow = false,
                                WorkingDirectory = string.IsNullOrEmpty(cmd.WorkingDirectory)
                                    ? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
                                    : cmd.WorkingDirectory
                            };
                        }


                        // 启动进程后不等待完成（即发即忘，提升响应速度）
                        var process = Process.Start(shellPsi);

                        _usageTracker.RecordUsage(result.Id);
                        return true;
                    }

                // 计算器类型：对表达式求值
                case "calculator":
                    var calcResult = CommandRouter.Calculate(processedPath);
                    if (!calcResult.CanExecute) ToastService.Instance.ShowError(calcResult.Subtitle);
                    return ResultClipboard.Copy(calcResult, false);

                case "systemaction":
                    return ExecuteSystemAction(processedPath);

                default:
                    Logger.Warn($"Unknown command type: {cmd.Type}");
                    return false;
            }
        }
        catch (Exception ex)
        {
            Logger.Error($"Failed to execute command: {cmd.Keyword}", ex);
            return false;
        }
    }

    private async Task<bool> LaunchFileAsync(SearchResult result)
    {
        try
        {
            var psi = new ProcessStartInfo { FileName = result.Path, UseShellExecute = true };
            Process.Start(psi);
            _usageTracker.RecordUsage(result.Id);
            return await Task.FromResult(true);
        }
        catch
        {
            return false;
        }
    }
}
