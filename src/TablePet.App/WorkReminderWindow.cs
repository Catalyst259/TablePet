using System.Windows;
using System.Windows.Media;

namespace TablePet.App;

public partial class WorkReminderWindow : Window
{
    private readonly Func<bool> _primary;
    private readonly Action? _secondary;
    private bool _dismissed;
    public string MessageText { get; }

    public WorkReminderWindow(Action finish)
        : this("时间到咯，休息一下吧", "结束工作", () => { finish(); return true; }, null) { }

    public static WorkReminderWindow ForStart(string taskName, Func<bool> start, Action cancel) =>
        new($"现在开始{taskName}吗？", "开始", start, cancel);

    private WorkReminderWindow(string message, string primaryLabel, Func<bool> primary, Action? secondary)
    {
        InitializeComponent();
        _primary = primary;
        _secondary = secondary;
        MessageText = message;
        PrimaryButton.Content = primaryLabel;
        SecondaryButton.Visibility = secondary is null ? Visibility.Collapsed : Visibility.Visible;
        Closing += (_, e) => { if (!_dismissed) e.Cancel = true; };
        Loaded += (_, _) => SyncBounds();
        SizeChanged += (_, _) => SyncBounds();
    }

    private void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (!_dismissed && _primary()) Dismiss();
    }

    private void Secondary_Click(object sender, RoutedEventArgs e)
    {
        if (_dismissed || _secondary is null) return;
        _secondary();
        Dismiss();
    }

    public void Dismiss()
    {
        if (_dismissed) return;
        _dismissed = true;
        Close();
    }

    public void SyncBounds()
    {
        if (_dismissed || !IsLoaded || Owner is not { IsVisible: true } pet) return;
        var center = pet.PointToScreen(new Point(pet.ActualWidth / 2, pet.ActualHeight / 2));
        var screen = System.Windows.Forms.Screen.FromPoint(new System.Drawing.Point((int)center.X, (int)center.Y));
        var fromDevice = PresentationSource.FromVisual(this)?.CompositionTarget?.TransformFromDevice ?? Matrix.Identity;
        var area = new MatrixTransform(fromDevice).TransformBounds(new Rect(screen.WorkingArea.X, screen.WorkingArea.Y,
            screen.WorkingArea.Width, screen.WorkingArea.Height));
        var bottom = fromDevice.Transform(pet.PointToScreen(new Point(pet.ActualWidth / 2, pet.ActualHeight)));
        var overflow = Math.Max(0, bottom.Y + 4 + ActualHeight - area.Bottom);
        if (overflow > 0)
        {
            pet.Top -= overflow;
            bottom = fromDevice.Transform(pet.PointToScreen(new Point(pet.ActualWidth / 2, pet.ActualHeight)));
        }
        Left = Math.Clamp(bottom.X - ActualWidth / 2, area.Left, Math.Max(area.Left, area.Right - ActualWidth));
        Top = bottom.Y + 4;
    }
}
