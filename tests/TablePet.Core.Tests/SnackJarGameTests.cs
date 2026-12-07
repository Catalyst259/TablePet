using TablePet.Core;
using Xunit;

namespace TablePet.Core.Tests;

public sealed class SnackJarGameTests
{
    private static SnackJarGame Board(params SnackPiece[] pieces)
    {
        var game = new SnackJarGame(42);
        Assert.True(game.Restore(new(1, 0, 0, 0, 1, false, 0, 0, pieces)));
        return game;
    }
    private static void Advance(SnackJarGame game, double seconds)
    {
        for (var i = 0; i < seconds / SnackJarGame.StepSeconds; i++) game.Step();
    }
    [Fact]
    public void DropClampsToWallsAndRejectsRapidClicks()
    {
        var game = Board();
        Assert.True(game.Drop(-100)); Assert.False(game.Drop(200));
        Assert.Equal(16, game.Pieces[0].X);
        Advance(game, 3);
        Assert.InRange(game.Pieces[0].Y, 463.9, 464);
        Assert.True(game.Drop(1000));
        Assert.Equal(379, game.Pieces[1].X);
    }
    [Fact]
    public void SnackContactsReboundAtBothModerateAndFastSpeeds()
    {
        foreach (var speed in new[] { 50.0, 240.0 })
        {
            var game = Board(new(0, 180, 250, Vx: speed), new(2, 222, 250));
            game.Step();
            var a = game.Pieces[0]; var b = game.Pieces[1];
            // A visible rebound, not merely matching velocities and remaining in contact.
            Assert.InRange(b.Vx - a.Vx, speed * 0.55, speed * 0.75);
            Assert.True(a.Vx < 0);
            Advance(game, 0.1);
            Assert.True(game.Pieces[1].X - game.Pieces[0].X > 43 + speed * 0.04);
        }
    }
    [Fact]
    public void OffCenterContactTransfersSpinButHeadOnContactDoesNot()
    {
        var glancing = Board(new(0, 180, 250, Vx: 200, Vy: 100), new(2, 222, 250));
        glancing.Step();
        Assert.All(glancing.Pieces, p => Assert.True(Math.Abs(p.AngularVelocity) > 0.1));
        Advance(glancing, 0.1);
        Assert.All(glancing.Pieces, p => Assert.True(Math.Abs(p.Angle) > 0.01));
        var headOn = Board(new(0, 180, 250, Vx: 200), new(2, 222, 250));
        headOn.Step();
        Assert.All(headOn.Pieces, p => Assert.Equal(0, p.AngularVelocity));
    }
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void FloorFrictionTurnsSlidingIntoRolling(int direction)
    {
        var game = Board(new SnackPiece(0, 200, 463, Vx: direction * 90, Vy: 150));
        game.Step();
        Assert.True(game.Pieces[0].AngularVelocity * direction > 0);
        Assert.True(Math.Abs(game.Pieces[0].Vx) < 90);
        Advance(game, 0.5);
        var piece = game.Pieces[0];
        Assert.True(piece.Angle * direction > 0);
        Assert.InRange(Math.Abs(piece.Vx - piece.AngularVelocity * 16), 0, 1);
    }
    [Fact]
    public void WallFrictionProducesSpinAndRotationSurvivesJsonSave()
    {
        var game = Board(new SnackPiece(0, 16, 200, Vx: -100, Vy: 150));
        Advance(game, 0.1);
        Assert.True(game.Pieces[0].AngularVelocity > 0);
        var json = System.Text.Json.JsonSerializer.Serialize(game.Capture());
        var saved = System.Text.Json.JsonSerializer.Deserialize<SnackJarSave>(json)!;
        var copy = new SnackJarGame(); Assert.True(copy.Restore(saved));
        Assert.Equal(game.Pieces[0].Angle, copy.Pieces[0].Angle);
        Assert.Equal(game.Pieces[0].AngularVelocity, copy.Pieces[0].AngularVelocity);
        Assert.False(copy.Restore(saved with { Pieces = [saved.Pieces[0] with { AngularVelocity = double.NaN }] }));
    }
    [Fact]
    public void LandingBouncesGentlyAndPresentationSpringSettles()
    {
        var game = Board(new SnackPiece(0, 200, 462, Vy: 400));
        game.Step();
        Assert.InRange(game.Pieces[0].Vy, -190, -150);
        Assert.True(game.Pieces[0].StretchVelocity < 0);
        Advance(game, 0.05);
        Assert.InRange(game.Pieces[0].Stretch, -0.19, -0.01);
        Assert.True(game.Pieces[0].Y < 464);
        Advance(game, 4);
        Assert.InRange(game.Pieces[0].Y, 463.9, 464);
        Assert.Equal(0, game.Pieces[0].Stretch);
        Assert.Equal(0, game.Pieces[0].StretchVelocity);
    }
    [Fact]
    public void SameSnacksMergeOnceAndUpdateBest()
    {
        var game = Board(new(0, 180, 464), new(0, 211, 464), new(0, 242, 464));
        game.Step();
        Assert.Equal(2, game.Pieces.Count);
        Assert.Equal(1, game.Pieces.Count(p => p.Level == 1));
        Assert.Equal(3, game.Score); Assert.Equal(3, game.Best);
        game.Restart(); Assert.Equal(0, game.Score); Assert.Equal(3, game.Best);
    }
    [Fact]
    public void FinalPairIsCollectedAndFreesSpace()
    {
        var game = Board(new(9, 101, 381), new(9, 298, 381));
        game.Step(); Assert.Empty(game.Pieces); Assert.Equal(66, game.Score);
    }
    [Theory]
    [InlineData(7, 45)]
    [InlineData(8, 55)]
    public void HighLevelPairsAdvanceInsteadOfDisappearing(int level, int score)
    {
        var radius = SnackJarGame.Radii[level];
        var game = Board(new(level, 200 - radius, 480 - radius), new(level, 199 + radius, 480 - radius));
        game.Step();
        Assert.Equal(level + 1, Assert.Single(game.Pieces).Level);
        Assert.Equal(score, game.Score);
        Advance(game, 3);
        Assert.InRange(game.Pieces[0].Y, 479.9 - SnackJarGame.Radii[level + 1], 480 - SnackJarGame.Radii[level + 1]);
        Assert.True(new SnackJarGame().Restore(game.Capture()));
    }
    [Fact]
    public void MixedStackSettlesWithoutPassingThroughFloor()
    {
        var game = Board(new(7, 200, 407), new(6, 200, 273), new(5, 200, 161));
        Advance(game, 8);
        Assert.False(game.GameOver);
        Assert.Equal(3, game.Pieces.Count);
        foreach (var p in game.Pieces)
        {
            Assert.InRange(p.Y, 0, SnackJarGame.Height - SnackJarGame.Radii[p.Level]);
            Assert.InRange(Math.Abs(p.Vy), 0, 12);
        }
        for (var i = 0; i < game.Pieces.Count - 1; i++)
        {
            var a = game.Pieces[i]; var b = game.Pieces[i + 1];
            Assert.True(Math.Abs(a.Y - b.Y) > SnackJarGame.Radii[a.Level] + SnackJarGame.Radii[b.Level] - 2);
        }
    }
    [Fact]
    public void OverflowHasGracePeriodAndEndsOnlyAfterPersistentPile()
    {
        var game = Board(new(7, 200, 407, Age: 3), new(6, 200, 273, Age: 3),
            new(5, 200, 161, Age: 3), new(4, 200, 68, Age: 3));
        Advance(game, 1); Assert.False(game.GameOver); Assert.True(game.Danger > 0);
        Advance(game, 2); Assert.True(game.GameOver); Assert.False(game.Drop(40));
        var snapshot = game.Capture(); Advance(game, 2); Assert.Equal(snapshot.Pieces, game.Capture().Pieces);
    }
    [Fact]
    public void FallingSnackDoesNotCauseFalseOverflow()
    {
        var game = Board(); Assert.True(game.Drop(200)); Advance(game, 4);
        Assert.False(game.GameOver); Assert.Equal(0, game.Danger);
    }
    [Fact]
    public void SnapshotRoundTripsAndInvalidSaveDoesNotModifyBoard()
    {
        var game = Board(new SnackPiece(3, 150, 300)); Advance(game, 0.5);
        var copy = new SnackJarGame(); var save = game.Capture();
        Assert.True(copy.Restore(save)); Assert.Equal(save.Pieces, copy.Capture().Pieces);
        Assert.False(copy.Restore(save with { Pieces = [new(99, 10, 10)] }));
        Assert.False(copy.Restore(save with { Pieces = [new(0, double.NaN, 10)] }));
        Assert.Equal(save.Pieces, copy.Capture().Pieces);
    }
    [Fact]
    public void RepeatedGamesStayFiniteBoundedAndEventuallyFinish()
    {
        for (var seed = 0; seed < 8; seed++)
        {
            var game = new SnackJarGame(seed); var random = new Random(seed);
            for (var turn = 0; turn < 1000 && !game.GameOver; turn++)
            {
                game.Drop(random.Next(20, 380)); Advance(game, 1);
                Assert.True(new SnackJarGame().Restore(game.Capture()));
                Assert.All(game.Pieces, p => Assert.InRange(p.Y, -480, 480 - SnackJarGame.Radii[p.Level]));
            }
            Assert.True(game.GameOver);
        }
    }
}
