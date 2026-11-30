using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Xunit;

namespace TablePet.App.Tests;

public sealed class WorkSignArtworkTests
{
    [Fact]
    public void RestingChangesOnlyFirstFourLettersAndPreservesFrameAndTransparency() => Sta.Run(() =>
    {
        var assets = new AssetCatalog(Path.Combine(AppContext.BaseDirectory, "Assets", "strawberry-cat"));
        assets.CacheForSize(512, 1);
        var props = assets.Image(assets.Clips["work_props"].Frames[0].File);
        var working = WorkSignArtwork.Working(props);
        var resting = WorkSignArtwork.Resting(working);
        byte[] Pixels(ImageSource image)
        {
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen()) context.DrawImage(image, new Rect(0,0,145,90));
            var bitmap = new RenderTargetBitmap(145,90,96,96,PixelFormats.Pbgra32); bitmap.Render(visual);
            var bytes = new byte[145*90*4]; bitmap.CopyPixels(bytes,145*4,0); return bytes;
        }
        var original = Pixels(working); var modified = Pixels(resting);
        Assert.Equal(0, original[(5 * 145 + 2) * 4 + 3]);
        var changed = 0;
        for (var y = 0; y < 90; y++)
        for (var x = 0; x < 145; x++)
        {
            var offset = (y*145+x)*4;
            Assert.Equal(original[offset+3], modified[offset+3]);
            if (!WorkSignArtwork.LetterReplacement.Contains(new Point(x+.5,y+.5)))
                for (var channel = 0; channel < 4; channel++) Assert.Equal(original[offset+channel], modified[offset+channel]);
            else if (original[offset] != modified[offset]) changed++;
        }
        Assert.True(changed > 100);
        if (Environment.GetEnvironmentVariable("TABLEPET_WORK_FIX_EVIDENCE") is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
            var visual = new DrawingVisual();
            using (var context = visual.RenderOpen())
            {
                context.DrawRectangle(new SolidColorBrush(Color.FromRgb(255,249,247)), null, new Rect(0,0,1220,400));
                context.DrawImage(working, new Rect(20,20,580,360));
                context.DrawImage(resting, new Rect(620,20,580,360));
            }
            var bitmap = new RenderTargetBitmap(1220,400,96,96,PixelFormats.Pbgra32); bitmap.Render(visual);
            var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory,"sign-comparison.png")); encoder.Save(file);
        }
    });
}
