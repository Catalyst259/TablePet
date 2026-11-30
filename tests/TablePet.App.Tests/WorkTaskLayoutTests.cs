using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TablePet.App.Services;
using Xunit;

namespace TablePet.App.Tests;
public sealed class WorkTaskLayoutTests
{
    [Fact]
    public void ExpiredAndCompletedTasksAreHiddenAndDoNotSuppressEmptyListHint() => Sta.Run(() =>
    {
        using var data = new TestDirectory();
        var tasks = new WorkTaskService(data.FilePath("settings.json"));
        var expired = tasks.Add("过期工作", DateTimeOffset.Now, 60000);
        tasks.SetState(expired.Id, RegisteredWorkState.Expired);
        var completed = tasks.Add("完成的工作", DateTimeOffset.Now, 60000);
        tasks.SetState(completed.Id, RegisteredWorkState.Completed);
        var panel = new WorkPanelWindow(tasks, _ => { });
        try
        {
            var list = (ListBox)panel.FindName("Items");
            var empty = (TextBlock)panel.FindName("EmptyHint");
            Assert.Empty(list.Items);
            Assert.Equal(Visibility.Visible, empty.Visibility);
            tasks.Add("稍后的工作", DateTimeOffset.Now.AddHours(1), 60000);
            Assert.Single(list.Items.Cast<object>());
            Assert.Equal(Visibility.Collapsed, empty.Visibility);
            Assert.Contains(tasks.Tasks, task => task.Id == expired.Id);
        }
        finally { panel.Close(); }
    });

    [Fact]
    public void EditorKeepsDurationAndSaveInsideInitialClientArea() => Sta.Run(() =>
    {
        using var data = new TestDirectory();
        var editor = new WorkEditorWindow(new WorkTaskService(data.FilePath("settings.json")));
        try
        {
            var root = (FrameworkElement)editor.Content;
            root.Measure(new Size(374, 421));
            root.Arrange(new Rect(0, 0, 374, 421)); root.UpdateLayout();
            var duration = (TextBox)editor.FindName("Minutes");
            var save = Descendants(root).OfType<Button>().Single(b => Equals(b.Content, "保存"));
            foreach (var control in new FrameworkElement[] { duration, save })
            {
                var bounds = control.TransformToAncestor(root).TransformBounds(new Rect(control.RenderSize));
                Assert.True(control.ActualHeight >= 34);
                Assert.True(bounds.Bottom <= root.ActualHeight, $"{control}: {bounds} exceeds {root.ActualHeight}");
            }
            var scroll = Descendants(root).OfType<ScrollViewer>().First();
            Assert.True(scroll.ExtentHeight <= scroll.ViewportHeight + 1);
            var hours = (ComboBox)editor.FindName("StartHour");
            var minutes = (ComboBox)editor.FindName("StartMinute");
            Assert.False(hours.IsEditable); Assert.False(minutes.IsEditable);
            Assert.Equal(24, hours.Items.Count); Assert.Equal(60, minutes.Items.Count);
            var dateText = Descendants(root).OfType<DatePickerTextBox>().Single();
            Assert.Equal(TextAlignment.Center, dateText.TextAlignment);
            Assert.Equal(VerticalAlignment.Center, dateText.VerticalContentAlignment);
            SaveImage(root, "work-editor.png", 374, 421);
        }
        finally { editor.Close(); }
    });

