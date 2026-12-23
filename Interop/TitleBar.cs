using System.Runtime.InteropServices;

namespace RegCompare.Interop;

/// <summary>
/// The dark title bar of Windows 10, which Avalonia leaves light. On Windows 11, it gives the title bar the
/// theme of the window by itself.
/// </summary>
internal static partial class TitleBar
{
    // The attribute was 19 up to version 1909. Windows ignores the one it does not know.
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1 = 19;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;

    // Same place, size, depth and activation: only the frame changes.
    private const uint SWP_NOSIZE_NOMOVE_NOZORDER_NOACTIVATE_FRAMECHANGED = 0x0037;
    private const uint RDW_INVALIDATE_ERASE_UPDATENOW_FRAME = 0x0505;
    private const uint WM_NCACTIVATE = 0x0086;

    [LibraryImport("dwmapi.dll")]
    private static partial int DwmSetWindowAttribute(nint window, int attribute, in int value, int size);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetWindowPos(nint window, nint after, int x, int y, int width, int height, uint flags);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RedrawWindow(nint window, nint rectangle, nint region, uint flags);

    [LibraryImport("user32.dll")]
    private static partial nint SendMessageW(nint window, uint message, nint wParam, nint lParam);

    [LibraryImport("user32.dll")]
    private static partial nint GetForegroundWindow();

    /// <summary>Whether the title bar is to be painted here.</summary>
    public static bool IsLeftToUs { get; } = !OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000);

    /// <summary>Make the title bar of a window dark or light, and have it drawn again at once.</summary>
    public static void Paint(nint window, bool dark)
    {
        var value = dark ? 1 : 0;
        DwmSetWindowAttribute(window, DWMWA_USE_IMMERSIVE_DARK_MODE_BEFORE_20H1, value, sizeof(int));
        DwmSetWindowAttribute(window, DWMWA_USE_IMMERSIVE_DARK_MODE, value, sizeof(int));

        // Enough for a window that has just opened. Later on, Windows reads the attribute again only when the
        // window becomes active: it is told that it is not, then that it is, unless another one really is.
        SetWindowPos(window, 0, 0, 0, 0, 0, SWP_NOSIZE_NOMOVE_NOZORDER_NOACTIVATE_FRAMECHANGED);
        SendMessageW(window, WM_NCACTIVATE, 0, 0);
        if (GetForegroundWindow() == window) SendMessageW(window, WM_NCACTIVATE, 1, 0);
        RedrawWindow(window, 0, 0, RDW_INVALIDATE_ERASE_UPDATENOW_FRAME);
    }
}
