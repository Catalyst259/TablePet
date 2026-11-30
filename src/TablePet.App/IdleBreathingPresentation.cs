using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TablePet.Core;

namespace TablePet.App;

/// <summary>Moves the resting body as one shape, blending to pinned forepaws and ground contact.</summary>
internal sealed class IdleBreathingPresentation(IClock clock)
{
    private double _lastTime = clock.PreciseMilliseconds;
    private double _phaseMs, _envelope;
    private bool _paused;
    private BitmapSource? _source;
    private WriteableBitmap? _output;
    private byte[] _pixels = [], _rendered = [];
    private double[] _weights = [];
    private double _renderedLift = double.NaN;

    internal double Lift { get; private set; }
    internal bool NeedsRendering { get; private set; }

    internal void Update(bool active, bool paused)
    {
        var now = clock.PreciseMilliseconds;
        var delta = paused || _paused ? 0 : Math.Max(0, now - _lastTime);
        _lastTime = now;
        _paused = paused;
        if (!paused)
        {
            _envelope = Math.Clamp(_envelope + (active ? delta : -delta) / 250, 0, 1);
            _phaseMs = active || _envelope > 0 ? (_phaseMs + delta) % 3600 : 0;
            Lift = 2.5 * (1 - Math.Cos(2 * Math.PI * _phaseMs / 3600)) * Smooth(_envelope);
        }
        NeedsRendering = !paused && (active || _envelope > 0);
    }

    // Coordinates refer to the authored 512px resting canvas, not the window or fallback portrait.
    // Keep each paw's full interior fixed. Outside their soft attachment regions the head,
    // ears, ornaments, chest and rear body share the same translation, with no face stretching.
    internal static double BodyWeight(double x, double y)
    {
        static double Paw(double x, double y, double cx, double cy, double rx) =>
            Smooth((Math.Sqrt(Math.Pow((x - cx) / rx, 2) + Math.Pow((y - cy) / 30, 2)) - 1) / .7);
        return Math.Min(Paw(x, y, 160, 445, 46), Paw(x, y, 269, 447, 50))
            * Smooth((474 - y) / 24);
    }

    private static double Smooth(double value)
    {
        var t = Math.Clamp(value, 0, 1);
        return t * t * (3 - 2 * t);
    }

    internal double SourceY(double x, double y) => y + Lift / 512 * BodyWeight(x * 512, y * 512);

    internal BitmapSource Render(BitmapSource source)
    {
        if (Lift == 0) return source;
        var changed = !ReferenceEquals(source, _source);
        var width = source.PixelWidth;
        var height = source.PixelHeight;
        if (_output is null || _output.PixelWidth != width || _output.PixelHeight != height)
        {
            _output = new WriteableBitmap(width, height, source.DpiX, source.DpiY, PixelFormats.Pbgra32, null);
            _pixels = new byte[width * height * 4];
            _rendered = new byte[_pixels.Length];
            _weights = new double[width * height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                    _weights[y * width + x] = BodyWeight(x * 512d / width, y * 512d / height) * height / 512;
            changed = true;
        }
        if (changed)
        {
            // Premultiplied interpolation keeps translucent fur edges free of dark halos.
            var premultiplied = source.Format == PixelFormats.Pbgra32 ? source :
                new FormatConvertedBitmap(source, PixelFormats.Pbgra32, null, 0);
            premultiplied.CopyPixels(_pixels, width * 4, 0);
            _source = source;
        }
        if (!changed && Lift == _renderedLift) return _output;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = y * width + x;
                var sy = Math.Min(height - 1, y + Lift * _weights[pixel]);
                var row = (int)sy;
                var fraction = (int)Math.Round((sy - row) * 256);
                var a = (row * width + x) * 4;
                var b = (Math.Min(height - 1, row + 1) * width + x) * 4;
                for (var channel = 0; channel < 4; channel++)
                    _rendered[pixel * 4 + channel] = (byte)((_pixels[a + channel] * (256 - fraction)
                        + _pixels[b + channel] * fraction + 128) >> 8);
            }
        }
        _output.WritePixels(new Int32Rect(0, 0, width, height), _rendered, width * 4, 0);
        _renderedLift = Lift;
        return _output;
    }
}
