using System.Globalization;
using Avalonia.Media;

namespace RegCompare.Services;

/// <summary>
/// The width a text takes in the values grids and the trees (Inter, at 12 px), in bold: changed rows are, and
/// must fit too. Of a text on several lines, the widest one counts. UI thread only.
/// </summary>
public static class TextWidth
{
    private const double FontSize = 12;

    /// <summary>How many texts, the widest by estimate, <see cref="Widest"/> measures exactly.</summary>
    private const int Candidates = 16;

    /// <summary>The advance of each character met so far, in pages of 256; 0 when not measured yet.</summary>
    private static readonly double[]?[] Advances = new double[256][];

    /// <summary>The font of the Fluent theme (its <c>ContentControlThemeFontFamily</c>), for what Inter lacks too.</summary>
    private static readonly Typeface Bold = new("fonts:Inter#Inter, $Default", FontStyle.Normal, FontWeight.Bold);

    private static FormattedText Shape(string text) => new(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Bold, FontSize, null);

    /// <summary>The exact width of <paramref name="text"/>.</summary>
    public static double Measure(string text) => text.Length == 0 ? 0 : Shape(text).Width;

    /// <summary>
    /// The width of the widest of <paramref name="texts"/>. Shaping thousands of texts takes a while,
    /// so each is first estimated from its characters' advances, and only the widest few estimates
    /// are measured exactly.
    /// </summary>
    public static double Widest(IEnumerable<string> texts)
    {
        var widest = new PriorityQueue<string, double>();
        foreach (var text in texts)
        {
            var estimate = Estimate(text);
            if (widest.Count < Candidates) widest.Enqueue(text, estimate);
            else if (widest.TryPeek(out _, out var smallest) && estimate > smallest) widest.EnqueueDequeue(text, estimate);
        }

        var max = 0d;
        while (widest.TryDequeue(out var text, out _)) max = Math.Max(max, Measure(text));
        return max;
    }

    /// <summary>The sum of the characters' advances of the longest line (kerning aside).</summary>
    public static double Estimate(string text)
    {
        var advances = Advances;
        double line = 0, max = 0;
        foreach (var c in text)
        {
            if (c is '\n' or '\r')
            {
                max = Math.Max(max, line);
                line = 0;
                continue;
            }
            ref var advance = ref (advances[c >> 8] ??= new double[256])[c & 0xFF];
            // With the white space at its end, or a space would have no width; and never 0, for a character that
            // has none not to be measured again.
            if (advance == 0) advance = Math.Max(double.Epsilon, Shape(c.ToString()).WidthIncludingTrailingWhitespace);
            line += advance;
        }
        return Math.Max(max, line);
    }
}
