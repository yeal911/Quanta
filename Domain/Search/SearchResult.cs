// ============================================================================
// 文件名: SearchResult.cs
// 文件用途: 定义搜索结果相关的模型类和枚举，包括搜索结果类型枚举、搜索结果数据模型
//          以及命令执行结果模型。这些模型用于在搜索引擎与界面层之间传递数据。
// ============================================================================

using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Media.Imaging;
using Quanta.Core.Config;
using Quanta.Presentation.Helpers;

namespace Quanta.Domain.Search;

/// <summary>
/// 搜索结果类型枚举，标识搜索结果的来源类别。
/// </summary>
public enum SearchResultType
{
    /// <summary>已安装的应用程序</summary>
    Application,
    /// <summary>本地文件</summary>
    File,
    /// <summary>最近使用的文件</summary>
    RecentFile,
    /// <summary>已打开的窗口</summary>
    Window,
    /// <summary>内置命令</summary>
    Command,
    /// <summary>计算器表达式</summary>
    Calculator,
    /// <summary>网页搜索</summary>
    WebSearch,
    /// <summary>用户自定义命令</summary>
    CustomCommand,
    /// <summary>二维码生成</summary>
    QRCode,
    /// <summary>系统操作（设置、关于、切换语言）</summary>
    SystemAction,
    /// <summary>录音命令</summary>
    RecordCommand,
    Clipboard,
    Suggestion,
    Color,
    Notice
}

/// <summary>
/// 搜索结果模型类，封装单条搜索结果的所有信息，供界面展示和执行使用。
/// </summary>
public class SearchResult
{
    public string DisplayName => CommandConfig != null && !string.IsNullOrWhiteSpace(CommandConfig.Name)
        ? CommandConfig.Name : !string.IsNullOrEmpty(SubtitleSmall) ? SubtitleSmall : Title;
    public string Detail => CommandConfig != null
        ? string.Join("   ·   ", new[] { Title, InlineParameter ?? (CommandConfig.IsBuiltIn ? "" : Path) }
            .Where(t => !string.IsNullOrWhiteSpace(t))) : Subtitle;
    public string Shortcut => CanExecute && Index is >= 1 and <= 9 ? $"Ctrl+{Index}" : "";
    public string Symbol => Type switch
    {
        SearchResultType.Application => "\uE8A9",
        SearchResultType.File or SearchResultType.RecentFile => "\uE8A5",
        SearchResultType.Window => "\uE7F4",
        SearchResultType.Clipboard => "\uE77F",
        SearchResultType.Calculator => "\uE8EF",
        SearchResultType.Suggestion => "\uE8B1",
        SearchResultType.SystemAction when Path == "exit" => "\uE8AC",
        SearchResultType.SystemAction => "\uE713",
        SearchResultType.Notice => "\uE7BA",
        _ when RequiresConfirmation => "\uE7E8",
        _ when CommandConfig?.Type.Equals("url", StringComparison.OrdinalIgnoreCase) == true => "\uE774",
        _ when CommandConfig?.Type.Equals("directory", StringComparison.OrdinalIgnoreCase) == true => "\uE8B7",
        _ => "\uE756"
    };
    public string? InlineParameter { get; set; }
    public string? AlternateCopy { get; set; }
    public string? CopyValue => Type switch
    {
        SearchResultType.Color => ColorInfo?.Hex,
        SearchResultType.Clipboard => Data as string,
        SearchResultType.Calculator when Data is CommandResult { Success: true } output => output.Output,
        _ => null
    };

    public bool CanExecute => Type switch
    {
        SearchResultType.Notice => false,
        SearchResultType.Calculator or SearchResultType.Color or SearchResultType.Clipboard =>
            !string.IsNullOrEmpty(CopyValue),
        SearchResultType.QRCode => QRCodeImage != null,
        SearchResultType.CustomCommand => CommandConfig?.Enabled == true,
        _ => true
    };

    public bool RequiresConfirmation => CommandPolicy.IsProtected(CommandConfig);
    public bool HasParameter => Type == SearchResultType.RecordCommand ||
        (Type == SearchResultType.CustomCommand && CommandPolicy.HasParameter(CommandConfig));

    /// <summary>稳定 ID 用于保留选择及记录使用频率。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString();

    /// <summary>搜索结果标题，通常显示命令关键字或应用名称</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>搜索结果副标题，显示补充说明信息</summary>
    public string Subtitle { get; set; } = string.Empty;

    /// <summary>副标题（较小字体），用于显示次要信息如汇率双向换算</summary>
    public string SubtitleSmall { get; set; } = string.Empty;

    /// <summary>执行路径或 URL 地址</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>搜索结果的类型分类</summary>
    public SearchResultType Type { get; set; }

    /// <summary>该结果被使用的次数，用于排序优化</summary>
    public int UsageCount { get; set; }

    /// <summary>最后一次使用时间</summary>
    public DateTime LastUsedTime { get; set; }

    /// <summary>搜索匹配得分，分数越高表示与查询越相关</summary>
    public double MatchScore { get; set; }

    /// <summary>附加数据，可携带任意类型的扩展信息</summary>
    public object? Data { get; set; }

    /// <summary>窗口句柄，当结果类型为 Window 时使用</summary>
    public IntPtr WindowHandle { get; set; }

    /// <summary>关联的自定义命令配置，当结果类型为 CustomCommand 时使用</summary>
    public CommandConfig? CommandConfig { get; set; }

    /// <summary>显示序号，用于界面列表中的排列顺序</summary>
    public int Index { get; set; }

    /// <summary>显示图标文本（emoji），根据命令类型或自定义 IconPath 生成</summary>
    public string IconText { get; set; } = "";

