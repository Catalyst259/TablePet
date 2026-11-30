using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace TablePet.App.Tests;

public sealed class WorkReminderWindowTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ReminderContainsOnlyCorrectButtonsOutsideSpeechBubble(bool starting, bool longName) => Sta.Run(() =>
    {
        var name = longName ? string.Concat(Enumerable.Repeat("整理今天的课程笔记", 8)) : "整理今天的笔记";
        var window = starting ? WorkReminderWindow.ForStart(name, () => true, () => { }) : new WorkReminderWindow(() => { });
        try
        {
            var root = (FrameworkElement)window.Content;
            root.Measure(new Size(window.Width, double.PositiveInfinity));
            root.Arrange(new Rect(0,0,window.Width,root.DesiredSize.Height)); root.UpdateLayout();
            Assert.Equal(SizeToContent.Height, window.SizeToContent);
            Assert.Equal(WindowStyle.None, window.WindowStyle);
            Assert.InRange(root.ActualHeight, 36, 60);
            var primary = (Button)window.FindName("PrimaryButton");
            var secondary = (Button)window.FindName("SecondaryButton");
            Assert.Equal(starting ? "开始" : "结束工作", primary.Content);
            Assert.Equal(starting ? Visibility.Visible : Visibility.Collapsed, secondary.Visibility);
            foreach (var button in new[] { primary, secondary }.Where(button => button.Visibility == Visibility.Visible))
            {
                Assert.True(button.ActualHeight >= 36);
                var bounds = button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
                Assert.True(bounds.Top >= 0 && bounds.Bottom <= root.ActualHeight);
                Assert.True(bounds.Left >= 0 && bounds.Right <= root.ActualWidth);
                var surface = (Border)button.Template.FindName("Surface", button);
                Assert.Equal(10, surface.CornerRadius.TopLeft);
                Assert.Equal(Color.FromRgb(245,223,231), ((SolidColorBrush)surface.Background).Color);
            }
            Assert.Null(window.FindName("Message"));
            Assert.Equal(starting ? $"现在开始{name}吗？" : "时间到咯，休息一下吧", window.MessageText);
            SaveImage(root, starting ? longName ? "start-long.png" : "start.png" : "finish.png");
        }
        finally { window.Dismiss(); }
    });

    [Fact]
    public void StartAndCancelOnlyExecuteTheirOwnActionOnce() => Sta.Run(() =>
    {
        var starts = 0; var cancels = 0;
        var window = WorkReminderWindow.ForStart("阅读", () => { starts++; return true; }, () => cancels++);
        var cancel = (Button)window.FindName("SecondaryButton");
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(0, starts); Assert.Equal(1, cancels);
        window.Dismiss();
    });

    [Fact]
    public void FailedStartKeepsPromptAvailableForRetry() => Sta.Run(() =>
    {
        var attempts = 0;
        var window = WorkReminderWindow.ForStart("阅读", () => ++attempts == 2, () => { });
        var start = (Button)window.FindName("PrimaryButton");
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        start.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(2, attempts);
        window.Dismiss();
    });

    [Fact]
    public void FinishActionOnlyRunsAfterButtonAndCannotRunTwice() => Sta.Run(() =>
    {
        var finishes = 0;
        var window = new WorkReminderWindow(() => finishes++);
        Assert.Equal(0, finishes);
        var button = (Button)window.FindName("PrimaryButton");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(1, finishes);
        window.Dismiss();
    });

    private static void SaveImage(FrameworkElement root, string name)
    {
        if (Environment.GetEnvironmentVariable("TABLEPET_WORK_FIX_EVIDENCE") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        var image = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth), (int)Math.Ceiling(root.ActualHeight),96,96,PixelFormats.Pbgra32);
        image.Render(root);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(directory,name)); encoder.Save(file);
    }
}
