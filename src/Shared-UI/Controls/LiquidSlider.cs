using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace SilentTyper.App.Controls;

/// <summary>
/// Keeps Avalonia's proven Slider input and accessibility behavior while drawing
/// a purpose-built track whose endpoint geometry always reserves the full thumb.
/// </summary>
public sealed class LiquidSlider : Slider
{
    private const double ReservedThumbDiameter = 20d;
    private const double VisibleThumbDiameter = 16d;
    private const double RailHeight = 4d;

    private static readonly IBrush FallbackRailBrush = new SolidColorBrush(Color.Parse("#FF3C3A35"));
    private static readonly IBrush FallbackFillBrush = new SolidColorBrush(Color.Parse("#FFFF5A3D"));
    private static readonly IBrush FallbackThumbBrush = new SolidColorBrush(Color.Parse("#FFF4F2EC"));
    private bool _isPointerDragging;

    public LiquidSlider()
    {
        MinHeight = 30;
        Height = 30;
        ClipToBounds = false;
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var width = Bounds.Width;
        var height = Bounds.Height;
        var sideInset = ReservedThumbDiameter / 2d;
        var usableWidth = Math.Max(0d, width - ReservedThumbDiameter);
        var centerY = height / 2d;
        var ratio = Maximum <= Minimum ? 0d : Math.Clamp((Value - Minimum) / (Maximum - Minimum), 0d, 1d);
        if (IsDirectionReversed) ratio = 1d - ratio;

        var thumbCenterX = sideInset + (usableWidth * ratio);
        var railRect = new Rect(sideInset, centerY - (RailHeight / 2d), usableWidth, RailHeight);
        var fillWidth = Math.Clamp(thumbCenterX - sideInset, 0d, usableWidth);
        var fillRect = new Rect(sideInset, railRect.Y, fillWidth, RailHeight);
        var railBrush = Background ?? FallbackRailBrush;
        var fillBrush = Foreground ?? FallbackFillBrush;
        var thumbBrush = BorderBrush ?? FallbackThumbBrush;
        var hoverBrush = WithOpacity(fillBrush, 0.18d);
        var disabledFillBrush = WithOpacity(fillBrush, 0.34d);
        var disabledThumbBrush = WithOpacity(thumbBrush, 0.45d);
        var thumbBorderPen = new Pen(railBrush, 1d);
        var focusPen = new Pen(fillBrush, 1d);

        context.DrawRectangle(railBrush, null, railRect, RailHeight / 2d, RailHeight / 2d);
        if (fillWidth > 0)
        {
            context.DrawRectangle(IsEffectivelyEnabled ? fillBrush : disabledFillBrush, null, fillRect, RailHeight / 2d, RailHeight / 2d);
        }

        if (IsEffectivelyEnabled && (IsPointerOver || IsKeyboardFocusWithin))
        {
            context.DrawEllipse(hoverBrush, null, new Point(thumbCenterX, centerY), 13, 13);
        }

        var thumbRadius = VisibleThumbDiameter / 2d;
        context.DrawEllipse(
            IsEffectivelyEnabled ? thumbBrush : disabledThumbBrush,
            thumbBorderPen,
            new Point(thumbCenterX, centerY),
            thumbRadius,
            thumbRadius);

        if (IsKeyboardFocusWithin)
        {
            context.DrawEllipse(null, focusPen, new Point(thumbCenterX, centerY), 11, 11);
        }
    }

    private static IBrush WithOpacity(IBrush brush, double opacity) => brush switch
    {
        ISolidColorBrush solid => new SolidColorBrush(solid.Color, opacity),
        _ => brush
    };

    protected override void OnPointerPressed(PointerPressedEventArgs eventArgs)
    {
        if (!IsEnabled || Orientation != Avalonia.Layout.Orientation.Horizontal ||
            eventArgs.GetCurrentPoint(this).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
        {
            base.OnPointerPressed(eventArgs);
            return;
        }

        Focus();
        _isPointerDragging = true;
        eventArgs.Pointer.Capture(this);
        UpdateValueFromPointer(eventArgs.GetPosition(this).X);
        eventArgs.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs eventArgs)
    {
        if (!_isPointerDragging)
        {
            base.OnPointerMoved(eventArgs);
            return;
        }

        if (!eventArgs.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            EndPointerDrag(eventArgs.Pointer);
            return;
        }

        UpdateValueFromPointer(eventArgs.GetPosition(this).X);
        eventArgs.Handled = true;
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs eventArgs)
    {
        if (!_isPointerDragging)
        {
            base.OnPointerReleased(eventArgs);
            return;
        }

        UpdateValueFromPointer(eventArgs.GetPosition(this).X);
        EndPointerDrag(eventArgs.Pointer);
        eventArgs.Handled = true;
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs eventArgs)
    {
        _isPointerDragging = false;
        base.OnPointerCaptureLost(eventArgs);
    }

    private void UpdateValueFromPointer(double pointerX)
    {
        var usableWidth = Math.Max(0d, Bounds.Width - ReservedThumbDiameter);
        if (usableWidth <= 0d || Maximum <= Minimum)
        {
            return;
        }

        var ratio = Math.Clamp((pointerX - (ReservedThumbDiameter / 2d)) / usableWidth, 0d, 1d);
        if (IsDirectionReversed) ratio = 1d - ratio;
        var nextValue = Minimum + ((Maximum - Minimum) * ratio);
        if (IsSnapToTickEnabled && TickFrequency > 0d)
        {
            nextValue = Minimum + (Math.Round((nextValue - Minimum) / TickFrequency, MidpointRounding.AwayFromZero) * TickFrequency);
        }

        SetCurrentValue(ValueProperty, Math.Clamp(nextValue, Minimum, Maximum));
    }

    private void EndPointerDrag(IPointer pointer)
    {
        _isPointerDragging = false;
        if (pointer.Captured == this) pointer.Capture(null);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty ||
            change.Property == MinimumProperty ||
            change.Property == MaximumProperty ||
            change.Property == IsEnabledProperty ||
            change.Property == BackgroundProperty ||
            change.Property == ForegroundProperty ||
            change.Property == BorderBrushProperty ||
            change.Property == IsPointerOverProperty ||
            change.Property == IsKeyboardFocusWithinProperty ||
            change.Property == IsDirectionReversedProperty)
        {
            InvalidateVisual();
        }
    }
}
