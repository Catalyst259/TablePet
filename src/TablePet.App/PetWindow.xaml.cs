using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TablePet.App.Services;
using TablePet.Core;

namespace TablePet.App;

public partial class PetWindow : Window
{
    private readonly SettingsService _settings;
    private readonly AssetCatalog _assets;
    private readonly BehaviorController _behavior;
    private readonly IdleBreathingPresentation _idleBreathing;
    private readonly InteractionService _interaction;
    private readonly PlatformService _platform;
    private readonly DispatcherTimer _timer;
    private TrayService? _tray;
    private SettingsWindow? _settingsWindow;
    private CompanionWindow? _companionWindow;
    private SnackJarWindow? _snackJarWindow;
    private CompanionSession? _companion;
    private readonly bool _companionUpgrade;
    private readonly List<BehaviorFact> _initialFacts = [];
    private SleepIndicatorWindow? _sleepIndicator;
    private SpeechBubbleWindow? _speechBubble;
    private FireflyWindow? _firefly;
    private WorkTaskService? _workTasks;
    private WorkPanelWindow? _workPanel;
    private WorkReminderWindow? _workReminder;
    private WorkReminderWindow? _workStartReminder;
    private Guid? _promptTaskId;
    private Guid? _activeTaskId;
    private bool _ready, _closing, _hidden, _systemPaused, _autoPaused, _pointerHeld, _menuOpen;
    private bool _renderingSubscribed;
    private TimeSpan? _lastRenderingTime;
    private Point _downPhysical;
    private Point _lastPointer;
    private Rect _downBounds;
    private string _frame = "";
    private PetSettings _applied;

