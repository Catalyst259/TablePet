using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TablePet.App.Services;
using TablePet.Core;

namespace TablePet.App;

public partial class SettingsWindow : Window
{
    private readonly SettingsService _service;
    private bool _loading = true;
    private bool _applying;
    private bool _closed;
    private readonly Action? _openCompanion;
    private readonly Action? _toggleAutomaticPause;
    public SettingsWindow(SettingsService service, ImageSource preview, Action? openCompanion = null,
        Action? toggleAutomaticPause = null, bool automaticPaused = false)
    {
        InitializeComponent(); _service = service; _openCompanion = openCompanion; Preview.Source = preview;
        _toggleAutomaticPause = toggleAutomaticPause;
        PauseAutomatic.IsEnabled = toggleAutomaticPause is not null;
        UpdateAutomaticPause(automaticPaused);
        OpenCompanionButton.IsEnabled = openCompanion is not null;
        LoadFields();
        _service.SaveFailed += OnSaveFailed;
        _service.Changed += OnSettingsChanged;
        Loaded += (_, _) =>
        {
            var area = SystemParameters.WorkArea;
            MinWidth = Math.Min(460, area.Width); MinHeight = Math.Min(480, area.Height);
            Width = Math.Min(Width, area.Width); Height = Math.Min(Height, area.Height);
            Left = Math.Clamp(Left, area.Left, Math.Max(area.Left, area.Right - Width));
            Top = Math.Clamp(Top, area.Top, Math.Max(area.Top, area.Bottom - Height));
        };
        Closed += (_, _) =>
        {
            _closed = true;
            _service.SaveFailed -= OnSaveFailed;
            _service.Changed -= OnSettingsChanged;
        };
    }
    private void LoadFields()
    {
        _loading = true;
        var s = _service.Current;
        PetSize.Value = s.PetHeightDip; SizeLabel.Text = SizeText(s.PetHeightDip);
        AlwaysTop.IsChecked = s.Topmost; PassThrough.IsChecked = s.ClickThrough;
        Startup.IsChecked = s.StartWithWindows;
        RecordCompanionship.IsChecked = s.CompanionshipEnabled;
        CompanionText.IsChecked = s.CompanionTextEnabled;
        UpdateSections();
        _loading = false;
    }
    private void OnSettingsChanged(PetSettings settings)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => OnSettingsChanged(_service.Current)));
            return;
        }
        if (_closed || _applying || _loading) return;
        _loading = true;
        try
        {
            RecordCompanionship.IsChecked = settings.CompanionshipEnabled;
            CompanionText.IsChecked = settings.CompanionTextEnabled;
            UpdateSections();
        }
        finally { _loading = false; }
    }
    private static string SizeText(double height) => $"{height / 240:0%}";
    private bool Apply()
    {
        if (_loading) return true;
        try
        {
            var old = _service.Current;
            var updated = old with
            {
                PetHeightDip = PetSize.Value, Topmost = AlwaysTop.IsChecked == true,
                ClickThrough = PassThrough.IsChecked == true, StartWithWindows = Startup.IsChecked == true,
                CompanionshipEnabled = RecordCompanionship.IsChecked == true,
                CompanionTextEnabled = CompanionText.IsChecked == true
            };
            updated.EnsureValid();
            if (updated.StartWithWindows != old.StartWithWindows) PlatformService.SetStartup(updated.StartWithWindows);
            _applying = true;
            try { _service.Update(updated); }
            finally { _applying = false; }
            SizeLabel.Text = SizeText(updated.PetHeightDip);
            UpdateSections();
            Feedback.Text = "已应用 · 设置会自动保存。";
            Feedback.Foreground = new SolidColorBrush(Color.FromRgb(104, 124, 100));
            return true;
        }
        catch (Exception error)
        {
            Feedback.Text = error.Message;
            Feedback.Foreground = Brushes.IndianRed;
            return false;
        }
    }
    private void OnSaveFailed(string message) => Dispatcher.BeginInvoke(new Action(() =>
    { Feedback.Text = message; Feedback.Foreground = Brushes.IndianRed; }));
    private void Option_Changed(object sender, RoutedEventArgs e)
    {
        UpdateSections();
        Apply();
    }
    private void Companion_Click(object sender, RoutedEventArgs e) => _openCompanion?.Invoke();
    public void UpdateAutomaticPause(bool paused) => PauseAutomatic.IsChecked = paused;
    private void PauseAutomatic_Click(object sender, RoutedEventArgs e) => _toggleAutomaticPause?.Invoke();
    private void UpdateSections()
    {
        CompanionText.IsEnabled = RecordCompanionship.IsChecked == true;
        TextPreferenceHint.Text = RecordCompanionship.IsChecked == true
            ? "关闭后仍可成长，工作和休息提醒照常显示。"
            : "开启成长记录后可显示短句，基础工作和休息提醒不受影响。";
    }
    private void Size_Changed(object sender, RoutedPropertyChangedEventArgs<double> e) => Apply();
    private void Done_Click(object sender, RoutedEventArgs e) { if (Apply()) Close(); }
    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_service.Current.StartWithWindows) PlatformService.SetStartup(false);
            _service.Update(new PetSettings { Position = _service.Current.Position }, saveImmediately: true);
            LoadFields(); Feedback.Text = "已恢复默认设置。";
        }
        catch (Exception error) { Feedback.Text = error.Message; }
    }
}
