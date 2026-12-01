using System.Text.Json;

namespace TablePet.Core;

public enum AmbientSpeechMode { None, Awake, Sleep }
public sealed record AmbientLine(string Id, string Stage, string Mode, string Text, string? MemoryId);

/// <summary>Independent wall-clock cadence. Missed or blocked slots are discarded, never queued.</summary>
public sealed class AmbientSpeech
{
    public static IReadOnlyList<AmbientLine> Lines { get; } = Load();
    private readonly Func<int, int> _next;
    private AmbientSpeechMode _mode;
    private long _due;
    private long _lastTick;
    private readonly Dictionary<AmbientSpeechMode, string> _lastLine = new();

    public AmbientSpeech(Func<int, int>? next = null) => _next = next ?? Random.Shared.Next;

    public string? Tick(long now, AmbientSpeechMode mode, bool canSpeak, string stage, IReadOnlySet<string> memories)
    {
        var interval = mode == AmbientSpeechMode.Sleep ? 10000 : 7500;
        if (mode != _mode || now < _lastTick)
        {
            _mode = mode;
            _due = now + interval;
        }
        _lastTick = now;
        if (mode == AmbientSpeechMode.None || now < _due) return null;
        _due = now + interval;
        if (!canSpeak || _next(4) != 0) return null;
        var rank = CompanionshipRules.StageRank(stage);
        if (rank > 0 && _next(2) == 1) rank--;
        var selectedStage = CompanionshipRules.Stages[rank].Id;
        var candidates = Lines.Where(line => line.Mode == mode.ToString() && line.Stage == selectedStage &&
            (line.MemoryId is null || memories.Contains(line.MemoryId))).ToArray();
        var alternatives = candidates.Where(line => line.Id != _lastLine.GetValueOrDefault(mode)).ToArray();
        if (alternatives.Length > 0) candidates = alternatives;
        if (candidates.Length == 0) return null;
        var selected = candidates[_next(candidates.Length)];
        _lastLine[mode] = selected.Id;
        return selected.Text;
    }

    private static IReadOnlyList<AmbientLine> Load()
    {
        using var stream = typeof(AmbientSpeech).Assembly.GetManifestResourceStream("TablePet.Core.Companionship.ambient-content.zh-CN.json")!;
        var lines = JsonSerializer.Deserialize<AmbientLine[]>(stream)!;
        if (lines.Length != 48 || lines.Select(l => l.Id).Distinct().Count() != lines.Length ||
            lines.Any(l => string.IsNullOrWhiteSpace(l.Text) ||
                !CompanionshipRules.Stages.Any(s => s.Id == l.Stage) || l.Mode is not ("Awake" or "Sleep") ||
                (l.MemoryId is not null && !CompanionshipRules.MemoryIds.Contains(l.MemoryId))))
            throw new InvalidDataException("Invalid ambient speech catalog.");
        return Array.AsReadOnly(lines);
    }
}
