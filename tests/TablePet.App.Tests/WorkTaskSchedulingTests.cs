using TablePet.App.Services;
using Xunit;

namespace TablePet.App.Tests;

public sealed class WorkTaskSchedulingTests
{
    [Fact]
    public void OnlyOneRegisteredTaskCanStartUntilCurrentTaskIsCancelled()
    {
        using var data = new TestDirectory();
        var tasks = new WorkTaskService(data.FilePath("settings.json"));
        var first = tasks.Add("第一项", DateTimeOffset.Now, 60000);
        var second = tasks.Add("第二项", DateTimeOffset.Now, 60000);
        Assert.True(tasks.TryStart(first.Id));
        Assert.False(tasks.TryStart(second.Id));
        Assert.Throws<InvalidOperationException>(() => tasks.SetState(second.Id, RegisteredWorkState.Active));
        Assert.Single(tasks.Tasks, task => task.State == RegisteredWorkState.Active);
        tasks.SetState(first.Id, RegisteredWorkState.Cancelled);
        Assert.True(tasks.TryStart(second.Id));
    }

    [Fact]
    public void InterruptedSessionDoesNotLeaveAnActiveTaskLockAfterRestart()
    {
        using var data = new TestDirectory();
        var path = data.FilePath("settings.json");
        var tasks = new WorkTaskService(path);
        var first = tasks.Add("中断的工作", DateTimeOffset.Now, 60000);
        Assert.True(tasks.TryStart(first.Id));
        var restored = new WorkTaskService(path);
        Assert.False(restored.HasActiveTask);
        Assert.Equal(RegisteredWorkState.Expired, restored.Tasks.Single().State);
        var next = restored.Add("新的工作", DateTimeOffset.Now, 60000);
        Assert.True(restored.TryStart(next.Id));
    }
}
