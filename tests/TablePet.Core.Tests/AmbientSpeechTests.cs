using TablePet.Core;
using Xunit;

namespace TablePet.Core.Tests;

public sealed class AmbientSpeechTests
{
    private static readonly HashSet<string> NoMemories = [];

    [Theory]
    [InlineData(AmbientSpeechMode.Awake, 7500)]
    [InlineData(AmbientSpeechMode.Sleep, 10000)]
    public void IndependentCadenceRollsOnceWithoutCatchUp(AmbientSpeechMode mode, int interval)
    {
        var rolls = 0;
        var scheduler = new AmbientSpeech(max => { rolls++; return 0; });
        Assert.Null(scheduler.Tick(0, mode, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(interval - 1, mode, true, "new", NoMemories));
        Assert.NotNull(scheduler.Tick(interval, mode, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(interval, mode, true, "new", NoMemories));
        Assert.NotNull(scheduler.Tick(interval * 20, mode, true, "new", NoMemories));
        Assert.Equal(4, rolls); // Two probability draws and two line selections.
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(2, false)]
    [InlineData(3, false)]
    public void OneOfFourRollsTriggers(int roll, bool expected)
    {
        var scheduler = new AmbientSpeech(max => max == 4 ? roll : 0);
        scheduler.Tick(0, AmbientSpeechMode.Awake, true, "new", NoMemories);
        Assert.Equal(expected, scheduler.Tick(7500, AmbientSpeechMode.Awake, true, "new", NoMemories) is not null);
    }

    [Theory]
    [InlineData("new", 0, "new")]
    [InlineData("familiar", 0, "familiar")]
    [InlineData("familiar", 1, "new")]
    [InlineData("close", 0, "close")]
    [InlineData("close", 1, "familiar")]
    [InlineData("in_sync", 0, "in_sync")]
    [InlineData("in_sync", 1, "close")]
    public void StageChoiceIsCurrentOrImmediatePrevious(string stage, int coin, string expected)
    {
        var scheduler = new AmbientSpeech(max => max == 2 ? coin : 0);
        scheduler.Tick(0, AmbientSpeechMode.Awake, true, stage, NoMemories);
        var text = scheduler.Tick(7500, AmbientSpeechMode.Awake, true, stage, NoMemories);
        Assert.Contains(AmbientSpeech.Lines, l => l.Stage == expected && l.Mode == "Awake" && l.Text == text);
    }

    [Fact]
    public void MemoryLinesRequireUnlockAndConsecutiveRepeatsAreAvoided()
    {
        var scheduler = new AmbientSpeech(max => max == 4 ? 0 : max - 1);
        scheduler.Tick(0, AmbientSpeechMode.Sleep, true, "new", NoMemories);
        var first = scheduler.Tick(10000, AmbientSpeechMode.Sleep, true, "new", NoMemories);
        Assert.DoesNotContain(AmbientSpeech.Lines, l => l.Text == first && l.MemoryId is not null);
        var second = scheduler.Tick(20000, AmbientSpeechMode.Sleep, true, "new", new HashSet<string> { "first_firefly_visit" });
        Assert.Equal("小亮点……飞慢一点……", second);
        Assert.NotEqual(second, scheduler.Tick(30000, AmbientSpeechMode.Sleep, true, "new", new HashSet<string> { "first_firefly_visit" }));
    }

    [Fact]
    public void BlockedSlotsAreSkippedAndModeSwitchRestartsInterval()
    {
        var scheduler = new AmbientSpeech(_ => 0);
        scheduler.Tick(0, AmbientSpeechMode.Awake, true, "new", NoMemories);
        Assert.Null(scheduler.Tick(7500, AmbientSpeechMode.Awake, false, "new", NoMemories));
        Assert.Null(scheduler.Tick(7501, AmbientSpeechMode.Awake, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(16000, AmbientSpeechMode.Sleep, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(25999, AmbientSpeechMode.Sleep, true, "new", NoMemories));
        Assert.NotNull(scheduler.Tick(26000, AmbientSpeechMode.Sleep, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(27000, AmbientSpeechMode.None, true, "new", NoMemories));
        Assert.Null(scheduler.Tick(99999, AmbientSpeechMode.None, true, "new", NoMemories));
    }

    [Fact]
    public void CatalogContainsSixLinesForEveryStageAndMode()
    {
        Assert.Equal(48, AmbientSpeech.Lines.Count);
        foreach (var stage in CompanionshipRules.Stages)
            foreach (var mode in new[] { "Awake", "Sleep" })
                Assert.Equal(6, AmbientSpeech.Lines.Count(l => l.Stage == stage.Id && l.Mode == mode));
    }
}
