using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace TablePet.App.Services;

public enum RegisteredWorkState { Scheduled, Ready, Active, Expired, Cancelled, Completed }
public sealed record RegisteredWork(Guid Id, string Name, DateTimeOffset StartsAt, int DurationMs, RegisteredWorkState State);

public sealed class WorkTaskService
{
    private readonly string _path;
    private readonly JsonSerializerOptions _options = new() { WriteIndented = true };
    public List<RegisteredWork> Tasks { get; private set; }
    public bool HasActiveTask => Tasks.Exists(task => task.State == RegisteredWorkState.Active);
    public event Action? Changed;
    public WorkTaskService(string settingsPath)
    {
        _path = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, "work-tasks.json");
        try { Tasks = JsonSerializer.Deserialize<List<RegisteredWork>>(File.ReadAllText(_path)) ?? []; }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { Tasks = []; }
        var changed = false;
        for (var i = 0; i < Tasks.Count; i++)
            if (Tasks[i].State == RegisteredWorkState.Active ||
                (Tasks[i].State is RegisteredWorkState.Scheduled or RegisteredWorkState.Ready && Tasks[i].StartsAt <= DateTimeOffset.Now))
            { Tasks[i] = Tasks[i] with { State = RegisteredWorkState.Expired }; changed = true; }
        if (changed) Save();
    }
    public RegisteredWork Add(string name, DateTimeOffset startsAt, int durationMs)
    {
        var task = new RegisteredWork(Guid.NewGuid(), name.Trim(), startsAt, durationMs,
            startsAt <= DateTimeOffset.Now ? RegisteredWorkState.Ready : RegisteredWorkState.Scheduled);
        Tasks.Insert(0, task); Save(); return task;
    }
    public bool TryStart(Guid id)
    {
        if (HasActiveTask) return false;
        var index = Tasks.FindIndex(task => task.Id == id && task.State == RegisteredWorkState.Ready);
        if (index < 0) return false;
        var previous = Tasks[index];
        Tasks[index] = previous with { State = RegisteredWorkState.Active };
        try { Save(); }
        catch { Tasks[index] = previous; throw; }
        return true;
    }
    public void SetState(Guid id, RegisteredWorkState state)
    {
        if (state == RegisteredWorkState.Active)
        {
            if (!TryStart(id)) throw new InvalidOperationException("已有任务进行中，或该任务不能开始。");
            return;
        }
        var i = Tasks.FindIndex(t => t.Id == id);
        if (i < 0) return;
        Tasks[i] = Tasks[i] with { State = state };
        Save();
    }
    public void Refresh()
    {
        var changed = false;
        for (var i = 0; i < Tasks.Count; i++)
            if (Tasks[i].State == RegisteredWorkState.Scheduled && Tasks[i].StartsAt <= DateTimeOffset.Now)
            { Tasks[i] = Tasks[i] with { State = RegisteredWorkState.Ready }; changed = true; }
        if (changed) Save();
    }
    private void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(Tasks, _options));
        File.Move(temp, _path, true); Changed?.Invoke();
    }
}
