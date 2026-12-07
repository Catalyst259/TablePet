using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace TablePet.App;

public partial class RadialMenuView : UserControl
{
    private readonly Action _close;
    private readonly List<Button> _buttons = [];

    public RadialMenuView(ImageSource preview, Action close, Action work, Action companion,
        Action settings, Action snackJar, Action quit)
    {
        InitializeComponent();
        Preview.Source = preview;
        _close = close;
        // Clockwise from the top. Keep the exit action away from the settings action.
        AddSector("工作清单", "\uE8A5", 0, work);
        AddSector("我们的日常", "\uEB51", 1, companion);
        AddSector("设置", "\uE713", 2, settings);
        AddSector("零食罐", "\uE7F4", 3, snackJar);
        AddSector("退出", "\uE7E8", 4, quit);
        _buttons.Add(CloseButton);
    }

    private void AddSector(string label, string icon, int index, Action action)
    {
        var angle = -90 + index * 72;
        var geometry = SectorGeometry(angle - 36, angle + 36);
        var content = new Canvas { Width = 352, Height = 352, IsHitTestVisible = false };
        var stack = new StackPanel { Width = 100 };
        stack.Children.Add(new TextBlock
        {
            Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 23,
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 9)
        });
        stack.Children.Add(new TextBlock
        {
            Text = label, FontSize = 13, FontWeight = FontWeights.Medium,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var position = Polar(112, angle);
        Canvas.SetLeft(stack, position.X - 50);
        Canvas.SetTop(stack, position.Y - 26);
        content.Children.Add(stack);
        var button = new Button
        {
            Width = 352, Height = 352, Tag = geometry, Clip = geometry,
            Content = content, Style = (Style)Resources["SectorButton"]
        };
        AutomationProperties.SetName(button, label);
        button.Click += (_, _) => { _close(); action(); };
        Sectors.Children.Add(button);
        var inner = Polar(57, angle - 36);
        var outer = Polar(158, angle - 36);
        Dividers.Children.Add(new System.Windows.Shapes.Line
        {
            X1 = inner.X, Y1 = inner.Y, X2 = outer.X, Y2 = outer.Y,
            Stroke = new SolidColorBrush(Color.FromRgb(183, 125, 150)), StrokeThickness = 2.5
        });
        _buttons.Add(button);
    }

    private static Point Polar(double radius, double angle)
    {
        var radians = angle * Math.PI / 180;
        return new Point(176 + radius * Math.Cos(radians), 176 + radius * Math.Sin(radians));
    }

    private static Geometry SectorGeometry(double start, double end)
    {
        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(Polar(57, start), true, true);
            context.LineTo(Polar(158, start), true, false);
            context.ArcTo(Polar(158, end), new Size(158, 158), 0, false, SweepDirection.Clockwise, true, false);
            context.LineTo(Polar(57, end), true, false);
            context.ArcTo(Polar(57, start), new Size(57, 57), 0, false, SweepDirection.Counterclockwise, true, false);
        }
        geometry.Freeze();
        return geometry;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => _close();

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape) { _close(); e.Handled = true; return; }
        if (e.Key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return;
        var index = _buttons.FindIndex(button => button.IsKeyboardFocused);
        var step = e.Key is Key.Left or Key.Up ? -1 : 1;
        _buttons[(index + step + _buttons.Count) % _buttons.Count].Focus();
        e.Handled = true;
    }
}
