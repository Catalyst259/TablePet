using System.Windows.Threading;
using TablePet.App.Services;
using TablePet.Core;
using Xunit;

namespace TablePet.App.Tests;

public sealed class CompanionSessionTests
{
    private sealed class TestClock : IClock, ICalendarClock
    {
        private static readonly DateTimeOffset Epoch = new(2026, 11, 10, 9, 0, 0, TimeSpan.Zero);
        public long NowMilliseconds { get; private set; }
        public void Advance(long milliseconds) => NowMilliseconds += milliseconds;
        public CompanionCalendarTime GetCurrent() => new(Epoch.AddMilliseconds(NowMilliseconds), TimeZoneInfo.Utc);
    }

    private sealed class SessionHarness : IDisposable
    {
        public TestClock Clock { get; } = new();
        public BehaviorController Behavior { get; }
        public CompanionSession Session { get; }
        public PetSettings Settings { get; private set; }
        public bool Visible { get; private set; } = true;
        public List<BehaviorFact> Facts { get; } = [];

        public SessionHarness(string statePath, PetSettings? settings = null, Func<int, int>? ambientNext = null)
        {
            Settings = settings ?? new PetSettings { AutoSleep = false, CompanionTextEnabled = false };
            Behavior = new BehaviorController(Clock, Pack(), Settings, (min, _) => min);
            Session = new CompanionSession(Clock, Behavior, Settings, () => new CompanionHostContext(
                Visible, true, Behavior.IsDragging,
                Behavior.Mode == CompanionMode.Work && Behavior.AutomaticActionsPaused,
                false, false, Behavior.Mode == CompanionMode.Work, 240,
                AllowMilestone: !Behavior.AutomaticActionsPaused), statePath, Clock, ambientNext);
            Behavior.FactOccurred += Facts.Add;
        }

        public void Advance(long milliseconds)
        {
            while (milliseconds > 0)
            {
                var step = Math.Min(1000, milliseconds);
                Clock.Advance(step);
                Behavior.Tick();
                Session.Tick();
                milliseconds -= step;
            }
        }

        public void Finish() => Advance(Math.Max(1, Behavior.Player.CurrentClip!.DurationMs - Behavior.Player.ElapsedMs));

        public void Apply(PetSettings settings)
        {
            Settings = settings;
            Session.ApplySettings(settings);
            Behavior.ApplySettings(settings);
            Session.SynchronizeContext();
        }

        public void StartWork(int workMs = 600000, int breakMs = 60000)
        {
            Session.PrepareManualWorkStart();
            Behavior.StartScheduledWork(workMs);
            Session.SynchronizeContext();
            Finish(); Finish();
            Assert.Equal(WorkPhase.Working, Behavior.WorkPhase);
        }

        public void PauseWork(bool paused)
        {
            Behavior.SetAutomaticActionsPaused(paused);
            Session.SynchronizeContext();
        }

        public void SetVisible(bool visible)
        {
            Visible = visible;
            Session.SynchronizeContext();
            Behavior.SetSuspended(!visible);
        }

        public void DrainSaves()
        {
            Session.Store.WaitForPendingWritesAsync().GetAwaiter().GetResult();
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        public void Dispose()
        {
            Session.Dispose();
            Behavior.FactOccurred -= Facts.Add;
        }
    }