    [Fact]
    public void ActiveTaskHasCancelAndOtherTaskCannotStartFromPanel() => Sta.Run(() =>
    {
        using var data = new TestDirectory();
        var tasks = new WorkTaskService(data.FilePath("settings.json"));
        var active = tasks.Add("正在写作", DateTimeOffset.Now, 60000);
        var queued = tasks.Add("稍后阅读", DateTimeOffset.Now, 60000);
        tasks.TryStart(active.Id);
        Guid? cancelled = null;
        var panel = new WorkPanelWindow(tasks, task => tasks.TryStart(task.Id), task =>
        { cancelled = task.Id; tasks.SetState(task.Id, RegisteredWorkState.Cancelled); });
        try
        {
            var root = (FrameworkElement)panel.Content;
            root.Measure(new Size(424, 481)); root.Arrange(new Rect(0, 0, 424, 481)); root.UpdateLayout();
            var start = Descendants(root).OfType<Button>().Single(b => Equals(b.Content, "开始"));
            Assert.False(start.IsEnabled);
            var rows = ((ListBox)panel.FindName("Items")).Items.Cast<Border>().ToArray();
            var activeRow = rows.Single(row => Descendants(row).OfType<TextBlock>().Any(text => text.Text == active.Name));
            var cancel = Descendants(activeRow).OfType<Button>().Single(b => Equals(b.Content, "取消"));
            SaveImage(root, "work-list-active.png", 424, 481);
            cancel.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Equal(active.Id, cancelled);
            Assert.False(tasks.HasActiveTask);
            root.UpdateLayout();
            start = Descendants(root).OfType<Button>().Single(b => Equals(b.Content, "开始"));
            Assert.True(start.IsEnabled);
        }
        finally { panel.Close(); }
    });

    [Fact]
    public void EditorSavesSelectedHourAndMinuteWithoutTextParsing() => Sta.Run(() =>
    {
        using var data = new TestDirectory();
        var tasks = new WorkTaskService(data.FilePath("settings.json"));
        var editor = new WorkEditorWindow(tasks);
        try
        {
            var root = (FrameworkElement)editor.Content;
            root.Measure(new Size(374,421)); root.Arrange(new Rect(0,0,374,421)); root.UpdateLayout();
            ((TextBox)editor.FindName("TaskName")).Text = "明晚阅读";
            ((CheckBox)editor.FindName("Immediately")).IsChecked = false;
            var date = DateTime.Today.AddDays(1);
            ((DatePicker)editor.FindName("StartDate")).SelectedDate = date;
            ((ComboBox)editor.FindName("StartHour")).SelectedIndex = 23;
            ((ComboBox)editor.FindName("StartMinute")).SelectedIndex = 59;
            var save = Descendants(root).OfType<Button>().Single(b => Equals(b.Content, "保存"));
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var task = Assert.Single(tasks.Tasks);
            Assert.Equal(date, task.StartsAt.Date);
            Assert.Equal(23, task.StartsAt.Hour);
            Assert.Equal(59, task.StartsAt.Minute);
            Assert.Equal(RegisteredWorkState.Scheduled, task.State);
        }
        finally { editor.Close(); }
    });

    [Fact]
    public void ListUsesRoundedPinkButtonsAndReadableCards() => Sta.Run(() =>
    {
        using var data = new TestDirectory();
        var tasks = new WorkTaskService(data.FilePath("settings.json"));
        tasks.Add("整理今天的笔记", DateTimeOffset.Now.AddHours(1), 25 * 60000);
        var panel = new WorkPanelWindow(tasks, _ => { });
        try
        {
            var root = (FrameworkElement)panel.Content;
            root.Measure(new Size(424, 481)); root.Arrange(new Rect(0, 0, 424, 481)); root.UpdateLayout();
            var add = Descendants(root).OfType<Button>().First(b => Equals(b.Content, "＋ 新增工作"));
            var surface = (Border)add.Template.FindName("Surface", add);
            Assert.Equal(10, surface.CornerRadius.TopLeft);
            Assert.Equal(Color.FromRgb(245, 223, 231), ((SolidColorBrush)surface.Background).Color);
            SaveImage(root, "work-list.png", 424, 481);
        }
        finally { panel.Close(); }
    });

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        { var child = VisualTreeHelper.GetChild(root, i); yield return child; foreach (var nested in Descendants(child)) yield return nested; }
    }
    private static void SaveImage(Visual visual, string name, int width, int height)
    {
        if (Environment.GetEnvironmentVariable("TABLEPET_WORK_FIX_EVIDENCE") is not { Length: > 0 } directory) return;
        Directory.CreateDirectory(directory);
        var background = new DrawingVisual();
        using (var context = background.RenderOpen()) context.DrawRectangle(new SolidColorBrush(Color.FromRgb(255,249,247)), null, new Rect(0,0,width,height));
        var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32); image.Render(background); image.Render(visual);
        var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(image));
        using var file = File.Create(Path.Combine(directory, name)); encoder.Save(file);
    }
}
