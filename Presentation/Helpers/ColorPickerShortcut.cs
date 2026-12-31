using System.Windows.Input;
using Quanta.Models;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;

namespace Quanta.Helpers;

/// <summary>设置录入和取色窗口使用同一套键位规则，不注册系统热键。</summary>
internal readonly record struct ColorPickerShortcut(Key MainKey, ModifierKeys Modifiers)
{
    internal static (ColorPickerShortcut Hex, ColorPickerShortcut Rgb) Read(AppSettings settings)
    {
        var hex = Parse(settings.ColorHexShortcut) ?? new ColorPickerShortcut(Key.D1, ModifierKeys.Control);
        var rgb = Parse(settings.ColorRgbShortcut) ?? new ColorPickerShortcut(Key.D2, ModifierKeys.Control);
        // 外部编辑的配置也必须保留两种可用的快捷键。
        if (hex == rgb)
            rgb = new ColorPickerShortcut(hex.MainKey == Key.D2 ? Key.D1 : Key.D2, ModifierKeys.Control);
        return (hex, rgb);
    }

    internal static ColorPickerShortcut? FromEvent(KeyEventArgs e) =>
        Create(e.Key == Key.System ? e.SystemKey : e.Key, e.KeyboardDevice.Modifiers);

    internal static ColorPickerShortcut? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        int separator = text.LastIndexOf('+');
        try
        {
            var modifiers = separator < 0 ? ModifierKeys.None :
                (ModifierKeys)new ModifierKeysConverter().ConvertFromInvariantString(text[..separator])!;
            var key = (Key)new KeyConverter().ConvertFromInvariantString(text[(separator + 1)..])!;
            return Create(key, modifiers);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or NotSupportedException or OverflowException)
        {
            return null;
        }
    }

    private static ColorPickerShortcut? Create(Key key, ModifierKeys modifiers)
    {
        if (key is Key.None or Key.System or Key.ImeProcessed or Key.DeadCharProcessed or Key.Escape
            or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin) return null;
        if (modifiers == ModifierKeys.None && key is not (>= Key.F1 and <= Key.F24)) return null;
        if (key == Key.F4 && modifiers == ModifierKeys.Alt) return null;
        if (key is >= Key.NumPad0 and <= Key.NumPad9)
            key = Key.D0 + (key - Key.NumPad0);
        return new ColorPickerShortcut(key, modifiers);
    }

    public override string ToString()
    {
        var key = new KeyConverter().ConvertToInvariantString(MainKey);
        if (Modifiers == ModifierKeys.None) return key!;
        var modifiers = new ModifierKeysConverter().ConvertToInvariantString(Modifiers);
        return $"{modifiers}+{key}";
    }
}
