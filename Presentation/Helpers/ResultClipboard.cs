using Quanta.Domain.Search;

namespace Quanta.Presentation.Helpers;

internal static class ResultClipboard
{
    internal static bool TryCopy(SearchResult result, bool alternate, Action<string> write)
    {
        var value = alternate ? result.AlternateCopy ?? result.CopyValue : result.CopyValue;
        if (!result.CanExecute || string.IsNullOrEmpty(value)) return false;
        write(value);
        return true;
    }

    public static bool Copy(SearchResult result, bool alternate)
    {
        if (!TryCopy(result, alternate, System.Windows.Clipboard.SetText)) return false;
        ToastService.Instance.ShowSuccess(LocalizationService.Get("CopiedToClipboard"));
        return true;
    }
}
