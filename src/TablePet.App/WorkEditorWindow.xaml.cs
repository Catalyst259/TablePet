using System.Windows;
using TablePet.App.Services;

namespace TablePet.App;
public partial class WorkEditorWindow : Window
{
    private readonly WorkTaskService _tasks;
    public WorkEditorWindow(WorkTaskService tasks)
    {
        InitializeComponent(); _tasks = tasks;
        var suggested = DateTime.Now.AddMinutes(5);
        StartDate.SelectedDate = suggested.Date;
        StartHour.ItemsSource = Enumerable.Range(0, 24).Select(value => value.ToString("00")).ToArray();
        StartMinute.ItemsSource = Enumerable.Range(0, 60).Select(value => value.ToString("00")).ToArray();
        StartHour.SelectedIndex = suggested.Hour;
        StartMinute.SelectedIndex = suggested.Minute;
        Loaded += (_, _) => { MaxHeight = SystemParameters.WorkArea.Height; TaskName.Focus(); };
    }
    private void Immediately_Click(object sender, RoutedEventArgs e)
    { ScheduleFields.IsEnabled = Immediately.IsChecked != true; ScheduleFields.Opacity = ScheduleFields.IsEnabled ? 1 : .5; }
    private void Cancel_Click(object sender, RoutedEventArgs e) => Close();
    private void Save_Click(object sender, RoutedEventArgs e)
    {
        Error.Text = "";
        if (string.IsNullOrWhiteSpace(TaskName.Text)) { Error.Text = "给这项工作起个名字吧。"; return; }
        if (!int.TryParse(Minutes.Text, out var minutes) || minutes < 1 || minutes > 480)
        { Error.Text = "持续时间请填写 1–480 分钟。"; return; }
        var start = DateTimeOffset.Now;
        if (Immediately.IsChecked != true)
        {
            if (StartDate.SelectedDate is not { } day || StartHour.SelectedIndex < 0 || StartMinute.SelectedIndex < 0)
            { Error.Text = "请选择开始日期、小时和分钟。"; return; }
            start = new DateTimeOffset(day.Date.AddHours(StartHour.SelectedIndex).AddMinutes(StartMinute.SelectedIndex));
            if (start <= DateTimeOffset.Now) { Error.Text = "开始时间需要晚于现在。"; return; }
        }
        try { _tasks.Add(TaskName.Text, start, minutes * 60000); Close(); }
        catch (Exception error) { Error.Text = "保存失败：" + error.Message; }
    }
}