    [Fact]
    public void AwakeAmbientSpeechDoesNotChangeAnimationOrGrantGrowth() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var h = new SessionHarness(directory.FilePath("ambient.json"), new PetSettings
            { AutoSleep = false, CompanionTextEnabled = true, BlinkMinMs = 20000, BlinkMaxMs = 20000 }, _ => 0);
        h.Session.SynchronizeContext();
        var token = h.Behavior.Player.Token;
        h.Advance(7499);
        Assert.Null(h.Session.Speech.SpeechText);
        h.Advance(1);
        Assert.Equal("我先在这里待一会儿。", h.Session.Speech.SpeechText);
        Assert.Equal(token, h.Behavior.Player.Token);
        Assert.False(h.Session.Engine.HasActiveWindow);
        Assert.Equal(0, h.Session.State.TotalPoints);
        h.Behavior.Click();
        Assert.NotEqual("我先在这里待一会儿。", h.Session.Speech.SpeechText);
    });

    [Fact]
    public void NaturalSleepTalkDoesNotWakeCatAndStopsOnWake() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var h = new SessionHarness(directory.FilePath("sleep.json"), new PetSettings
            { AutoSleep = true, SleepAfterMs = 100, CompanionTextEnabled = true, BlinkMinMs = 20000, BlinkMaxMs = 20000 }, _ => 0);
        h.Advance(100); h.Finish();
        Assert.Equal(PetState.Sleep, h.Behavior.State);
        var token = h.Behavior.Player.Token;
        h.Advance(9999);
        Assert.Null(h.Session.Speech.SpeechText);
        h.Advance(1);
        Assert.Equal("呼……好舒服。", h.Session.Speech.SpeechText);
        Assert.Equal(token, h.Behavior.Player.Token);
        h.Behavior.Hover(); h.Session.UpdatePresentation();
        Assert.Null(h.Session.Speech.SpeechText);
    });

    [Fact]
    public void WorkRestNeverUsesNaturalSleepText() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        var draws = 0;
        using var h = new SessionHarness(directory.FilePath("work.json"), new PetSettings
            { AutoSleep = false, CompanionTextEnabled = true }, _ => { draws++; return 0; });
        h.StartWork();
        h.Behavior.ToggleResting();
        for (var i = 0; i < 8 && h.Behavior.WorkPhase != WorkPhase.Resting; i++) h.Finish();
        h.Advance(30000);
        Assert.Equal(0, draws);
    });

    [Fact]
    public void NewMemoriesReplaceNextDailyIdleActionWithOneReminder() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"),
            new PetSettings { AutoSleep = false, CompanionTextEnabled = true, BlinkMinMs = 100, BlinkMaxMs = 100 });
        harness.Session.Engine.GentleWakeCommitted();
        harness.Session.Engine.WorkStarted(1);
        harness.Session.Engine.BreakStarted(1);
        Assert.Null(harness.Session.Speech.SpeechText);
        var token = harness.Behavior.Player.Token;
        harness.Advance(100);
        Assert.Equal(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        Assert.Equal(token, harness.Behavior.Player.Token);
        Assert.Equal("idle", harness.Behavior.Player.CurrentClip!.Name);
        Assert.All(harness.Session.State.Memories, m => Assert.False(m.IsRead));
        harness.Advance(4600);
        Assert.NotEqual(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        Assert.NotEqual("idle", harness.Behavior.Player.CurrentClip!.Name);
    });

    [Theory]
    [InlineData("read")]
    [InlineData("text-disabled")]
    [InlineData("hidden")]
    [InlineData("paused")]
    public void MemoryReminderHonorsReadAndPresentationState(string reason) => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"),
            new PetSettings { AutoSleep = false, CompanionTextEnabled = true, BlinkMinMs = 100, BlinkMaxMs = 100 });
        harness.Session.Engine.GentleWakeCommitted();
        if (reason == "read") harness.Session.MarkMemoriesRead(["first_gentle_wake"]);
        if (reason == "text-disabled") harness.Apply(harness.Settings with { CompanionTextEnabled = false });
        if (reason == "hidden") harness.SetVisible(false);
        if (reason == "paused") harness.PauseWork(true);
        harness.Advance(100);
        Assert.NotEqual(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        if (reason == "hidden" || reason == "paused")
        {
            harness.SetVisible(true); harness.PauseWork(false);
            harness.Advance(100);
            Assert.Equal(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        }
    });

    [Fact]
    public void WorkMemoryWaitsUntilReturnToDailyIdle() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"),
            new PetSettings { AutoSleep = false, CompanionTextEnabled = true, BlinkMinMs = 100, BlinkMaxMs = 100 });
        harness.StartWork(workMs: 1000);
        harness.Behavior.ToggleResting();
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
        Assert.Contains(harness.Session.State.Memories, m => m.Id == "first_break_completed");
        harness.Advance(5000);
        Assert.NotEqual(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        harness.Behavior.CancelScheduledWork();
        for (var i = 0; i < 10 && harness.Behavior.WorkPhase != WorkPhase.None; i++) harness.Finish();
        Assert.Equal(WorkPhase.None, harness.Behavior.WorkPhase);
        harness.Advance(Math.Max(1, harness.Behavior.NextIdleActionAt - harness.Clock.NowMilliseconds));
        Assert.Equal(SpeechCoordinator.MemoryReminderText, harness.Session.Speech.SpeechText);
        Assert.Equal("idle", harness.Behavior.Player.CurrentClip!.Name);
    });

    [Fact]
    public void ExistingUnreadMemoriesDoNotReplayReminderAfterRestart() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        var path = directory.FilePath("companion.json");
        var settings = new PetSettings { AutoSleep = false, CompanionTextEnabled = true, BlinkMinMs = 100, BlinkMaxMs = 100 };
        using (var first = new SessionHarness(path, settings)) first.Session.Engine.GentleWakeCommitted();
        using var restored = new SessionHarness(path, settings);
        Assert.Single(restored.Session.State.Memories);
        restored.Advance(100);
        Assert.NotEqual(SpeechCoordinator.MemoryReminderText, restored.Session.Speech.SpeechText);
        Assert.NotEqual("idle", restored.Behavior.Player.CurrentClip!.Name);
    });

    private static Dictionary<string, AnimationClip> Pack()
    {
        AnimationClip Rest(string name, int duration) => new(name,
            [new("idle.png", 17), new(name + ".png", duration - 34), new("idle.png", 17)]);
        return new()
        {
            ["idle"] = new("idle", [new("idle.png", 1000)], true),
            ["blink"] = Rest("blink", 375), ["meow"] = Rest("meow", 1400),
            ["wink"] = Rest("wink", 1500), ["yawn"] = Rest("yawn", 4400),
            ["fall_asleep"] = new("fall_asleep", [new("idle.png", 100), new("half.png", 100), new("sleep.png", 100)]),
            ["sleep_loop"] = new("sleep_loop", [new("sleep.png", 100), new("breath.png", 100)], true),
            ["wake"] = new("wake", [new("sleep.png", 100), new("half.png", 100), new("idle.png", 100)]),
            ["rise"] = new("rise", [new("idle.png", 100), new("rise.png", 100)]),
            ["hold"] = new("hold", [new("rise.png", 1000)], true),
            ["settle"] = new("settle", [new("rise.png", 100), new("idle.png", 100)]),
            ["work_enter"] = new("work_enter", [new("idle.png", 200), new("focus.png", 200)]),
            ["work_loop"] = new("work_loop", [new("focus.png", 1250), new("blink.png", 375), new("focus.png", 7975)], true),
            ["work_exit"] = new("work_exit", [new("focus.png", 200), new("idle.png", 200)]),
            ["work_props"] = new("work_props", [new("computer.png", 17)], true)
        };
    }

    [Fact]
    public void AutomaticWorkDoesNotActivateGrowthButABusyClickDoes() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"), new PetSettings
        { Mode = CompanionMode.Work, WorkDurationMs = 600000, AutoSleep = false, CompanionTextEnabled = false });
        harness.Behavior.StartScheduledWork(600000);
        harness.Advance(60000);
        Assert.False(harness.Session.Engine.HasActiveWindow);
        Assert.Equal(0, harness.Session.State.TotalPoints);
        harness.Behavior.Click();
        Assert.True(harness.Session.Engine.HasActiveWindow);
        Assert.Equal("工作呢，别打扰我", harness.Session.Speech.SpeechText);
        Assert.Equal(0, harness.Session.State.TotalPoints);
        harness.Advance(60000);
        Assert.Equal(3, harness.Session.State.TotalPoints);
        Assert.Equal(1, harness.Session.State.CompanionDays);
    });

    [Theory]
    [InlineData("complete", true)]
    [InlineData("early", false)]
    [InlineData("cancel", false)]
    [InlineData("shutdown", false)]
    [InlineData("disabled", false)]
    public void ShortWorkMemoryRequiresDeadlineAndExplicitFinish(string action, bool expected) => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: 60000);
        harness.Behavior.EndScheduledWork();
        Assert.DoesNotContain(harness.Session.State.Memories, m => m.Id == "first_work_completed");
        if (action == "disabled") harness.Apply(harness.Settings with { CompanionshipEnabled = false });
        if (action != "early") harness.Advance(60000);
        Assert.DoesNotContain(harness.Session.State.Memories, m => m.Id == "first_work_completed");
        if (action == "cancel") harness.Behavior.CancelScheduledWork();
        else if (action == "shutdown") harness.Behavior.NotifyShutdown();
        else harness.Behavior.EndScheduledWork();
        Assert.Equal(expected, harness.Session.State.Memories.Any(m => m.Id == "first_work_completed"));
        harness.Behavior.EndScheduledWork();
        Assert.Equal(expected ? 1 : 0, harness.Session.State.Memories.Count(m => m.Id == "first_work_completed"));
    });

    [Fact]
    public void WorkAndBreakFactsMapBackToTheSameQualifiedWorkRound() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(); harness.Advance(300000);
        harness.Behavior.ToggleResting();
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
        var work = Assert.Single(harness.Facts, fact => fact.Kind == BehaviorFactKind.WorkRoundStarted);
        var rest = Assert.Single(harness.Facts, fact => fact.Kind == BehaviorFactKind.BreakStarted);
        Assert.Equal(work.Id, rest.RelatedId);
        harness.Advance(60000);
        Assert.Equal(WorkPhase.Resting, harness.Behavior.WorkPhase);
        harness.Behavior.ToggleResting();
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Working; i++) harness.Finish();
        harness.Advance(300000); harness.Behavior.EndScheduledWork();
        Assert.Contains(harness.Session.State.Memories, memory => memory.Id == "first_work_completed");
        Assert.Equal(rest.Id, Assert.Single(harness.Facts, fact => fact.Kind == BehaviorFactKind.BreakEnded).RelatedId);

    });

    [Fact]
    public void CancellingAQualifiedWorkRoundDoesNotUnlockCompletionMemories() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: 900000); harness.Advance(600000);
        Assert.Equal(600000, harness.Session.Engine.CurrentWorkQualifiedMs);
        harness.Behavior.CancelScheduledWork(); harness.Session.SynchronizeContext();
        harness.Finish();
        Assert.DoesNotContain(harness.Session.State.Memories,
            memory => memory.Id is "first_work_completed" or "first_break_completed");
    });

    [Theory]
    [InlineData(540000, 0)]
    [InlineData(540000, 240000)]
    [InlineData(900000, 600000)]
    public void ManualRestUnlocksOnEntryAndStopsWorkQualification(int duration, int worked) => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: duration);
        harness.Advance(worked);
        var before = harness.Session.Engine.CurrentWorkQualifiedMs;
        harness.Behavior.ToggleResting();
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
        Assert.Single(harness.Session.State.Memories, m => m.Id == "first_break_completed");
        harness.Advance(75000);
        Assert.Equal(before, harness.Session.Engine.CurrentWorkQualifiedMs);
        Assert.Single(harness.Session.State.Memories, m => m.Id == "first_break_completed");
        harness.Behavior.ToggleResting();
        Assert.Single(harness.Session.State.Memories, m => m.Id == "first_break_completed");
        Assert.Equal("UserResumed", Assert.Single(harness.Facts, f => f.Kind == BehaviorFactKind.BreakEnded).Reason.ToString());
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Working; i++) harness.Finish();
        Assert.Equal(before, harness.Session.Engine.CurrentWorkQualifiedMs);
        harness.Advance(duration - worked);
        harness.Behavior.EndScheduledWork();
        Assert.Single(harness.Session.State.Memories, m => m.Id == "first_work_completed");
    });

    [Theory]
    [InlineData("short")]
    [InlineData("hidden")]
    [InlineData("paused")]
    [InlineData("cancelled")]
    [InlineData("disabled")]
    public void InterruptingRestDoesNotRemoveAlreadyUnlockedMemory(string reason) => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: 900000);
        harness.Advance(600000);
        harness.Behavior.ToggleResting();
        for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
        if (reason == "hidden") harness.SetVisible(false);
        if (reason == "paused") harness.PauseWork(true);
        if (reason == "disabled") harness.Apply(harness.Settings with { CompanionshipEnabled = false });
        harness.Advance(reason == "short" ? 10000 : 75000);
        if (reason == "hidden") harness.SetVisible(true);
        if (reason == "paused") harness.PauseWork(false);
        if (reason == "disabled") harness.Apply(harness.Settings with { CompanionshipEnabled = true });
        if (reason == "cancelled") harness.Behavior.CancelScheduledWork();
        else harness.Behavior.ToggleResting();
        Assert.Single(harness.Session.State.Memories, m => m.Id == "first_break_completed");
    });

    [Fact]
    public void MultipleManualRestsKeepWorkAccountingAtTransitionBoundaries() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: 900000);
        harness.Advance(240123);
        harness.Session.Checkpoint();
        var expectedWork = harness.Session.Engine.CurrentWorkQualifiedMs;
        for (var round = 0; round < 2; round++)
        {
            harness.Behavior.ToggleResting();
            for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
            harness.Advance(60000);
            harness.Behavior.Click();
            for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Resting; i++) harness.Finish();
            Assert.Equal(round, harness.Facts.Count(f => f.Kind == BehaviorFactKind.BreakEnded));
            harness.Behavior.ToggleResting();
            for (var i = 0; i < 8 && harness.Behavior.WorkPhase != WorkPhase.Working; i++) harness.Finish();
            Assert.Equal(expectedWork, harness.Session.Engine.CurrentWorkQualifiedMs);
            harness.Advance(1257);
            harness.Session.Checkpoint();
            expectedWork += 1257;
            Assert.Equal(expectedWork, harness.Session.Engine.CurrentWorkQualifiedMs);
        }
        Assert.Equal(2, harness.Facts.Count(f => f.Kind == BehaviorFactKind.BreakStarted));
        Assert.Equal(2, harness.Facts.Count(f => f.Kind == BehaviorFactKind.BreakEnded));
    });

    [Fact]
    public void PausedWorkStillAccumulatesVisiblePresenceButNotWorkQualification() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(); harness.Advance(1000);
        var before = harness.Session.Engine.CurrentWorkQualifiedMs;
        var presenceBefore = harness.Session.State.Days.Values.Sum(day => day.QualifiedPresenceMs);
        harness.PauseWork(true); harness.Advance(10000);
        Assert.Equal(before, harness.Session.Engine.CurrentWorkQualifiedMs);
        Assert.Equal(presenceBefore + 10000, harness.Session.State.Days.Values.Sum(day => day.QualifiedPresenceMs));
        harness.PauseWork(false); harness.Advance(599000); harness.Behavior.EndScheduledWork();
        Assert.Contains(harness.Session.State.Memories, memory => memory.Id == "first_work_completed");
    });

    [Fact]
    public void HidingDoesNotBackfillPresenceWhenTheCatReturns() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.Behavior.DoubleClick(); harness.Advance(30000);
        harness.SetVisible(false); harness.Advance(60000);
        Assert.Equal(30000, harness.Session.State.Days.Values.Sum(day => day.QualifiedPresenceMs));
        Assert.Null(harness.Session.Speech.SpeechText);
        harness.SetVisible(true); harness.Advance(30000);
        Assert.Equal(60000, harness.Session.State.Days.Values.Sum(day => day.QualifiedPresenceMs));
        Assert.Equal(3, harness.Session.State.TotalPoints);
    });

    [Fact]
    public void ReenablingGrowthDuringWorkCanQualifyTheRemainingVisibleWork() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"));
        harness.StartWork(workMs: 700000); harness.Advance(10000);
        harness.Apply(harness.Settings with { CompanionshipEnabled = false });
        harness.Advance(10000);
        harness.Apply(harness.Settings with { CompanionshipEnabled = true });
        Assert.False(harness.Session.Engine.HasActiveWindow);
        harness.Behavior.Click(); harness.Advance(680000); harness.Behavior.EndScheduledWork();
        Assert.Contains(harness.Session.State.Memories, memory => memory.Id == "first_work_completed");
    });

    [Fact]
    public void FirstGreetingIsDurableAndDoesNotRepeatAfterRestart() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        var path = directory.FilePath("companion.json");
        var settings = new PetSettings { AutoSleep = false };
        using (var first = new SessionHarness(path, settings))
        {
            first.Behavior.DoubleClick(); first.DrainSaves();
            Assert.True(Assert.Single(first.Session.State.Days).Value.GreetingHandled);
            Assert.NotNull(first.Session.Speech.SpeechText);
            Assert.NotEqual("喵", first.Session.Speech.SpeechText);
        }
        using var restarted = new SessionHarness(path, settings);
        restarted.Behavior.DoubleClick(); restarted.DrainSaves();
        Assert.Contains(CompanionContent.Default.ForScene("daily_click", "new"), line => line.Text == restarted.Session.Speech.SpeechText);
        Assert.Equal(0, restarted.Session.State.TotalPoints);
    });

    [Fact]
    public void SavedWorkModeDoesNotStartWorkOrAnnounceAtStartup() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"), new PetSettings
        { Mode = CompanionMode.Work, AutoSleep = false, CompanionTextEnabled = false });
        Assert.Null(harness.Session.Speech.SpeechText);
        Assert.Equal(WorkPhase.None, harness.Behavior.WorkPhase);
        Assert.False(harness.Session.Engine.HasActiveWindow);
        Assert.Equal(0, harness.Session.State.CompanionDays);
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LeavingWorkClearsVisibleAndAwaitingSaveAnnouncements(bool companionshipText) => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"), new PetSettings
        { AutoSleep = false, CompanionTextEnabled = companionshipText });
        harness.Session.PrepareManualWorkStart();
        harness.Behavior.StartScheduledWork(600000); harness.Session.SynchronizeContext();
        Assert.True(harness.Session.Speech.HasPendingWork);
        if (!companionshipText) Assert.Equal("开始工作啦~", harness.Session.Speech.SpeechText);

        harness.Behavior.CancelScheduledWork(); harness.Session.SynchronizeContext();
        harness.DrainSaves();
        Assert.Null(harness.Session.Speech.SpeechText);
        Assert.False(harness.Session.Speech.HasPendingWork);
        harness.Advance(500);
        Assert.Null(harness.Session.Speech.SpeechText);
    });

    [Fact]
    public void DailyAutomaticPauseKeepsTheMilestonePendingWhileClicksStillRespond() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var harness = new SessionHarness(directory.FilePath("companion.json"), new PetSettings { AutoSleep = false });
        harness.Behavior.DoubleClick(); harness.DrainSaves();
        harness.Advance(60000);
        Assert.Equal("milestone.first_day", harness.Session.State.PendingMilestoneId);
        harness.PauseWork(true);
        harness.Behavior.DoubleClick(); harness.DrainSaves();
        Assert.Contains(CompanionContent.Default.ForScene("daily_click", "new"), line => line.Text == harness.Session.Speech.SpeechText);
        Assert.Equal("milestone.first_day", harness.Session.State.PendingMilestoneId);
        Assert.DoesNotContain("milestone.first_day", harness.Session.State.ConsumedMilestoneIds);
    });
}
