using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;

namespace LampRemote.Ui;

/// <summary>A slider that reports a value when the user pauses or lets go, not for every step in between.</summary>
sealed class LightSlider : Slider
{
    readonly DispatcherTimer pause = new() { Interval = TimeSpan.FromMilliseconds(250) };
    Thumb? thumb;
    bool showing;

    public LightSlider()
    {
        SmallChange = 1;
        LargeChange = 10;
        IsMoveToPointEnabled = true;
        pause.Tick += (_, _) => Report();
    }

    /// <summary>The user chose a value.</summary>
    public event Action? Chosen;
    public int Number => (int)Math.Round(Value);

    /// <summary>Shows a value without reporting it. Ignored while the user is moving the slider.</summary>
    public void Show(int value)
    {
        if (pause.IsEnabled || thumb?.IsDragging == true) return;
        showing = true;
        Value = value;
        showing = false;
    }

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        if (showing || !IsLoaded) return;
        pause.Stop();
        pause.Start();
    }

    protected override void OnThumbDragCompleted(DragCompletedEventArgs e)
    {
        base.OnThumbDragCompleted(e);
        if (pause.IsEnabled) Report();
    }

    void Report()
    {
        pause.Stop();
        Chosen?.Invoke();
    }

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        Value += e.Delta > 0 ? 5 : -5;
        e.Handled = true;
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        thumb = (GetTemplateChild("PART_Track") as Track)?.Thumb;
    }

    /// <summary>Lets the user press anywhere on the bar and keep dragging from there.</summary>
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        if (thumb is not { IsMouseOver: false }) return;
        Focus();
        UpdateLayout();
        thumb.RaiseEvent(new MouseButtonEventArgs(e.MouseDevice, e.Timestamp, MouseButton.Left) { RoutedEvent = MouseLeftButtonDownEvent });
        e.Handled = true;
    }
}
