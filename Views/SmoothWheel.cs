using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using RegCompare.Interop;

namespace RegCompare.Views;

/// <summary>
/// The wheel scrolls smoothly, as in a browser, where Avalonia jumps by 50 px: each notch adds to the distance left,
/// which an animation covers, slower and slower, one step at each frame of the screen. With Shift, or with a wheel that
/// tilts, it goes sideways. A closed drop-down list does not take the wheel: having the focus, it would take another
/// value at each notch.
/// </summary>
internal sealed class SmoothWheel
{
    /// <summary>What is left shrinks by a factor of e in this time: a notch is 95 % done after three of them.</summary>
    private const double EaseMs = 35;

    /// <summary>The height of a line of the wheel (Windows says how many make a notch).</summary>
    private const double LineHeight = 30;

    private const double FrameMs = 1000.0 / 60;

    /// <summary>What moves, and whether it does so sideways; null at rest.</summary>
    private ScrollViewer? _page;
    private bool _sideways;

    /// <summary>The distance left, positive down and to the right.</summary>
    private double _left;

    /// <summary>How many steps the move has made, and when the last one was.</summary>
    private int _steps;
    private long _lastStep;

    /// <summary>Which move the frames asked for belong to: each stop ends the one under way.</summary>
    private int _move;

    private SmoothWheel(InputElement area)
    {
        area.AddHandler(InputElement.PointerWheelChangedEvent, OnWheel, RoutingStrategies.Tunnel);
        // A click or a key ends the move: nothing slides under the pointer meanwhile, nor away from what the key selects.
        // Shift and Ctrl are held with the wheel, and repeat.
        area.AddHandler(InputElement.PointerPressedEvent, (_, _) => Stop(), RoutingStrategies.Tunnel);
        area.AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key is not (Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl)) Stop();
        }, RoutingStrategies.Tunnel);
    }

    /// <summary>
    /// From now on, for all that scrolls in a window, its drop-down lists included; or in a menu that a button opens,
    /// whose wheel the window is told nothing of.
    /// </summary>
    public static void Attach(InputElement area) => _ = new SmoothWheel(area);

    private void OnWheel(object? sender, PointerWheelEventArgs e)
    {
        if (e.Source is not Visual source || e.Delta == default) return;
        var sideways = e.Delta.Y == 0 || e is { KeyModifiers: KeyModifiers.Shift, Delta.X: 0 };
        // Windows counts the notches up and to the left.
        var notches = -(e.Delta.Y == 0 ? e.Delta.X : e.Delta.Y);

        // The innermost that can go that way; the one that moves keeps the wheel at its end, not to set off what is around.
        var page = source.GetSelfAndVisualAncestors().OfType<ScrollViewer>()
            .FirstOrDefault(page => page == _page && sideways == _sideways || CanMove(page, sideways, notches > 0));
        if (page is null)
        {
            e.Handled = source.FindAncestorOfType<ComboBox>(includeSelf: true) is { IsDropDownOpen: false };
            return;
        }

        e.Handled = true;
        var distance = notches * Math.Min(MouseWheel.LinesPerNotch * LineHeight, sideways ? page.Viewport.Width : page.Viewport.Height);
        // Another page, or the other way: what is left of the last move is dropped. And a touchpad, which counts in
        // small parts of a notch, is smooth already.
        var isWhole = notches == Math.Truncate(notches);
        if (page != _page || sideways != _sideways || Math.Sign(distance) != Math.Sign(_left) || !isWhole) Stop();
        if (!isWhole)
        {
            MoveTo(page, sideways, At(page, sideways) + distance);
            return;
        }

        var isMoving = _page is not null;
        (_page, _sideways, _left) = (page, sideways, _left + distance);
        // Without a frame for a second (the window was hidden), the animation starts again.
        if (isMoving && Stopwatch.GetElapsedTime(_lastStep).TotalSeconds < 1) return;
        _steps = 0;
        // The first step at once: the page answers the wheel, then goes on with the screen.
        Step(++_move);
    }

    private void Stop()
    {
        // Nor is a page kept in memory once its column is closed.
        (_page, _left) = (null, 0);
        _move++;
    }

    private void Step(int move)
    {
        if (move != _move || _page is not { } page) return;
        // Gone meanwhile, with its column or its list.
        if (!page.IsEffectivelyVisible || TopLevel.GetTopLevel(page) is not { } window)
        {
            Stop();
            return;
        }

        // The first frames come at once, while the clock of the screen wakes up: the same one still, under 2 ms. That
        // takes some 25 ms, which the second step does not catch up with: each move would start with a jump.
        var elapsed = _steps == 0 ? FrameMs : Stopwatch.GetElapsedTime(_lastStep).TotalMilliseconds;
        if (_steps == 1 && elapsed > FrameMs) elapsed = FrameMs;
        if (elapsed >= 2)
        {
            (_steps, _lastStep) = (_steps + 1, Stopwatch.GetTimestamp());
            if (!Advance(page, elapsed, 1 / window.RenderScaling))
            {
                Stop();
                return;
            }
        }
        window.RequestAnimationFrame(_ => Step(move));
    }

    /// <summary>Cover what this time does of the distance left; false once it is all covered, or at the end of the page.</summary>
    private bool Advance(ScrollViewer page, double elapsed, double pixel)
    {
        // By whole pixels of the screen, for the text to stay sharp, and by one at least, for the move to end.
        var part = _left * (1 - Math.Exp(-elapsed / EaseMs));
        if (Math.Abs(part) < pixel) part = Math.CopySign(pixel, _left);
        // From where the page is now, not from where the last step left it: Avalonia shifts a list to keep in place what
        // it shows when the rows above it change, and that does not cut the move.
        var from = At(page, _sideways);
        MoveTo(page, _sideways, Math.Round((from + part) / pixel) * pixel);
        var moved = At(page, _sideways) - from;
        _left -= moved;
        return moved != 0 && Math.Abs(_left) >= pixel;
    }

    private static double At(ScrollViewer page, bool sideways) => sideways ? page.Offset.X : page.Offset.Y;

    private static double End(ScrollViewer page, bool sideways) => sideways ? page.ScrollBarMaximum.X : page.ScrollBarMaximum.Y;

    private static void MoveTo(ScrollViewer page, bool sideways, double place)
    {
        place = Math.Clamp(place, 0, End(page, sideways));
        page.Offset = sideways ? page.Offset.WithX(place) : page.Offset.WithY(place);
    }

    private static bool CanMove(ScrollViewer page, bool sideways, bool forward) =>
        (sideways ? page.HorizontalScrollBarVisibility : page.VerticalScrollBarVisibility) != ScrollBarVisibility.Disabled
        && (forward ? At(page, sideways) < End(page, sideways) - 0.5 : At(page, sideways) > 0.5);
}
