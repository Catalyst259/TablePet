using System.Diagnostics;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TablePet.App.Services;
using TablePet.Core;

namespace TablePet.App;

public partial class SnackJarWindow : Window
{
    private readonly SnackJarGame _game = new();
    private readonly string _savePath;
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private double _previous, _accumulator, _saveElapsed;
    private bool _paused, _confirmRestart, _closed, _saveFailed;

    public SnackJarWindow(string savePath, ImageSource cat)
    {
        InitializeComponent();
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        _savePath = savePath; Cat.Source = cat; Board.Game = _game;
        try
        {
            if (File.Exists(savePath) && !_game.Restore(JsonSerializer.Deserialize<SnackJarSave>(File.ReadAllText(savePath))))
                Status.Text = "旧进度无法读取，已准备新的一罐。";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            ErrorLogger.Write("零食罐进度读取失败。", e); Status.Text = "旧进度无法读取，已准备新的一罐。";
        }
        for (var i = 0; i < SnackJarGame.Radii.Count; i++)
        {
            var item = new StackPanel { ToolTip = SnackJarGame.Names[i] };
            item.Children.Add(new Image { Source = SnackJarVisual.SnackImage(i), Width = 31, Height = 31 });
            item.Children.Add(new TextBlock { Text = (i + 1).ToString(), FontSize = 10, Foreground = new SolidColorBrush(Color.FromRgb(156, 132, 144)), TextAlignment = TextAlignment.Center });
            Collection.Children.Add(item);
        }
        _game.Merged += Board.Burst;
        _timer.Tick += Tick;
        Activated += (_, _) => { UpdateView(); UpdateTimer(); };
        Deactivated += (_, _) => { UpdateTimer(); UpdateView(); Save(); };
        StateChanged += (_, _) => { UpdateTimer(); UpdateView(); };
        Loaded += (_, _) => { Board.Focus(); UpdateView(); UpdateTimer(); };
        Closed += (_, _) => { _closed = true; _timer.Stop(); _timer.Tick -= Tick; _game.Merged -= Board.Burst; Save(); };
    }
    private bool Running => !_closed && IsActive && WindowState != WindowState.Minimized && !_paused && !_confirmRestart && !_game.GameOver;
    private void UpdateTimer()
    {
        if (Running) { _clock.Restart(); _previous = 0; _accumulator = 0; _timer.Start(); }
        else { _timer.Stop(); _clock.Stop(); }
    }
    private void Tick(object? sender, EventArgs args)
    {
        var now = _clock.Elapsed.TotalSeconds;
        var elapsed = Math.Min(0.08, now - _previous); _previous = now;
        _accumulator += elapsed; _saveElapsed += elapsed;
        while (_accumulator >= SnackJarGame.StepSeconds)
        {
            _game.Step(); _accumulator -= SnackJarGame.StepSeconds;
        }
        Board.Advance(elapsed); UpdateView();
        if (_game.GameOver) { UpdateTimer(); Save(); }
        else if (_saveElapsed > 5) { Save(); _saveElapsed = 0; }
    }
    private void UpdateView()
    {
        Score.Text = _game.Score.ToString(); Best.Text = _game.Best.ToString();
        NextSnack.Source = SnackJarVisual.SnackImage(_game.Next); NextName.Text = SnackJarGame.Names[_game.Next];
        Board.Paused = !Running; Board.InvalidateVisual();
        PauseButton.Content = _paused ? "继续" : "暂停"; PauseButton.IsEnabled = !_game.GameOver && !_confirmRestart;
        Overlay.Visibility = !Running ? Visibility.Visible : Visibility.Collapsed;
        OverlayTitle.Text = _confirmRestart ? "打开新的一罐？" : _game.GameOver ? "这一罐，满满的甜" : "游戏暂停";
        OverlayText.Text = _confirmRestart ? "当前这一罐会清空，最好成绩会留下。\n按 Esc 可以接着玩。" :
            _game.GameOver ? $"这次收集了 {_game.Score} 分。\n准备好，再攒一罐吧。" : string.Empty;
        OverlayAction.Content = _confirmRestart ? "开始新的一罐" : _game.GameOver ? "再来一罐" : "继续玩";
    }
    private void Board_MouseMove(object sender, MouseEventArgs e)
    {
        Board.Aim = Math.Clamp(e.GetPosition(Board).X - 20, 0, SnackJarGame.Width); Board.InvalidateVisual();
    }
    private void Board_MouseDown(object sender, MouseButtonEventArgs e)
    {
        Board.Focus(); Board.Aim = e.GetPosition(Board).X - 20; DropSnack(); e.Handled = true;
    }
    private void DropSnack()
    {
        if (!Running) return;
        if (_game.Drop(Board.Aim)) Status.Text = _saveFailed ? "暂时无法保存，请保留窗口。" : "慢慢来，不限时间。";
        else if (_game.Cooldown <= 0) Status.Text = "这里有点挤，换个位置试试。";
        UpdateView();
    }
    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_confirmRestart) _confirmRestart = false; else _paused = !_paused;
        }
        else if (e.Key == Key.P) _paused = !_paused;
        else if (Board.IsKeyboardFocused && e.Key is Key.Left or Key.Right)
            Board.Aim = Math.Clamp(Board.Aim + (e.Key == Key.Left ? -12 : 12), 0, SnackJarGame.Width);
        else if (Board.IsKeyboardFocused && e.Key == Key.Space)
        {
            if (!e.IsRepeat) DropSnack(); e.Handled = true; return;
        }
        else return;
        e.Handled = true; UpdateView(); UpdateTimer();
    }
    private void Pause_Click(object sender, RoutedEventArgs e)
    {
        _paused = !_paused; UpdateView(); UpdateTimer(); Save(); Board.Focus();
    }
    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (_game.Pieces.Count == 0 || _game.GameOver) Restart();
        else { _confirmRestart = true; UpdateView(); UpdateTimer(); OverlayAction.Focus(); }
    }
    private void Overlay_Click(object sender, RoutedEventArgs e)
    {
        if (_confirmRestart || _game.GameOver) Restart();
        else { _paused = false; UpdateView(); UpdateTimer(); Board.Focus(); }
    }
    private void Restart()
    {
        _game.Restart(); Board.ClearEffects(); _paused = false; _confirmRestart = false;
        Status.Text = "新的一罐，从一颗甜甜开始。";
        UpdateView(); UpdateTimer(); Save(); Board.Focus();
    }
    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_savePath)!);
            File.WriteAllText(_savePath + ".tmp", JsonSerializer.Serialize(_game.Capture()));
            File.Move(_savePath + ".tmp", _savePath, true); _saveFailed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            ErrorLogger.Write("零食罐进度保存失败。", e); _saveFailed = true;
            Status.Text = "暂时无法保存，请保留窗口。";
        }
    }
}
