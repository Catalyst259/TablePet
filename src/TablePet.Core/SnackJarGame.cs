namespace TablePet.Core;

public sealed record SnackPiece(int Level, double X, double Y, double Vx = 0, double Vy = 0, double Age = 0)
{
    // Radians, positive clockwise in screen coordinates. Missing fields in old saves default to zero.
    public double Angle { get; init; }
    public double AngularVelocity { get; init; }
    // Transient presentation spring; never changes the collision radius or saved progress.
    [System.Text.Json.Serialization.JsonIgnore]
    public double Stretch { get; init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public double StretchVelocity { get; init; }
}
public sealed record SnackJarSave(int Version, int Score, int Best, int Current, int Next,
    bool GameOver, double Danger, double Cooldown, SnackPiece[] Pieces);

/// <summary>Small fixed-step circle solver. No renderer, clock, or external physics runtime.</summary>
public sealed class SnackJarGame
{
    public const double Width = 400, Height = 480, DangerLine = 76, StepSeconds = 1.0 / 120;
    public static IReadOnlyList<double> Radii { get; } = Array.AsReadOnly<double>([16, 21, 27, 34, 42, 51, 61, 73, 86, 99]);
    public static IReadOnlyList<string> Names { get; } = Array.AsReadOnly<string>(["莓果糖", "小饼干", "草莓", "马卡龙", "甜甜圈", "布丁", "奶油蛋糕", "草莓大福", "皇冠草莓慕斯", "星愿草莓庆典蛋糕"]);
    private readonly Random _random;
    private readonly List<SnackPiece> _pieces = [];
    private readonly IReadOnlyList<SnackPiece> _view;
    public IReadOnlyList<SnackPiece> Pieces => _view;
    public int Score { get; private set; }
    public int Best { get; private set; }
    public int Current { get; private set; }
    public int Next { get; private set; }
    public bool GameOver { get; private set; }
    public double Danger { get; private set; }
    public double Cooldown { get; private set; }
    public event Action<double, double, int>? Merged;

    public SnackJarGame(int? seed = null)
    {
        _random = seed is { } value ? new Random(value) : new Random();
        _view = _pieces.AsReadOnly();
        Restart();
    }

    public void Restart()
    {
        _pieces.Clear(); Score = 0; Danger = 0; Cooldown = 0; GameOver = false;
        Current = _random.Next(4); Next = _random.Next(4);
    }

    public bool Drop(double x)
    {
        if (GameOver || Cooldown > 0 || !double.IsFinite(x)) return false;
        var radius = Radii[Current];
        x = Math.Clamp(x, radius, Width - radius);
        // Never insert a new circle inside the pile, even during the overflow grace period.
        if (_pieces.Any(p => Math.Pow(p.X - x, 2) + Math.Pow(p.Y - 38, 2) < Math.Pow(Radii[p.Level] + radius, 2))) return false;
        _pieces.Add(new(Current, x, 38));
        Current = Next; Next = _random.Next(4); Cooldown = 0.5;
        return true;
    }

