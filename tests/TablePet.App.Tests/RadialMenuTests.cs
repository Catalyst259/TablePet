using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace TablePet.App.Tests;

public sealed class RadialMenuTests
{
    [Theory]
    [InlineData(96)]
    [InlineData(144)]
    [InlineData(192)]
    public void EachSectorHasItsOwnHitTargetAndClosesBeforeInvokingAction(int dpi) => Sta.Run(() =>
    {
        var calls = new List<string>();
        var preview = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "strawberry-cat", "fallback.png")));
        var dial = new RadialMenuView(preview, () => calls.Add("close"),
            () => calls.Add("work"), () => calls.Add("companion"), () => calls.Add("settings"),
            () => calls.Add("snackJar"), () => calls.Add("quit"));
        var host = new Window { Content = dial, ShowActivated = false, ShowInTaskbar = false,
            WindowStyle = WindowStyle.None, SizeToContent = SizeToContent.WidthAndHeight };
        host.Show();
        try
        {
            dial.Measure(new Size(352, 352));
            dial.Arrange(new Rect(0, 0, 352, 352));
            dial.UpdateLayout();
            if (Environment.GetEnvironmentVariable("TABLEPET_MENU_RENDER_DIR") is { Length: > 0 } folder)
            {
                Directory.CreateDirectory(folder);
                var bitmap = new RenderTargetBitmap(352 * dpi / 96, 352 * dpi / 96, dpi, dpi, PixelFormats.Pbgra32);
                bitmap.Render(dial);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bitmap));
                using var output = File.Create(Path.Combine(folder, $"radial-menu-{dpi}dpi.png"));
                encoder.Save(output);
            }
            var buttons = ((Canvas)dial.FindName("Sectors")).Children.OfType<Button>().ToArray();
            string[] labels = ["工作清单", "我们的日常", "设置", "零食罐", "退出"];
            string[] actions = ["work", "companion", "settings", "snackJar", "quit"];
            Assert.Equal(labels, buttons.Select(AutomationProperties.GetName));
            for (var index = 0; index < buttons.Length; index++)
            {
                var angle = (-90 + index * 72) * Math.PI / 180;
                foreach (var radius in new[] { 70, 112, 150 })
                {
                    var point = new Point(176 + radius * Math.Cos(angle), 176 + radius * Math.Sin(angle));
                    var hit = (DependencyObject)dial.InputHitTest(point);
                    while (hit is not null && hit is not Button) hit = VisualTreeHelper.GetParent(hit);
                    Assert.Same(buttons[index], hit);
                }
                buttons[index].RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Equal(new[] { "close", actions[index] }, calls);
                calls.Clear();
            }
            Assert.Null(dial.InputHitTest(new Point(1, 1)));
            dial.CloseButton.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(new[] { "close" }, calls);
        }
        finally { host.Close(); }
    });
}
