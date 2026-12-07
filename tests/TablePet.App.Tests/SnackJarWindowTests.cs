using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TablePet.Core;
using Xunit;

namespace TablePet.App.Tests;

public sealed class SnackJarWindowTests
{
    [Fact]
    public void ClosingAndReopeningPreservesBoardScoreAndPreview() => Sta.Run(() =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "TablePet-SnackJar-" + Guid.NewGuid());
        var path = Path.Combine(folder, "snack-jar.json");
        try
        {
            var first = new SnackJarWindow(path, new DrawingImage());
            var game = ((SnackJarVisual)first.FindName("Board")).Game!;
            Assert.True(game.Restore(new(1, 27, 50, 2, 3, false, 0, 0, [new(4, 200, 438)])));
            first.Show(); first.Close();
            var second = new SnackJarWindow(path, new DrawingImage());
            try
            {
                var restored = ((SnackJarVisual)second.FindName("Board")).Game!;
                Assert.Equal(27, restored.Score); Assert.Equal(50, restored.Best);
                Assert.Equal(2, restored.Current); Assert.Equal(3, restored.Next);
                Assert.Single(restored.Pieces); Assert.Equal(4, restored.Pieces[0].Level);
                second.Show();
                var restart = Descendants(second).OfType<Button>().Single(b => Equals(b.Content, "新的一罐"));
                restart.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Single(restored.Pieces);
                ((Button)second.FindName("OverlayAction")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                Assert.Empty(restored.Pieces); Assert.Equal(0, restored.Score); Assert.Equal(50, restored.Best);
            }
            finally { second.Close(); }
        }
        finally { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    });

    [Theory]
    [InlineData(520, 810)]
    [InlineData(390, 620)]
    public void BoardFitsAtDefaultAndSmallWindowSizes(int width, int height) => Sta.Run(() =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "TablePet-SnackJar-" + Guid.NewGuid());
        var path = Path.Combine(folder, "snack-jar.json");
        var cat = new BitmapImage(new Uri(Path.Combine(AppContext.BaseDirectory, "Assets", "strawberry-cat", "fallback.png")));
        var window = new SnackJarWindow(path, cat) { Width = width, Height = height, ShowActivated = false, ShowInTaskbar = false };
        try
        {
            window.Show(); window.UpdateLayout();
            var board = (SnackJarVisual)window.FindName("Board");
            var top = board.TranslatePoint(new Point(), window);
            var bottom = board.TranslatePoint(new Point(440, 510), window);
            Assert.True(top.Y >= 0 && bottom.Y < window.ActualHeight);
            Assert.True(top.X >= 0 && bottom.X <= window.ActualWidth);
            Assert.True(bottom.Y - top.Y > 180);

        }
        finally { window.Close(); if (Directory.Exists(folder)) Directory.Delete(folder, true); }
    });

    [Fact]
    public void MalformedSaveDoesNotPreventOpeningGame() => Sta.Run(() =>
    {
        var folder = Path.Combine(Path.GetTempPath(), "TablePet-SnackJar-" + Guid.NewGuid()); Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "snack-jar.json"); File.WriteAllText(path, "{broken");
        var window = new SnackJarWindow(path, new DrawingImage());
        try
        {
            Assert.Empty(((SnackJarVisual)window.FindName("Board")).Game!.Pieces);
            Assert.Contains("旧进度", ((TextBlock)window.FindName("Status")).Text);
        }
        finally { window.Close(); Directory.Delete(folder, true); }
    });
    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i); yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