    public void Step()
    {
        if (GameOver) return;
        Cooldown = Math.Max(0, Cooldown - StepSeconds);
        for (var i = 0; i < _pieces.Count; i++)
        {
            var p = _pieces[i];
            var vx = p.Vx * 0.998;
            var vy = Math.Min(p.Vy + 800 * StepSeconds, 650);
            var spin = p.AngularVelocity * 0.997;
            var springVelocity = p.StretchVelocity + (-240 * p.Stretch - 14 * p.StretchVelocity) * StepSeconds;
            var stretch = Math.Clamp(p.Stretch + springVelocity * StepSeconds, -0.19, 0.12);
            if (Math.Abs(stretch) < 0.0005 && Math.Abs(springVelocity) < 0.005)
                stretch = springVelocity = 0;
            _pieces[i] = p with { X = p.X + vx * StepSeconds, Y = p.Y + vy * StepSeconds,
                Vx = vx, Vy = vy, Age = p.Age + StepSeconds,
                Angle = Math.IEEERemainder(p.Angle + spin * StepSeconds, Math.Tau), AngularVelocity = spin,
                Stretch = stretch, StretchVelocity = springVelocity };
        }
        for (var iteration = 0; iteration < 8; iteration++)
        {
            for (var i = 0; i < _pieces.Count; i++)
            for (var j = i + 1; j < _pieces.Count; j++)
            {
                var a = _pieces[i]; var b = _pieces[j];
                var dx = b.X - a.X; var dy = b.Y - a.Y;
                var sum = Radii[a.Level] + Radii[b.Level];
                var distanceSquared = dx * dx + dy * dy;
                if (distanceSquared > sum * sum) continue;
                if (a.Level == b.Level)
                {
                    var level = a.Level + 1;
                    var x = (a.X + b.X) / 2; var y = (a.Y + b.Y) / 2;
                    _pieces.RemoveAt(j); _pieces.RemoveAt(i);
                    // Two final snacks are collected, freeing room for an endless relaxed run.
                    if (level < Radii.Count)
                        _pieces.Add(new(level, x, y, (a.Vx + b.Vx) / 2, (a.Vy + b.Vy) / 2, Math.Min(a.Age, b.Age))
                            { Stretch = -0.17, StretchVelocity = 0.5, Angle = a.Angle,
                                AngularVelocity = (a.AngularVelocity + b.AngularVelocity) / 2 });
                    Score += (level + 1) * (level + 2) / 2;
                    Best = Math.Max(Best, Score);
                    Merged?.Invoke(x, y, level);
                    i--; break;
                }
                var distance = Math.Sqrt(distanceSquared);
                var nx = distance > 0.0001 ? dx / distance : 1;
                var ny = distance > 0.0001 ? dy / distance : 0;
                var ma = Radii[a.Level] * Radii[a.Level];
                var mb = Radii[b.Level] * Radii[b.Level];
                var wa = mb / (ma + mb); var wb = 1 - wa;
                var overlap = Math.Max(0, sum - distance - 0.01);
                var closing = (b.Vx - a.Vx) * nx + (b.Vy - a.Vy) * ny;
                // Snack-to-snack contacts are softer and bouncier than the jar. Keep only
                // near-resting contacts inelastic; ordinary nudges should visibly separate.
                var impulse = closing < 0 ? -closing * (closing < -30 ? 1.62 : 1) : 0;
                var squeeze = closing < -45 ? Math.Min(3.5, -closing / 110) : 0;
                // Contact-point slip includes spin. Solid disks have I = m*r²/2, hence
                // the tangential effective mass is one third of the normal effective mass.
                var tx = -ny; var ty = nx;
                var slip = (b.Vx - a.Vx) * tx + (b.Vy - a.Vy) * ty
                    - a.AngularVelocity * Radii[a.Level] - b.AngularVelocity * Radii[b.Level];
                var friction = Math.Clamp(-slip / 3, -0.35 * impulse, 0.35 * impulse);
                _pieces[i] = a with { X = a.X - nx * overlap * wa, Y = a.Y - ny * overlap * wa,
                    Vx = a.Vx - (impulse * nx + friction * tx) * wa, Vy = a.Vy - (impulse * ny + friction * ty) * wa,
                    AngularVelocity = a.AngularVelocity - 2 * friction * wa / Radii[a.Level],
                    StretchVelocity = Math.Max(-3.5, a.StretchVelocity - squeeze * wa) };
                _pieces[j] = b with { X = b.X + nx * overlap * wb, Y = b.Y + ny * overlap * wb,
                    Vx = b.Vx + (impulse * nx + friction * tx) * wb, Vy = b.Vy + (impulse * ny + friction * ty) * wb,
                    AngularVelocity = b.AngularVelocity - 2 * friction * wb / Radii[b.Level],
                    StretchVelocity = Math.Max(-3.5, b.StretchVelocity - squeeze * wb) };
            }
            for (var i = 0; i < _pieces.Count; i++)
            {
                var p = _pieces[i]; var r = Radii[p.Level];
                if (p.X < r) p = WallContact(p with { X = r }, 1, 0, 0.32);
                if (p.X > Width - r) p = WallContact(p with { X = Width - r }, -1, 0, 0.32);
                if (p.Y > Height - r)
                {
                    var impact = p.Vy;
                    p = WallContact(p with { Y = Height - r }, 0, -1, 0.42);
                    if (impact > 90) p = p with { StretchVelocity = Math.Max(-3.5, p.StretchVelocity - Math.Min(3.2, impact / 160)) };
                }
                _pieces[i] = p;
            }
        }
        // Ignore newly falling pieces; the pile must exceed the line continuously for two seconds.
        var overflow = _pieces.Any(p => p.Age > 1.5 && p.Y - Radii[p.Level] < DangerLine);
        Danger = overflow ? Danger + StepSeconds : 0;
        GameOver = Danger >= 2;
    }

    private static SnackPiece WallContact(SnackPiece p, double nx, double ny, double restitution)
    {
        var normalSpeed = p.Vx * nx + p.Vy * ny;
        if (normalSpeed >= 0) return p;
        var impulse = -normalSpeed * (normalSpeed < -65 ? 1 + restitution : 1);
        var tx = -ny; var ty = nx; var r = Radii[p.Level];
        var slip = p.Vx * tx + p.Vy * ty - p.AngularVelocity * r;
        var friction = Math.Clamp(-slip / 3, -0.4 * impulse, 0.4 * impulse);
        return p with { Vx = p.Vx + impulse * nx + friction * tx,
            Vy = p.Vy + impulse * ny + friction * ty,
            AngularVelocity = p.AngularVelocity - 2 * friction / r };
    }

    public SnackJarSave Capture() => new(1, Score, Best, Current, Next, GameOver, Danger, Cooldown, _pieces.ToArray());

    public bool Restore(SnackJarSave? save)
    {
        if (save is null || save.Version != 1 || save.Score < 0 || save.Best < save.Score ||
            save.Current is < 0 or > 3 || save.Next is < 0 or > 3 ||
            !double.IsFinite(save.Danger) || save.Danger is < 0 or > 2.1 ||
            !double.IsFinite(save.Cooldown) || save.Cooldown is < 0 or > 0.51 ||
            save.Pieces is null || save.Pieces.Length > 200 || save.Pieces.Any(p => p is null ||
                p.Level < 0 || p.Level >= Radii.Count || !double.IsFinite(p.X) || !double.IsFinite(p.Y) ||
                !double.IsFinite(p.Vx) || !double.IsFinite(p.Vy) || !double.IsFinite(p.Age) ||
                !double.IsFinite(p.Angle) || !double.IsFinite(p.AngularVelocity) ||
                Math.Abs(p.Angle) > Math.Tau || Math.Abs(p.AngularVelocity) > 250 ||
                p.X < Radii[p.Level] || p.X > Width - Radii[p.Level] || p.Y < -Height || p.Y > Height ||
                Math.Abs(p.Vx) > 2000 || Math.Abs(p.Vy) > 2000 || p.Age < 0)) return false;
        _pieces.Clear(); _pieces.AddRange(save.Pieces);
        Score = save.Score; Best = save.Best; Current = save.Current; Next = save.Next;
        GameOver = save.GameOver; Danger = save.Danger; Cooldown = save.Cooldown;
        return true;
    }
}
