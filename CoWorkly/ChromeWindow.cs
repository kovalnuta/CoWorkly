using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace CoWorkly;

public class ChromeWindow : Window
{
    protected void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
            ToggleMaximize();
        else if (e.LeftButton == MouseButtonState.Pressed)
            DragMove();
    }

    protected void Minimize_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    protected void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();
    protected void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void ToggleMaximize() =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        if (FindName("Root") is not Border frame) return;

        if (WindowState == WindowState.Maximized)
        {
            frame.CornerRadius = new CornerRadius(0);
            frame.Clip = null;
            frame.Effect = null;
        }
        else
        {
            frame.CornerRadius = new CornerRadius(12);
            frame.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, 10000, 10000), 12, 12);
            frame.Effect = new System.Windows.Media.Effects.DropShadowEffect
            {
                Color = (System.Windows.Media.Color)FindResource("ShadowColor"),
                BlurRadius = 42,
                ShadowDepth = 0,
                Opacity = 0.18
            };
        }
    }
}
