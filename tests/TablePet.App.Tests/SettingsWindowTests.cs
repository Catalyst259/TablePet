using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TablePet.App.Services;
using TablePet.Core;
using Xunit;

namespace TablePet.App.Tests;

public sealed class SettingsWindowTests
{
    [Fact]
    public void ChangingDisplayOptionsPreservesAdvancedTimingPreferences() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var service = new SettingsService(directory.FilePath("settings.json"));
        var original = new PetSettings
        {
            BlinkMinMs = 4321, BlinkMaxMs = 9876, HoldMs = 1234,
            CooldownMs = 567, HoverDwellMs = 234, SleepAfterMs = 76543,
            WorkDurationMs = 1234567, BreakDurationMs = 76543
        };
        service.Update(original, saveImmediately: true);
        var window = new SettingsWindow(service, new DrawingImage());
        try
        {
            var topmost = (CheckBox)window.FindName("AlwaysTop");
            topmost.IsChecked = false;
            topmost.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Assert.Equal(original with { Topmost = false }, service.Current);
            Assert.True(service.Flush());
            using var restarted = new SettingsService(service.SettingsPath);
            Assert.Equal(service.Current, restarted.Load());
        }
        finally { window.Close(); }
    });

    [Fact]
    public void RemovedCompanionModeSectionDoesNotChangeStoredPreferences() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var service = new SettingsService(directory.FilePath("settings.json"));
        var original = new PetSettings { Mode = CompanionMode.Work, WorkDurationMs = 1, BreakDurationMs = 1234567, AutoSleep = false };
        service.Update(original);
        var window = new SettingsWindow(service, new DrawingImage());
        try
        {
            Assert.Null(window.FindName("DailyMode"));
            Assert.Null(window.FindName("WorkMode"));
            Assert.Null(window.FindName("WorkMinutes"));
            Assert.Null(window.FindName("SleepOptions"));
            typeof(SettingsWindow).GetMethod("Done_Click", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                .Invoke(window, [window, new RoutedEventArgs()]);
            Assert.Equal(original, service.Current);
        }
        finally { window.Close(); }
    });
}