    /// <summary>分组标签，用于搜索结果在界面中按类型分组显示（Command/App/File/Window/Calc/Web）</summary>
    public string GroupLabel { get; set; } = "Command";

    /// <summary>分组排序权重，数值越小越靠前（Command=0, App=1, File=2, Window=3, Calc=4, Web=5）</summary>
    public int GroupOrder { get; set; } = 0;

    /// <summary>触发本次匹配的搜索词，用于在 Title 中高亮显示匹配字符</summary>
    public string QueryMatch { get; set; } = "";

    /// <summary>二维码图片，当结果类型为 QRCode 时使用</summary>
    public System.Windows.Media.Imaging.BitmapImage? QRCodeImage { get; set; }

    /// <summary>颜色预览图片，当结果为颜色转换时使用</summary>
    public System.Windows.Media.Imaging.BitmapImage? ColorPreviewImage { get; set; }

    /// <summary>颜色信息，当结果为颜色转换时使用（包含HEX、RGB、HSL）</summary>
    public ColorInfo? ColorInfo { get; set; }

    /// <summary>二维码对应的原始文本内容</summary>
    public string QRCodeContent { get; set; } = "";

    /// <summary>录音命令数据，当结果类型为 RecordCommand 时使用</summary>
    public RecordCommandData? RecordData { get; set; }
}

/// <summary>
/// 录音命令数据类，持有当前录音配置（支持属性变更通知，供 UI 绑定）。
/// </summary>
public class RecordCommandData : INotifyPropertyChanged
{
    private string _source = "Mic";
    private string _format = "m4a";
    private int _sampleRate = 16000;
    private int _bitrate = 32;
    private int _channels = 1;
    private string _outputPath = "";
    private string _filePrefix = "";

    public string[] Sources => ["Mic", "Speaker", "Mic&Speaker"];
    public string[] Formats => ["m4a", "mp3"];
    public int[] Bitrates => [32, 64, 96, 128, 160];
    public int[] ChannelOptions => [1, 2];
    public string StartLabel => LocalizationService.Get("RecordCommandDesc");
    public string SourceLabel => LocalizationService.Get("RecordSource");
    public string FormatLabel => LocalizationService.Get("RecordFormat");
    public string BitrateLabel => LocalizationService.Get("RecordBitrate");
    public string ChannelsLabel => LocalizationService.Get("RecordChannels");

    /// <summary>录制文件名前缀（用户输入参数）</summary>
    public string FilePrefix { get => _filePrefix; set { _filePrefix = value; OnPropertyChanged(); OnPropertyChanged(nameof(OutputFileName)); } }

    /// <summary>录制源</summary>
    public string Source { get => _source; set { _source = value; OnPropertyChanged(); OnPropertyChanged(nameof(SourceIcon)); } }

    /// <summary>录制源对应的 Emoji 图标：Mic=🎙，Speaker=🔊，Mic&amp;Speaker=🎙🔊</summary>
    public string SourceIcon => _source switch
    {
        "Speaker" => "🔊",
        "Mic&Speaker" => "🎙🔊",
        _ => "🎙"
    };

    /// <summary>输出格式</summary>
    public string Format { get => _format; set { _format = value; OnPropertyChanged(); OnPropertyChanged(nameof(OutputFileName)); } }

    /// <summary>采样率（Hz）</summary>
    public int SampleRate { get => _sampleRate; set { _sampleRate = value; OnPropertyChanged(); OnPropertyChanged(nameof(SampleRateDisplay)); } }

    /// <summary>码率（kbps）</summary>
    public int Bitrate { get => _bitrate; set { _bitrate = value; OnPropertyChanged(); OnPropertyChanged(nameof(BitrateDisplay)); } }

    /// <summary>声道数</summary>
    public int Channels { get => _channels; set { _channels = value; OnPropertyChanged(); OnPropertyChanged(nameof(ChannelsDisplay)); } }

    /// <summary>默认输出路径</summary>
    public string OutputPath { get => _outputPath; set { _outputPath = value; OnPropertyChanged(); OnPropertyChanged(nameof(OutputFileName)); } }

    /// <summary>采样率显示文本</summary>
    public string SampleRateDisplay => $"{_sampleRate}Hz";

    /// <summary>码率显示文本</summary>
    public string BitrateDisplay => $"{_bitrate}kbps";

    /// <summary>声道显示文本</summary>
    public string ChannelsDisplay => _channels == 1
        ? LocalizationService.Get("RecordChannelMono")
        : LocalizationService.Get("RecordChannelStereo");

    /// <summary>预览输出文件名</summary>
    public string OutputFileName
    {
        get
        {
            var prefix = string.IsNullOrWhiteSpace(_filePrefix) ? "" : _filePrefix + "_";
            var ts = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var dir = string.IsNullOrEmpty(_outputPath)
                ? Environment.GetFolderPath(Environment.SpecialFolder.Desktop)
                : _outputPath;
            return System.IO.Path.Combine(dir, $"{prefix}record_{ts}.{_format}");
        }
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}

/// <summary>
/// 命令执行结果类，封装命令执行后的状态、输出内容和错误信息。
/// </summary>
public class CommandResult
{
    /// <summary>命令是否执行成功</summary>
    public bool Success { get; set; }

    /// <summary>命令执行的标准输出内容</summary>
    public string Output { get; set; } = string.Empty;

    /// <summary>命令执行的错误信息</summary>
    public string Error { get; set; } = string.Empty;
}

/// <summary>
/// 颜色信息类，存储颜色的HEX、RGB、HSL格式
/// </summary>
public class ColorInfo
{
    /// <summary>HEX格式</summary>
    public string Hex { get; set; } = "";

    /// <summary>RGB格式</summary>
    public string Rgb { get; set; } = "";

    /// <summary>HSL格式</summary>
    public string Hsl { get; set; } = "";
}
