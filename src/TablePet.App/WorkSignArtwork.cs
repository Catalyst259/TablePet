using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TablePet.App;

/// <summary>Preserves the authored sign frame, feet and shared “ing” lettering exactly.</summary>
internal static class WorkSignArtwork
{
    internal static readonly Rect LetterReplacement = new(19, 27, 60, 29);
    // The rectangular source crop also contains a sliver of the laptop at top left.
    // Keep that sliver in the laptop layer instead of carrying it into Resting.
    internal static Geometry FrameGeometry { get; } = CreateFrameGeometry();

    private static Geometry CreateFrameGeometry()
    {
        var shape = Geometry.Parse("M10,0 L145,0 L145,90 L0,90 L0,38 Z");
        shape.Freeze();
        return shape;
    }

    internal static BitmapSource Working(BitmapSource props)
    {
        var scaleX = props.PixelWidth / 512d;
        var scaleY = props.PixelHeight / 512d;
        var crop = new CroppedBitmap(props, new Int32Rect((int)(335 * scaleX), (int)(422 * scaleY),
            (int)(145 * scaleX), (int)(90 * scaleY)));
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.PushClip(FrameGeometry);
            context.DrawImage(crop, new Rect(0,0,145,90));
            context.Pop();
        }
        var image = new RenderTargetBitmap(145,90,96,96,PixelFormats.Pbgra32);
        image.Render(visual); image.Freeze();
        return image;
    }

    internal static ImageSource Resting(BitmapSource working)
    {
        var drawing = new DrawingGroup();
        using (var context = drawing.Open())
        {
            context.DrawImage(working, new Rect(0, 0, 145, 90));
            // Reuse clean cream paper above the lettering; never paint over the frame.
            var scaleX = working.PixelWidth / 145d;
            var scaleY = working.PixelHeight / 90d;
            var paper = new CroppedBitmap(working, new Int32Rect((int)(19 * scaleX), (int)(19 * scaleY),
                (int)(60 * scaleX), Math.Max(1, (int)(7 * scaleY))));
            context.PushClip(new RectangleGeometry(LetterReplacement));
            context.DrawImage(paper, LetterReplacement);
            // Authored at the same 512px canvas as Working: 3.7px round strokes,
            // the same cap height, baseline and slant. Original “ing” stays untouched.
            var ink = new SolidColorBrush(Color.FromRgb(43, 14, 2));
            var pen = new Pen(ink, 3.7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            foreach (var path in new[]
            {
                "M22,49 L25,32 C28,30 37,30 36,36 C35,41 29,41 24,41 M28,41 L35,49",
                "M42,43 C54,44 52,36 46,38 C39,40 39,51 48,49 L51,47",
                "M65,38 C59,35 54,40 58,43 L62,44 C68,47 61,53 55,48",
                "M73,32 L70,46 Q69,52 76,48 M68,38 L78,37"
            }) context.DrawGeometry(null, pen, Geometry.Parse(path));
            context.Pop();
        }
        drawing.Freeze();
        // Rasterize at the source artwork's resolution so both words use the same
        // filtering when the small sign is scaled on a desktop with any DPI.
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen()) context.DrawDrawing(drawing);
        var image = new RenderTargetBitmap(145, 90, 96, 96, PixelFormats.Pbgra32);
        image.Render(visual);
        image.Freeze();
        return image;
    }
}
