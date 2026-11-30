using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TablePet.App.Services;

namespace TablePet.App;
public partial class WorkPanelWindow : Window
{
    private readonly WorkTaskService _tasks;
    private readonly Action<RegisteredWork> _start;
    private readonly Action<RegisteredWork> _cancel;
    public WorkPanelWindow(WorkTaskService tasks, Action<RegisteredWork> start, Action<RegisteredWork>? cancel = null)
    { InitializeComponent(); _tasks = tasks; _start = start; _cancel = cancel ?? (task => tasks.SetState(task.Id, RegisteredWorkState.Cancelled)); _tasks.Changed += Refresh; Closed += (_, _) => _tasks.Changed -= Refresh; Refresh(); }
    private void Refresh()
    {
        Items.Items.Clear();
        var visibleTasks = _tasks.Tasks.Where(task => task.State is not (RegisteredWorkState.Expired or RegisteredWorkState.Completed)).ToArray();
        EmptyHint.Visibility = visibleTasks.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (var task in visibleTasks)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var state = task.State switch { RegisteredWorkState.Scheduled => $"{task.StartsAt:MM-dd HH:mm}", RegisteredWorkState.Ready => "等待开始", RegisteredWorkState.Active => "进行中", RegisteredWorkState.Expired => "已过期", RegisteredWorkState.Completed => "已完成", _ => "已取消" };
            var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0,0,10,0) };
            description.Children.Add(new TextBlock { Text = task.Name, FontWeight = FontWeights.SemiBold, FontSize = 15 });
            description.Children.Add(new TextBlock { Text = $"{state} · {task.DurationMs / 60000d:0.#} 分钟", Foreground = new SolidColorBrush(Color.FromRgb(141,116,128)), Margin = new Thickness(0,6,0,0) });
            row.Children.Add(description);
            var actions = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(actions, 1); row.Children.Add(actions);
            if (task.State == RegisteredWorkState.Ready)
            { var button = new Button { Content = "开始", Padding = new Thickness(12,7,12,7), IsEnabled = !_tasks.HasActiveTask, ToolTip = _tasks.HasActiveTask ? "请先结束或取消当前工作" : "开始工作" }; button.Click += (_, _) => _start(task); actions.Children.Add(button); }
            if (task.State is RegisteredWorkState.Ready or RegisteredWorkState.Scheduled or RegisteredWorkState.Active)
            { var button = new Button { Content = "取消", Margin = new Thickness(6,0,0,0), Padding = new Thickness(12,7,12,7) }; button.Click += (_, _) => _cancel(task); actions.Children.Add(button); }
            Items.Items.Add(new Border { Background = Brushes.White, BorderBrush = new SolidColorBrush(Color.FromRgb(238,223,229)), BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(12), Padding = new Thickness(14), Child = row });
        }
    }
    private void Add_Click(object sender, RoutedEventArgs e) => new WorkEditorWindow(_tasks) { Owner = this }.ShowDialog();
}