    public PetWindow(SettingsService settings, AssetCatalog assets, string? companionStatePath = null)
    {
        InitializeComponent();
        _settings = settings; _assets = assets; _applied = settings.Current;
        var clock = new StopwatchClock();
        _idleBreathing = new IdleBreathingPresentation(clock);
        _behavior = new BehaviorController(clock, assets.Clips, settings.Current, idleActions: assets.IdleActions,
            factSink: _initialFacts.Add, externalSpeechEnabled: true);
        _behavior.FactOccurred -= _initialFacts.Add;
        _behavior.StateChanged += state => ErrorLogger.Write($"状态：{state}");
        _companion = new CompanionSession(clock, _behavior, settings.Current, CompanionContext, companionStatePath);
        _companionUpgrade = File.Exists(settings.SettingsPath) && _companion.State.RecordingStartedAtUtc is null;
        _companion.PresentationChanged += UpdateRenderingSubscription;
        _interaction = new InteractionService(clock, settings.Current,
            SystemParameters.MinimumHorizontalDragDistance, SystemParameters.MinimumVerticalDragDistance,
            System.Windows.Forms.SystemInformation.DoubleClickTime,
            System.Windows.Forms.SystemInformation.DoubleClickSize.Width,
            System.Windows.Forms.SystemInformation.DoubleClickSize.Height);
        _platform = new PlatformService(this);
        _timer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(30) };
        _timer.Tick += (_, _) => Tick();
        Height = settings.Current.PetHeightDip; Width = Height * assets.CanvasWidth / assets.CanvasHeight;
        Topmost = settings.Current.Topmost;
        _assets.CacheForSize(Height, 1);
        _behavior.Player.FrameChanged += f => Render(f.File);
        Render(_behavior.Player.CurrentFrame!.File);
        SourceInitialized += (_, _) => _platform.Attach();
        Loaded += (_, _) => InitializeDesktop();
        MouseLeftButtonDown += OnPointerDown;
        MouseMove += OnPointerMove;
        MouseLeftButtonUp += OnPointerUp;
        LostMouseCapture += (_, e) => { if (e.OriginalSource == this) EndPointer(cancel: true); };
        MouseRightButtonUp += (_, e) => { OpenMenu(); e.Handled = true; };
        _settings.Changed += ApplySettings;
        _settings.SaveFailed += message => Dispatcher.BeginInvoke(new Action(() => _tray?.ShowMessage(message)));
        _platform.SuspensionChanged += paused => { _systemPaused = paused; UpdateSuspension(); };
        _platform.DpiChanged += () => { ResizeAssets(); ConfigureDoubleClick(); if (!_behavior.IsDragging) _platform.KeepVisible(); SyncDecorations(); ResetBaseline(); };
        _platform.DisplayChanged += () => { if (!_pointerHeld) _interaction.Cancel(); UpdateBusy(); ResetBaseline(); SavePosition(); SyncDecorations(); };
        LocationChanged += (_, _) => SyncDecorations();
        SizeChanged += (_, _) => SyncDecorations();
        StateChanged += (_, _) => _companion?.SynchronizeContext();
        Closing += (_, e) => { if (!_closing) { e.Cancel = true; ToggleVisible(); } };
    }

    private void InitializeDesktop()
    {
        if (_ready) return;
        _ready = true;
        _workTasks = new WorkTaskService(_settings.SettingsPath);
        _platform.SetClickThrough(_settings.Current.ClickThrough);
        _platform.RestorePlacement(_settings.Current.Position);
        ResizeAssets(); ResetBaseline();
        _tray = new TrayService(new TrayActions(ToggleVisible, OpenSettings, TogglePause,
            () => _settings.Update(_settings.Current with { Topmost = !_settings.Current.Topmost }),
            () => _settings.Update(_settings.Current with { ClickThrough = !_settings.Current.ClickThrough }),
            RestorePosition, Quit, () => SetMenuOpen(true), () => SetMenuOpen(false),
            OpenWorkPanel, OpenCompanion, OpenSnackJar),
            Path.Combine(AppContext.BaseDirectory, "Assets", "strawberry-cat", "tray.ico"));
        UpdateTray(); _timer.Start(); UpdateRenderingSubscription();
        _companion?.SynchronizeContext();
        foreach (var fact in _initialFacts) _companion?.HandleFact(fact);
        _initialFacts.Clear();
        if (_settings.LastError is { } error) _tray.ShowMessage(error);
        if (_assets.IsFallback) _tray.ShowMessage("动画素材暂不可用，已显示原型图。请检查 Assets 文件夹。");
    }

    private void Tick()
    {
        if (!_ready || _hidden || _systemPaused) return;
        _workTasks?.Refresh();
        UpdateWorkPrompts();
        if (!WorkPromptActive) _companion?.Tick();
        if (!WorkPromptActive && !_settings.Current.ClickThrough && !_menuOpen &&
            PlatformService.TryGetCursorPhysical(out var pointer))
        {
            if (_pointerHeld)
            {
                // A non-activating window may stop receiving mouse events outside its bounds.
                if (PlatformService.IsLeftButtonDown()) TrackHeldPointer(pointer);
                else EndPointer(cancel: false);
            }
            else
            {
                _lastPointer = pointer;
                var dip = PointerDip(pointer);
                Handle(_interaction.UpdatePointer(dip.X, dip.Y, Hit(pointer)));
                Handle(_interaction.Tick());
            }
        }
        // The low-frequency timer samples input and wakes idle deadlines. Moving clips
        // advance only on the compositor's rendering callback, without a 30 ms FPS cap.
        if (!_behavior.Player.NeedsContinuousRendering) _behavior.Tick();
        UpdateRenderingSubscription();
    }
    private void OnRendering(object? sender, EventArgs e)
    {
        TimeSpan? presentationTime = null;
        if (e is RenderingEventArgs args)
        {
            if (_lastRenderingTime == args.RenderingTime) return;
            _lastRenderingTime = args.RenderingTime;
            presentationTime = args.RenderingTime;
        }
        _behavior.Tick(presentationTime);
        UpdateRenderingSubscription();
    }
    private void UpdateRenderingSubscription()
    {
        _companion?.UpdatePresentation();
        UpdateIdleBreathing();
        UpdateWorkScene();
        UpdateSleepIndicator();
        UpdateSpeechBubble();
        UpdateFirefly();
        // A static fallback sleep pose still has moving Zs. Dragging pauses the same
        // player clock, so both the body and decoration freeze together.
        var needed = _ready && !_closing && !_hidden && !_systemPaused &&
            (_behavior.Player.NeedsContinuousRendering || _idleBreathing.NeedsRendering ||
                ((IsSleepIndicatorActive || IsSpeechBubbleActive) && !_behavior.Player.IsPaused));
        if (needed == _renderingSubscribed) return;
        _renderingSubscribed = needed;
        _lastRenderingTime = null;
        if (needed) CompositionTarget.Rendering += OnRendering;
        else { CompositionTarget.Rendering -= OnRendering; _assets.StopPrefetch(); }
    }
    private bool IsSleepIndicatorActive => _behavior.State == PetState.Sleep &&
        _behavior.Player.CurrentClip?.Name == "sleep_loop";

    private void UpdateSleepIndicator()
    {
        if (!_ready || _closing || _hidden || _systemPaused || !IsVisible || !IsSleepIndicatorActive)
        {
            _sleepIndicator?.Hide();
            return;
        }
        _sleepIndicator ??= new SleepIndicatorWindow(this);
        _sleepIndicator.Update(SleepDecorationTime(_behavior.Player));
    }
    private bool IsSpeechBubbleActive => WorkPromptActive || _companion?.Speech.SpeechText is not null;

    private void UpdateSpeechBubble()
    {
        if (!_ready || _closing || _hidden || _systemPaused || !IsVisible || !IsSpeechBubbleActive)
        {
            _speechBubble?.Hide();
            return;
        }
        _speechBubble ??= new SpeechBubbleWindow(this);
        if (WorkPromptText is { } prompt)
        {
            _speechBubble.Update(360, prompt, int.MaxValue);
            return;
        }
        var speech = _companion!.Speech;
        _speechBubble.Update(speech.SpeechElapsedMs, speech.SpeechText!, speech.SpeechDurationMs, IsSleepIndicatorActive);
    }

    private void UpdateWorkScene()
    {
        WorkScenePresentation.Apply(PetShift, WorkPropsImage, _behavior, _assets, Height);
        UpdateWorkSign();
    }

    private void UpdateIdleBreathing()
    {
        _idleBreathing.Update(!_assets.IsFallback && _behavior.State == PetState.Idle &&
            _behavior.Player.CurrentClip?.Name is "idle" or "blink",
            _behavior.Player.IsPaused || _hidden || _systemPaused);
        if (_frame.Length > 0)
            PetImage.Source = _idleBreathing.Render(_assets.Image(_frame));
    }

    // Use the exact pose time chosen for this presentation. Re-sampling rounded
    // milliseconds into 60 Hz slots can repeat or skip the letters' movement.
    internal static double SleepDecorationTime(AnimationPlayer player) => player.PresentedElapsedMs;
    private void SyncDecorations()
    {
        _workStartReminder?.SyncBounds();
        _workReminder?.SyncBounds();
        _sleepIndicator?.SyncBounds();
        _speechBubble?.SyncBounds();
        _firefly?.SyncBounds();
    }

    private void UpdateFirefly()
    {
        if (!_ready || _closing || _hidden || _systemPaused || !IsVisible ||
            !_behavior.IsFireflyActive ||
            !_assets.Decorations.TryGetValue("firefly", out var decoration))
        {
            _firefly?.Hide();
            return;
        }
        _firefly ??= new FireflyWindow(this, _assets, decoration);
        // Automatic firefly playback uses the same catalog clip and exact index
        // as the cat. A temporary return clip must not bind this decoration.
        _firefly.Update(_behavior.Player.FrameIndex);
    }
    private void ConfigureDoubleClick()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var size = System.Windows.Forms.SystemInformation.DoubleClickSize;
        _interaction.ConfigureDoubleClick(System.Windows.Forms.SystemInformation.DoubleClickTime,
            size.Width / dpi.DpiScaleX, size.Height / dpi.DpiScaleY);
    }
    private Point PointerDip(Point physical)
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        return new Point(physical.X / dpi.DpiScaleX, physical.Y / dpi.DpiScaleY);
    }
    private bool Hit(Point physical)
    {
        if (_frame.Length == 0 || !_platform.IsPointerOverPet(physical)) return false;
        var bounds = _platform.GetWindowBoundsPhysical();
        var x = (physical.X - bounds.X) / Math.Max(1, bounds.Width);
        var y = (physical.Y - bounds.Y) / Math.Max(1, bounds.Height);
        return _assets.Hit(_frame, x, _idleBreathing.SourceY(x,
            y - _behavior.WorkBodyOffsetY / _assets.CanvasHeight))
            || (_behavior.WorkPropsOpacity > .2 && _assets.Clips.TryGetValue("work_props", out var props)
                && _assets.Hit(props.Frames[0].File, x, y));
    }
    private void OnPointerDown(object sender, MouseButtonEventArgs e)
    {
        if (_pointerHeld || WorkPromptActive || _settings.Current.ClickThrough || _hidden || _systemPaused || _menuOpen) return;
        if (!PlatformService.TryGetCursorPhysical(out _downPhysical)) return;
        _lastPointer = _downPhysical;
        if (!Hit(_downPhysical)) return;
        _downBounds = _platform.GetWindowBoundsPhysical();
        ConfigureDoubleClick();
        var point = PointerDip(_downPhysical);
        _pointerHeld = true; UpdateBusy();
        // A press during a reaction can still become a drag, but must not leave
        // a delayed single click that fires after the reaction/cooldown ends.
        Handle(_interaction.PointerDown(point.X, point.Y, true, allowClick: _behavior.State != PetState.React));
        CaptureMouse();
        e.Handled = true;
    }
    private void OnPointerMove(object sender, MouseEventArgs e)
    {
        if (!_pointerHeld || !PlatformService.TryGetCursorPhysical(out var pointer)) return;
        TrackHeldPointer(pointer);
        e.Handled = true;
    }
    private void TrackHeldPointer(Point pointer)
    {
        if (pointer == _lastPointer) return;
        _lastPointer = pointer;
        if (!_behavior.IsDragging)
        {
            var dip = PointerDip(pointer);
            var signal = _interaction.UpdatePointer(dip.X, dip.Y, hit: true);
            if (signal == InteractionSignal.None) return;
            Handle(signal);
        }
        if (_behavior.IsDragging)
            _platform.MovePhysical(_downBounds.X + pointer.X - _downPhysical.X, _downBounds.Y + pointer.Y - _downPhysical.Y);
    }
    private void OnPointerUp(object sender, MouseButtonEventArgs e)
    { if (_pointerHeld) { EndPointer(cancel: false); e.Handled = true; } }
    private void EndPointer(bool cancel)
    {
        if (!_pointerHeld) return;
        _pointerHeld = false;
        var available = PlatformService.TryGetCursorPhysical(out var pointer);
        if (!available) { pointer = _lastPointer; cancel = true; }
        if (!cancel) TrackHeldPointer(pointer);
        var dip = PointerDip(pointer);
        var signal = cancel ? _interaction.Cancel() : _interaction.PointerUp(dip.X, dip.Y, !_interaction.IsDragging && Hit(pointer));
        Handle(signal);
        if (_behavior.IsDragging) _behavior.EndDrag();
        _companion?.SynchronizeContext();
        if (IsMouseCaptured) ReleaseMouseCapture();
        UpdateBusy(); _platform.KeepVisible(); SavePosition(); ResetBaseline();
        UpdateRenderingSubscription();
    }
    private void Handle(InteractionSignal signal)
    {
        if (WorkPromptActive) return;
        if (signal.HasFlag(InteractionSignal.BeginDrag)) _behavior.BeginDrag();
        if (signal.HasFlag(InteractionSignal.EndDrag)) _behavior.EndDrag();
        if (signal.HasFlag(InteractionSignal.Hover)) _behavior.Hover();
        if (signal.HasFlag(InteractionSignal.DoubleClick)) _behavior.DoubleClick();
        if (signal.HasFlag(InteractionSignal.Click)) _behavior.Click();
        if (signal != InteractionSignal.None) _companion?.SynchronizeContext();
        UpdateBusy();
        UpdateRenderingSubscription();
    }
    private void Render(string file)
    {
        // Clip boundaries intentionally share their first PNG. Still queue the new
        // timeline and update scheduling even when the displayed pixels stay identical.
        if (_behavior.Player.CurrentClip is { } clip) _assets.PreparePlayback(clip, _behavior.Player.FrameIndex);
        if (_frame != file || PetImage.Source is null) { _frame = file; PetImage.Source = _assets.Image(file); }
        UpdateRenderingSubscription();
    }
    private void ResizeAssets()
    {
        _assets.CacheForSize(Height, VisualTreeHelper.GetDpi(this).DpiScaleY);
        PetImage.Source = _assets.Image(_frame);
        if (_behavior.Player.CurrentClip is { } clip) _assets.PreparePlayback(clip, _behavior.Player.FrameIndex);
    }
    private void ResetBaseline()
    {
        if (!_ready || _pointerHeld) return;
        if (!PlatformService.TryGetCursorPhysical(out var pointer)) { _interaction.Cancel(); return; }
        _lastPointer = pointer;
        var dip = PointerDip(pointer);
        _interaction.ResetBaseline(dip.X, dip.Y, Hit(pointer));
    }
    private void UpdateBusy() => _behavior.SetInputBusy(_pointerHeld || _interaction.HasPendingClick || _menuOpen || _settingsWindow is not null || _companionWindow is not null || _workPanel is not null);
    private CompanionHostContext CompanionContext() => new(
        _ready && !_closing && !_hidden && IsVisible && WindowState != WindowState.Minimized,
        !_systemPaused, _behavior.IsDragging,
        _autoPaused && _behavior.Mode == CompanionMode.Work,
        _menuOpen || _settingsWindow is not null || _companionWindow is not null,
        !_autoPaused && !_pointerHeld && !(_interaction?.HasPendingClick ?? false)
            && _behavior.State == PetState.Idle && _behavior.Player.CurrentClip?.Name == "idle",
        _behavior.Mode == CompanionMode.Work, Height, AllowMilestone: !_autoPaused);
    private void SetMenuOpen(bool open)
    {
        _menuOpen = open;
        if (open) { EndPointer(cancel: true); _interaction.Cancel(); }
        UpdateBusy(); ResetBaseline();
    }
    private void ApplySettings(PetSettings settings)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.BeginInvoke(new Action(() => ApplySettings(settings))); return; }
        // Saving a position must not restart deadlines, cancel input, or re-decode images.
        if (settings with { Position = null } == _applied with { Position = null }) { _applied = settings; return; }
        if (_pointerHeld) EndPointer(cancel: true);
        _companion?.ApplySettings(settings);
        _behavior.ApplySettings(settings);
        _companion?.SynchronizeContext();
        Height = settings.PetHeightDip; Width = Height * _assets.CanvasWidth / _assets.CanvasHeight;
        Topmost = settings.Topmost;
        if (_ready)
        {
            _platform.SetClickThrough(settings.ClickThrough); ResizeAssets();
            if (!PlatformService.TryGetCursorPhysical(out var pointer)) pointer = _lastPointer;
            var dip = PointerDip(pointer);
            _interaction.ApplySettings(settings, dip.X, dip.Y, Hit(pointer));
            Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { _platform.KeepVisible(); ResetBaseline(); }));
        }
        _applied = settings; SyncDecorations(); UpdateBusy(); UpdateTray(); UpdateRenderingSubscription();
    }
    private void SavePosition()
    { if (_ready) _settings.Update(_settings.Current with { Position = _platform.CapturePlacement() }); }
    private void TogglePause()
    {
        EndPointer(cancel: true);
        _autoPaused = !_autoPaused; _interaction.Cancel(); _behavior.SetAutomaticActionsPaused(_autoPaused);
        _settingsWindow?.UpdateAutomaticPause(_autoPaused);
        _companion?.SynchronizeContext();
        if (!_autoPaused && _behavior.Mode == CompanionMode.Work) _companion?.Activate();
        UpdateBusy(); ResetBaseline(); UpdateTray(); UpdateRenderingSubscription();
    }

    public void OpenWorkPanel()
    {
        if (_workTasks is null) return;
        if (_workPanel is not null) { _workPanel.Activate(); return; }
        _workPanel = new WorkPanelWindow(_workTasks, task => StartTask(task), CancelTask);
        _workPanel.Closed += (_, _) => _workPanel = null;
        _workPanel.Show();
    }

    private bool StartTask(RegisteredWork task)
    {
        if (_workTasks is null) return false;
        if (!_behavior.CanStartScheduledWork || _workTasks.HasActiveTask)
        {
            _tray?.ShowMessage("请先结束或取消当前工作，等小猫回到日常后再开始下一项。");
            return false;
        }
        if (!_behavior.CanWork) { _tray?.ShowMessage("工作动画素材不可用。"); return false; }
        try
        {
            if (!_workTasks.TryStart(task.Id)) return false;
            EndPointer(cancel: true);
            _interaction.Cancel();
            _companion?.PrepareManualWorkStart();
            _behavior.StartScheduledWork(task.DurationMs);
            _activeTaskId = task.Id;
            DismissStartReminder();
            UpdateBusy(); UpdateRenderingSubscription();
            return true;
        }
        catch (Exception error) when (error is InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            ErrorLogger.Write("工作未能开始。", error);
            _tray?.ShowMessage(error.Message);
            return false;
        }
    }

    private void CancelTask(RegisteredWork task)
    {
        if (_workTasks is null) return;
        if (_promptTaskId == task.Id) DismissStartReminder();
        if (_activeTaskId == task.Id)
        {
            _behavior.CancelScheduledWork();
            _activeTaskId = null;
            _workReminder?.Dismiss();
            _workReminder = null;
            _companion?.SynchronizeContext();
        }
        _workTasks.SetState(task.Id, RegisteredWorkState.Cancelled);
        SyncWorkPromptLock();
        UpdateRenderingSubscription();
    }
    private void ToggleVisible()
    {
        _hidden = !_hidden;
        UpdateSuspension();
        if (_hidden) Hide(); else { Show(); _platform.KeepVisible(); ResetBaseline(); }
        _companion?.SynchronizeContext();
        UpdateSleepIndicator();
        UpdateSpeechBubble();
        UpdateTray();
    }
    private void UpdateSuspension()
    {
        var suspend = _hidden || _systemPaused;
        _companion?.SynchronizeContext();
        if (suspend) _companion?.Checkpoint();
        _behavior.SetSuspended(suspend || WorkPromptActive);
        if (suspend)
        {
            EndPointer(cancel: true); _interaction.Cancel(); _timer.Stop();
            _workStartReminder?.Hide(); _workReminder?.Hide();
        }
        if (!suspend) { UpdateBusy(); ResetBaseline(); _timer.Start(); }
        UpdateRenderingSubscription();
    }
    private void RestorePosition()
    {
        if (_hidden) ToggleVisible();
        _platform.RestorePlacement();
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { SavePosition(); ResetBaseline(); }));
    }
    public void OpenSettings()
    {
        EndPointer(cancel: true); _interaction.Cancel(); UpdateBusy();
        if (_settingsWindow is not null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate(); return;
        }
        _settingsWindow = new SettingsWindow(_settings, _assets.Image(_assets.Clips["idle"].Frames[0].File),
            OpenCompanion, TogglePause, _autoPaused);
        UpdateBusy(); ResetBaseline();
        _settingsWindow.Closed += (_, _) => { _settingsWindow = null; UpdateBusy(); ResetBaseline(); _settings.Flush(); };
        _settingsWindow.Show();
    }
    public void OpenCompanion()
    {
        if (_companion is null || _closing) return;
        EndPointer(cancel: true); _interaction.Cancel();
        _companion.Activate();
        if (_companionWindow is not null)
        {
            if (_companionWindow.WindowState == WindowState.Minimized) _companionWindow.WindowState = WindowState.Normal;
            _companionWindow.Activate(); return;
        }
        _companionWindow = new CompanionWindow(_companion, _settings,
            _assets.Image(_assets.Clips["idle"].Frames[0].File), _companionUpgrade);
        UpdateBusy();
        _companionWindow.Closed += (_, _) =>
        {
            _companionWindow = null; UpdateBusy(); ResetBaseline(); _companion?.Checkpoint();
        };
        _companionWindow.Show();
    }
    public void OpenSnackJar()
    {
        if (_closing) return;
        EndPointer(cancel: true); _interaction.Cancel();
        if (_snackJarWindow is not null)
        {
            if (_snackJarWindow.WindowState == WindowState.Minimized) _snackJarWindow.WindowState = WindowState.Normal;
            _snackJarWindow.Activate(); return;
        }
        _snackJarWindow = new SnackJarWindow(Path.Combine(Path.GetDirectoryName(_settings.SettingsPath)!, "snack-jar.json"),
            _assets.Image(_assets.Clips["idle"].Frames[0].File));
        _snackJarWindow.Closed += (_, _) => _snackJarWindow = null;
        _snackJarWindow.Show();
    }
    private void OpenMenu()
    {
        if (WorkPromptActive) return;
        if (ContextMenu is { IsOpen: true }) { ContextMenu.IsOpen = false; return; }
        var menu = new ContextMenu
        {
            HasDropShadow = false, Background = Brushes.Transparent,
            Placement = System.Windows.Controls.Primitives.PlacementMode.MousePoint,
            HorizontalOffset = -176, VerticalOffset = -176
        };
        var dial = new RadialMenuView(_assets.Image(_assets.Clips["idle"].Frames[0].File),
            () => menu.IsOpen = false, OpenWorkPanel, OpenCompanion, OpenSettings, OpenSnackJar, Quit);
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        // Templates cannot store a live Visual as a factory value. Bind to the
        // menu instance so the presenter receives this menu's dial at runtime.
        menu.Tag = dial;
        presenter.SetBinding(ContentPresenter.ContentProperty, new System.Windows.Data.Binding("Tag")
        {
            RelativeSource = new System.Windows.Data.RelativeSource(System.Windows.Data.RelativeSourceMode.TemplatedParent)
        });
        menu.Template = new ControlTemplate(typeof(ContextMenu)) { VisualTree = presenter };
        dial.Loaded += (_, _) => dial.CloseButton.Focus();
        menu.Opened += (_, _) => SetMenuOpen(true); menu.Closed += (_, _) => SetMenuOpen(false);
        ContextMenu = menu; menu.IsOpen = true;
    }
    private void UpdateTray() => _tray?.Update(!_hidden, _autoPaused, _settings.Current.Topmost,
        _settings.Current.ClickThrough, _behavior.Mode == CompanionMode.Work);
    public void Quit()
    {
        if (_closing) return;
        if (ContextMenu is { IsOpen: true }) ContextMenu.IsOpen = false;
        _companionWindow?.Close();
        _snackJarWindow?.Close();
        if (_companion is not null)
        {
            _companion.PresentationChanged -= UpdateRenderingSubscription;
            _companion.Dispose();
        }
        _closing = true; _timer.Stop(); UpdateRenderingSubscription(); EndPointer(cancel: true); SavePosition();
        _sleepIndicator?.Close(); _sleepIndicator = null;
        _speechBubble?.Close(); _speechBubble = null;
        _firefly?.Close(); _firefly = null;
        DismissStartReminder();
        _workReminder?.Dismiss(); _workReminder = null;
        _settingsWindow?.Close(); _settings.Changed -= ApplySettings;
        _settings.Dispose(); _tray?.Dispose(); _platform.Dispose();
        Close(); System.Windows.Application.Current.Shutdown();
    }
}
