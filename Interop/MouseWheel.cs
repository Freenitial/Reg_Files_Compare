using System.Runtime.InteropServices;

namespace RegCompare.Interop;

/// <summary>The wheel of the mouse, as set in Windows.</summary>
internal static partial class MouseWheel
{
    private const uint SPI_GETWHEELSCROLLLINES = 0x0068;

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfoW(uint action, uint parameter, ref uint value, uint update);

    /// <summary>How many lines a notch scrolls: 3 unless changed, <see cref="uint.MaxValue"/> for a page at a time.</summary>
    public static uint LinesPerNotch
    {
        get
        {
            var lines = 3u;
            SystemParametersInfoW(SPI_GETWHEELSCROLLLINES, 0, ref lines, 0);
            return Math.Max(1, lines);
        }
    }
}
