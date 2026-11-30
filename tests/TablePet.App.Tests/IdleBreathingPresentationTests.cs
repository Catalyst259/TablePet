using System.Windows.Media;
using System.Windows.Media.Imaging;
using TablePet.Core;
using Xunit;

namespace TablePet.App.Tests;

public sealed class IdleBreathingPresentationTests
{
    private sealed class Clock : IClock { public long NowMilliseconds { get; set; } }

    [Fact]
    public void BodySharesOneLiftWhilePawInteriorsAndGroundStayPinned()
    {
        var clock = new Clock();
        var breath = new IdleBreathingPresentation(clock);
        clock.NowMilliseconds = 1800;
        breath.Update(true, false);
        Assert.Equal(5, breath.Lift, 8);
        foreach (var (x, y) in new[] { (230, 180), (230, 330), (350, 380) })
            Assert.Equal((y + 5) / 512d, breath.SourceY(x / 512d, y / 512d), 8);
        foreach (var (x, y) in new[] { (160, 445), (140, 450), (269, 447), (295, 455), (350, 474) })
            Assert.Equal(y / 512d, breath.SourceY(x / 512d, y / 512d));
    }

    [Fact]
    public void PauseBlinkAndExitPreserveContinuity()
    {
        var clock = new Clock();
        var breath = new IdleBreathingPresentation(clock);
        clock.NowMilliseconds = 900;
        breath.Update(true, false);
        var lift = breath.Lift;
        breath.Update(true, true);
        Assert.False(breath.NeedsRendering);
        clock.NowMilliseconds += 10000;
        breath.Update(true, false);
        Assert.Equal(lift, breath.Lift);
        clock.NowMilliseconds += 900;
        breath.Update(true, false); // No clip-token reset when a blink starts or ends.
        Assert.Equal(5, breath.Lift, 8);
        breath.Update(false, false);
        Assert.Equal(5, breath.Lift, 8);
        clock.NowMilliseconds += 250;
        breath.Update(false, false);
        Assert.Equal(0, breath.Lift);
        Assert.False(breath.NeedsRendering);
    }

    [Fact]
    public void RasterKeepsPawsPixelExactAndMovesHeadWithoutScaling()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var pixels = new byte[512 * 512 * 4];
                new Random(42).NextBytes(pixels);
                for (var i = 3; i < pixels.Length; i += 4) pixels[i] = 255;
                var source = BitmapSource.Create(512, 512, 96, 96, PixelFormats.Pbgra32, null, pixels, 2048);
                var clock = new Clock();
                var breath = new IdleBreathingPresentation(clock);
                Assert.Same(source, breath.Render(source));
                clock.NowMilliseconds = 1800;
                breath.Update(true, false);
                var result = breath.Render(source);
                var actual = new byte[pixels.Length];
                result.CopyPixels(actual, 2048, 0);
                for (var y = 0; y < 512; y++)
                    for (var x = 0; x < 512; x++)
                    {
                        var weight = IdleBreathingPresentation.BodyWeight(x, y);
                        if (weight != 0 && weight != 1) continue;
                        var sourceY = y + (weight == 1 ? 5 : 0);
                        var expectedIndex = (sourceY * 512 + x) * 4;
                        var actualIndex = (y * 512 + x) * 4;
                        for (var channel = 0; channel < 4; channel++)
                            Assert.Equal(pixels[expectedIndex + channel], actual[actualIndex + channel]);
                    }
                Assert.Same(result, breath.Render(source));
                clock.NowMilliseconds = 3600;
                breath.Update(true, false);
                Assert.Same(source, breath.Render(source));
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        if (failure is not null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
