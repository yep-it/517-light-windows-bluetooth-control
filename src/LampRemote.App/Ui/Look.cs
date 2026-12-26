using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace LampRemote.Ui;

static class Look
{
    public static Brush Brush(string name) => (Brush)Application.Current.FindResource(name);

    public static Brush Mode(int mode) => Brush(mode switch { 0 => "Orange", 1 => "Blue", 2 => "Pink", _ => "Cycle" });
    public static Brush ModeInk(int mode) => mode is 0 or 2 ? Brush("Ink") : Brushes.White;

    public static Button Key(string label, Action press)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) => press();
        return button;
    }

    public static Button ModeKey(string label, int mode, Action press)
    {
        var button = Key(label, press);
        (button.Background, button.Foreground) = (Mode(mode), ModeInk(mode));
        return button;
    }

    /// <summary>White when chosen, grey when not.</summary>
    public static void Highlight(Button button, bool on) =>
        (button.Background, button.Foreground) = on ? (Brush("Light"), Brush("Ink")) : (Brush("Plain"), Brush("Light"));

    /// <summary>Not Click, which is not raised when a screen reader turns the switch.</summary>
    public static void OnSwitched(this CheckBox box, Action<bool> switched)
    {
        box.Checked += (_, _) => switched(true);
        box.Unchecked += (_, _) => switched(false);
    }

    public static void ShowIf(this UIElement element, bool visible) => element.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
}
