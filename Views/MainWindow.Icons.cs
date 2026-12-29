using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using Quanta.Domain.Search;
using Image = System.Windows.Controls.Image;

namespace Quanta.Views;

public partial class MainWindow
{
    private readonly Dictionary<string, Task<BitmapSource?>> _iconCache = new(StringComparer.OrdinalIgnoreCase);

    private void AppIcon_Loaded(object sender, RoutedEventArgs e) => RefreshIcon((Image)sender);

    private void AppIcon_Changed(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (sender is Image { IsLoaded: true } image) RefreshIcon(image);
    }

    private async void RefreshIcon(Image image)
    {
        image.Source = null;
        if (image.DataContext is not SearchResult item) return;
        var path = item.Type == SearchResultType.Application ? item.Path :
            item.CommandConfig?.Type.Equals("program", StringComparison.OrdinalIgnoreCase) == true ? item.Path : null;
        if (string.IsNullOrEmpty(path) || !Path.IsPathRooted(path) || path.StartsWith(@"\\", StringComparison.Ordinal)) return;
        if (!_iconCache.TryGetValue(path, out var task))
        {
            if (_iconCache.Count >= 128) _iconCache.Clear();
            _iconCache[path] = task = Task.Run(() => LoadIcon(path));
        }
        var icon = await task;
        if (image.DataContext == item) image.Source = icon;
    }

    private static BitmapSource? LoadIcon(string path)
    {
        try
        {
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(path);
            if (icon == null) return null;
            var source = Imaging.CreateBitmapSourceFromHIcon(icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
            source.Freeze();
            return source;
        }
        catch (Exception) { return null; } // Keep the themed glyph for inaccessible shortcuts.
    }
}
