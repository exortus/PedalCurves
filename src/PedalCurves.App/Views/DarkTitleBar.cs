using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace PedalCurves.App.Views;

/// <summary>Asks Windows 10/11 to draw the standard title bar dark so it matches the app. Purely cosmetic:
/// every failure is swallowed, and High Contrast keeps the system colours.</summary>
internal static class DarkTitleBar
{
    private const int UseImmersiveDarkModeBefore20H1 = 19;
    private const int UseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll", PreserveSig = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void TryApply(Window window)
    {
        if (SystemParameters.HighContrast)
        {
            return;
        }

        try
        {
            IntPtr handle = new WindowInteropHelper(window).Handle;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            int on = 1;
            if (DwmSetWindowAttribute(handle, UseImmersiveDarkMode, ref on, sizeof(int)) != 0)
            {
                DwmSetWindowAttribute(handle, UseImmersiveDarkModeBefore20H1, ref on, sizeof(int));
            }
        }
        catch (DllNotFoundException)
        {
        }
        catch (EntryPointNotFoundException)
        {
        }
    }
}
