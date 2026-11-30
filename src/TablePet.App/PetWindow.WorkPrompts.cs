using TablePet.App.Services;

namespace TablePet.App;

public partial class PetWindow
{
    private bool WorkPromptActive => _workStartReminder is not null || _workReminder is not null;
    private string? WorkPromptText => (_workReminder ?? _workStartReminder)?.MessageText;

    private void SyncWorkPromptLock()
    {
        if (WorkPromptActive)
        {
            EndPointer(cancel: true);
            _interaction.Cancel();
            if (WorkSign.IsMouseCaptured) WorkSign.ReleaseMouseCapture();
            if (ContextMenu is { IsOpen: true }) ContextMenu.IsOpen = false;
        }
        _behavior.SetSuspended(_hidden || _systemPaused || WorkPromptActive);
        ResetBaseline();
        UpdateRenderingSubscription();
    }

    private void UpdateWorkPrompts()
    {
        if (_workTasks is null) return;
        var canStart = !_workTasks.HasActiveTask && _behavior.CanStartScheduledWork;
        if (_promptTaskId is { } prompted && (!canStart ||
            !_workTasks.Tasks.Any(task => task.Id == prompted && task.State == RegisteredWorkState.Ready)))
            DismissStartReminder();

        var promptWasActive = WorkPromptActive;
        if (canStart && _workStartReminder is null && _behavior.CanShowWorkStartPrompt &&
            !_pointerHeld && !_interaction.HasPendingClick)
        {
            var task = _workTasks.Tasks.Where(task => task.State == RegisteredWorkState.Ready)
                .OrderBy(task => task.StartsAt).FirstOrDefault();
            if (task is not null)
            {
                _promptTaskId = task.Id;
                _workStartReminder = WorkReminderWindow.ForStart(task.Name, () => StartTask(task), () => CancelTask(task));
                _workStartReminder.Owner = this;
            }
        }

        if (_behavior.FinishOffered && _activeTaskId is not null)
        {
            _workReminder ??= new WorkReminderWindow(() =>
            {
                _workReminder = null;
                SyncWorkPromptLock();
                _behavior.EndScheduledWork();
                if (_activeTaskId is { } id) _workTasks.SetState(id, RegisteredWorkState.Completed);
                _activeTaskId = null;
                _workReminder = null;
                UpdateRenderingSubscription();
            }) { Owner = this };
        }
        else
        {
            _workReminder?.Dismiss();
            _workReminder = null;
        }

        if (WorkPromptActive != promptWasActive) SyncWorkPromptLock();
        if (_workStartReminder is { IsVisible: false } start) start.Show();
        if (_workReminder is { IsVisible: false } finish) finish.Show();
    }

    private void DismissStartReminder()
    {
        _workStartReminder?.Dismiss();
        _workStartReminder = null;
        _promptTaskId = null;
        SyncWorkPromptLock();
    }
}
