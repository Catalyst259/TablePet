using System.Globalization;
using System.Windows;
using System.Windows.Media;
using TablePet.Core;

namespace TablePet.App;

/// <summary>Cached vector snacks: no image pack, per-piece controls, or animation assets.</summary>
public sealed class SnackJarVisual : FrameworkElement
{
    private static readonly Brush Ink = Brush("#754B60"), Muted = Brush("#BCA1AC"), Pink = Brush("#E5A1B5");
    private static readonly DrawingImage[] Snacks = Enumerable.Range(0, SnackJarGame.Radii.Count).Select(CreateSnack).ToArray();
    private readonly List<(double X, double Y, int Level, double Life)> _bursts = [];
    public SnackJarGame? Game { get; set; }
    public double Aim { get; set; } = 200;
    public bool Paused { get; set; }

    public static ImageSource SnackImage(int level) => Snacks[level];
    private static SolidColorBrush Brush(string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)); brush.Freeze(); return brush;
    }
    private static DrawingImage CreateSnack(int level)
    {
        var colors = new[] { "#BBA3CF", "#E8BC82", "#ED91A3", "#BAD2B0", "#D99D78", "#F2D68B", "#F0B5C6", "#FFF0E7", "#EFAEC3", "#F9D8BB" };
        var drawing = new DrawingGroup();
        using (var d = drawing.Open())
        {
            Brush body = level >= 8 ? new LinearGradientBrush(Color.FromRgb(255, 247, 234),
                (Color)ColorConverter.ConvertFromString(colors[level]), 90) : Brush(colors[level]);
            d.DrawEllipse(body, new Pen(Brush("#B98287"), 1.3), new(50, 50), 46, 46);
            d.DrawEllipse(Brush("#35FFFFFF"), null, new(35, 27), 18, 9);
            if (level == 0 || level == 2)
            {
                d.DrawEllipse(Brush("#7EA880"), null, new(44, 10), 12, 5);
                d.DrawEllipse(Brush("#96B58A"), null, new(58, 11), 10, 5);
                for (var i = 0; i < 5; i++) d.DrawEllipse(Brush("#FFF0C4"), null, new(23 + i * 13, 65 + i % 2 * 9), 2, 3);
            }
            if (level == 1)
                foreach (var p in new[] { new Point(25, 31), new Point(64, 24), new Point(78, 52), new Point(36, 77), new Point(63, 75) })
                    d.DrawEllipse(Brush("#AC785D"), null, p, 4, 4);
            if (level == 3)
            {
                d.DrawRoundedRectangle(Brush("#FFF5E7"), null, new(8, 43, 84, 12), 5, 5);
                d.DrawLine(new Pen(Brush("#91AD89"), 2), new(12, 42), new(88, 42));
            }
            if (level == 4)
            {
                d.DrawEllipse(Brush("#F3BDCE"), null, new(50, 45), 37, 32);
                d.DrawEllipse(Brush("#FFF9F7"), new Pen(Brush("#D99D78"), 3), new(50, 38), 11, 10);
                for (var i = 0; i < 6; i++) d.DrawLine(new Pen(i % 2 == 0 ? Brush("#FFF3C4") : Brush("#A67EAE"), 3), new(22 + i * 10, 59 + i % 2 * 9), new(25 + i * 10, 55 + i % 2 * 9));
            }
            if (level is >= 5 and <= 7)
            {
                d.DrawRoundedRectangle(level == 5 ? Brush("#BA815E") : Brushes.White, null, new(18, 20, 64, 18), 9, 9);
                if (level >= 6)
                {
                    d.DrawEllipse(Brush("#E7859F"), null, new(50, 18), 10, 12);
                    d.DrawEllipse(Brush("#93AF86"), null, new(54, 7), 7, 3);
                }
                if (level == 7) d.DrawEllipse(Brush("#F8DCE3"), null, new(50, 72), 20, 9);
            }
            if (level >= 8) DrawCelebrationSnack(d, level);
            // Small faces keep every snack legible without relying on emoji fonts.
            d.DrawEllipse(Ink, null, new(38, 50), 2.5, 3.5);
            d.DrawEllipse(Ink, null, new(62, 50), 2.5, 3.5);
            if (level >= 8)
            {
                d.DrawEllipse(Brushes.White, null, new(37.3, 48.8), 0.8, 1);
                d.DrawEllipse(Brushes.White, null, new(61.3, 48.8), 0.8, 1);
            }
            d.DrawEllipse(Brush("#70E6829E"), null, new(29, 57), 6, 3);
            d.DrawEllipse(Brush("#70E6829E"), null, new(71, 57), 6, 3);
            d.DrawLine(new Pen(Ink, 1.5), new(46, 57), new(50, 59));
            d.DrawLine(new Pen(Ink, 1.5), new(50, 59), new(54, 57));
        }
        drawing.Freeze(); var image = new DrawingImage(drawing); image.Freeze(); return image;
    }

    private static void DrawCelebrationSnack(DrawingContext d, int level)
    {
        var gold = Brush("#D8AF68"); var cream = Brush("#FFF9E9");
        // Shared piping and pearl trim from the original ninth and tenth tier artwork.
        d.DrawEllipse(null, new Pen(gold, 1), new(50, 50), 41, 41);
        d.DrawRoundedRectangle(Brush("#CF87A6"), null, new(18, 68, 64, 9), 4, 4);
        d.DrawRoundedRectangle(cream, null, new(20, 71, 60, 3), 1.5, 1.5);
        for (var i = 0; i < 9; i++)
            d.DrawEllipse(cream, new Pen(Brush("#E8D1AD"), 0.4), new(22 + i * 7, 80 - Math.Abs(4 - i) * 1.3), 2.2, 2.2);
        if (level == 8)
        {
            d.DrawRoundedRectangle(cream, null, new(18, 29, 64, 9), 4, 4);
            d.DrawGeometry(Brush("#F6D990"), new Pen(gold, 1.2),
                Geometry.Parse("M 31,27 L 28,13 L 39,19 L 50,7 L 61,19 L 72,13 L 69,27 Z"));
            d.DrawRoundedRectangle(gold, null, new(31,26,38,4), 2, 2);
            foreach (var x in new[] { 29.0, 50, 71 }) d.DrawEllipse(cream, new Pen(gold, 0.7), new(x, x == 50 ? 7 : 13), 2, 2);
            Berry(d, 50, 22, 4.5);
            d.DrawEllipse(Brush("#F9E7C0"), null, new(25, 43), 2, 2);
            d.DrawEllipse(Brush("#F9E7C0"), null, new(75, 43), 2, 2);
        }
        else
        {
            d.DrawRoundedRectangle(Brush("#F2B3B8"), new Pen(gold, 0.7), new(22, 24, 56, 13), 5, 5);
            d.DrawRoundedRectangle(Brush("#FFE7D5"), new Pen(gold, 0.7), new(34, 13, 32, 12), 4, 4);
            d.DrawRoundedRectangle(cream, null, new(22, 23, 56, 5), 2.5, 2.5);
            d.DrawRoundedRectangle(cream, null, new(34, 12, 32, 5), 2.5, 2.5);
            Berry(d, 28, 26, 4); Berry(d, 72, 26, 4);
            d.DrawLine(new Pen(gold, 1.2), new(50, 14), new(50, 7));
            Star(d, 50, 7, 6, Brush("#F6D990"), gold);
            Star(d, 16, 44, 4, cream, gold); Star(d, 84, 44, 4, cream, gold);
            d.DrawGeometry(Brush("#EB9DAB"), null, Geometry.Parse("M 50,69 C 32,57 31,77 50,70 C 69,77 68,57 50,69 Z"));
            d.DrawEllipse(cream, new Pen(gold, 0.6), new(50, 69), 2.4, 2.4);
        }
    }
    private static void Berry(DrawingContext d, double x, double y, double size)
    {
        d.DrawEllipse(Brush("#DB7896"), null, new(x, y), size, size * 1.15);
        d.DrawEllipse(Brush("#92AF91"), null, new(x + 1, y - size), size * 0.7, size * 0.3);
        d.DrawEllipse(Brush("#FFFFFF"), null, new(x - size * 0.3, y - size * 0.35), size * 0.16, size * 0.3);
        foreach (var offset in new[] { -0.4, 0.1, 0.5 })
            d.DrawEllipse(Brush("#FFF0CE"), null, new(x + offset * size, y + size * 0.4), size * 0.09, size * 0.13);
    }
    private static void Star(DrawingContext d, double x, double y, double radius, Brush fill, Brush outline)
    {
        var shape = new StreamGeometry();
        using (var c = shape.Open())
        {
            for (var i = 0; i < 10; i++)
            {
                var angle = -Math.PI / 2 + i * Math.PI / 5;
                var r = i % 2 == 0 ? radius : radius * 0.46;
                var p = new Point(x + Math.Cos(angle) * r, y + Math.Sin(angle) * r);
                if (i == 0) c.BeginFigure(p, true, true); else c.LineTo(p, true, false);
            }
        }
        d.DrawGeometry(fill, new Pen(outline, 0.7), shape);
    }

    public void Burst(double x, double y, int level)
    {
        if (_bursts.Count < 30) _bursts.Add((x, y, level, 0.65));
    }
    public void Advance(double seconds)
    {
        for (var i = _bursts.Count - 1; i >= 0; i--)
        {
            var p = _bursts[i];
            if (p.Life <= seconds) _bursts.RemoveAt(i);
            else _bursts[i] = (p.X, p.Y, p.Level, p.Life - seconds);
        }
    }
    public void ClearEffects() => _bursts.Clear();
    protected override void OnRender(DrawingContext d)
    {
        base.OnRender(d);
        if (Game is not { } game) return;
        d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 440, 510));
        d.PushTransform(new TranslateTransform(20, 10));
        d.DrawRoundedRectangle(Brush("#FFFEFB"), new Pen(Brush("#E8CBD5"), 3), new(0, 0, 400, 480), 22, 22);
        var line = new Pen(game.Danger > 0 ? Brush("#CB6B86") : Brush("#E6CDD5"), 1.5) { DashStyle = DashStyles.Dash };
        d.DrawLine(line, new(12, SnackJarGame.DangerLine), new(388, SnackJarGame.DangerLine));
        Text(d, game.Danger > 0 ? $"快满啦 · {Math.Max(1, (int)Math.Ceiling(2 - game.Danger))}" : "满罐线", 16, 83, 11, Muted);
        d.PushClip(new RectangleGeometry(new Rect(1, 1, 398, 478), 20, 20));
        if (game.Pieces.Count == 0)
        {
            Text(d, "给小猫攒一罐甜甜的", 122, 277, 15, Muted);
            Text(d, "移动鼠标选位置，点一下投放", 109, 306, 12, Muted);
        }
        foreach (var piece in game.Pieces)
        {
            var r = SnackJarGame.Radii[piece.Level];
            var rx = r * (1 - piece.Stretch * 0.65);
            var ry = r * (1 + piece.Stretch);
            // Keep the softened silhouette inside the jar, including when it expands near a wall.
            var cx = Math.Clamp(piece.X, rx, SnackJarGame.Width - rx);
            var cy = Math.Min(piece.Y, SnackJarGame.Height - ry);
            d.PushTransform(new TranslateTransform(cx, cy));
            d.PushTransform(new ScaleTransform(rx / r, ry / r));
            d.PushTransform(new RotateTransform(piece.Angle * 180 / Math.PI));
            d.DrawImage(Snacks[piece.Level], new(-r, -r, r * 2, r * 2));
            d.Pop(); d.Pop(); d.Pop();
        }
        if (!game.GameOver && !Paused)
        {
            var r = SnackJarGame.Radii[game.Current]; var x = Math.Clamp(Aim, r, 400 - r);
            d.DrawLine(new Pen(Brush("#70D5B1C0"), 1) { DashStyle = DashStyles.Dot }, new(x, 38 + r), new(x, 477));
            d.PushOpacity(game.Cooldown > 0 ? 0.3 : 0.8);
            d.DrawImage(Snacks[game.Current], new(x - r, 38 - r, r * 2, r * 2)); d.Pop();
        }
        foreach (var p in _bursts)
        {
            d.PushOpacity(p.Life / 0.65);
            d.DrawEllipse(null, new Pen(Pink, 3), new(p.X, p.Y), 20 + (0.65 - p.Life) * 70, 20 + (0.65 - p.Life) * 70);
            Text(d, p.Level == SnackJarGame.Radii.Count ? "甜蜜收集！" : "+" + ((p.Level + 1) * (p.Level + 2) / 2), p.X - 12, p.Y - 30 - (0.65 - p.Life) * 45, 17, Ink);
            d.Pop();
        }
        d.Pop(); d.Pop();
    }
    private void Text(DrawingContext d, string value, double x, double y, double size, Brush color) =>
        d.DrawText(new FormattedText(value, CultureInfo.CurrentCulture, FlowDirection.LeftToRight,
            new Typeface("Microsoft YaHei UI"), size, color, VisualTreeHelper.GetDpi(this).PixelsPerDip), new(x, y));
}
