using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace GameServerBlocker.App.Services;

/// <summary>
/// WPF implementation of IClipboardService using Windows Clipboard API.
/// </summary>
public sealed class WpfClipboardService : IClipboardService
{
    public void SetText(string text)
    {
        for (int i = 0; i < 3; i++)
        {
            try
            {
                Clipboard.SetDataObject(text, true);
                return;
            }
            catch (COMException) when (i < 2)
            {
                Thread.Sleep(50);
            }
        }
    }
}
