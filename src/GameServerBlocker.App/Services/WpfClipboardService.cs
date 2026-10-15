using System.Windows;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IClipboardService using Windows Clipboard API.
/// </summary>
public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        Clipboard.SetDataObject(text, true);
    }
}
