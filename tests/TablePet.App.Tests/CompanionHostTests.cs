using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using TablePet.App.Services;
using TablePet.Core;
using Xunit;

namespace TablePet.App.Tests;

public sealed class CompanionHostTests
{
    [Fact]
    public void RightClickOpensRadialMenuAndCanReopenAfterClosing() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var settings = new SettingsService(directory.FilePath("settings.json"));
        var pet = new PetWindow(settings, new AssetCatalog(FindAssets()), directory.FilePath("companion.json"));
        try
        {
            for (var i = 0; i < 2; i++)
            {
                pet.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(
                    System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Right)
                    { RoutedEvent = System.Windows.UIElement.MouseRightButtonUpEvent });
                var menu = pet.ContextMenu;
                Assert.NotNull(menu);
                Assert.True(menu.IsOpen);
                menu.ApplyTemplate();
                menu.UpdateLayout();
                var presenter = Assert.IsType<System.Windows.Controls.ContentPresenter>(VisualTreeHelper.GetChild(menu, 0));
                var dial = Assert.IsType<RadialMenuView>(presenter.Content);
                Assert.False(Field<bool>(pet, "_hidden"));
                dial.CloseButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.False(menu.IsOpen);
            }
        }
        finally
        {
            if (pet.ContextMenu is { } menu) menu.IsOpen = false;
            Field<CompanionSession>(pet, "_companion").Dispose();
            Field<PlatformService>(pet, "_platform").Dispose();
            typeof(PetWindow).GetField("_closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pet, true);
            pet.Close();
        }
    });

    private static T Field<T>(object owner, string name) =>
        (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;

    [Fact]
    public void PollingWithoutAWorkPromptDoesNotDiscardDragMovement() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var settings = new SettingsService(directory.FilePath("settings.json"));
        var pet = new PetWindow(settings, new AssetCatalog(FindAssets()), directory.FilePath("companion.json"));
        try
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
            typeof(PetWindow).GetField("_ready", flags)!.SetValue(pet, true);
            typeof(PetWindow).GetField("_workTasks", flags)!.SetValue(pet, new WorkTaskService(settings.SettingsPath));
            typeof(PetWindow).GetField("_lastPointer", flags)!.SetValue(pet, new Point(100, 100));

            var input = Field<InteractionService>(pet, "_interaction");
            input.PointerDown(0, 0, hit: true);

            typeof(PetWindow).GetMethod("UpdateWorkPrompts", flags)!.Invoke(pet, null);

            // Replay the sample seen by the poll. Even if the real cursor changes during
            // the test, a baseline reset would cause this sample to be treated as stationary.
            var sample = Field<Point>(pet, "_lastPointer");
            var dpi = VisualTreeHelper.GetDpi(pet);
            Assert.Equal(InteractionSignal.BeginDrag, input.UpdatePointer(sample.X / dpi.DpiScaleX, sample.Y / dpi.DpiScaleY, hit: true));
        }
        finally
        {
            Field<CompanionSession>(pet, "_companion").Dispose();
            Field<PlatformService>(pet, "_platform").Dispose();
            typeof(PetWindow).GetField("_closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pet, true);
            pet.Close();
        }
    });

    [Fact]
    public void HiddenClickThroughCatCanOpenOnePanelWithoutBecomingVisible() => Sta.Run(() =>
    {
        using var directory = new TestDirectory();
        using var settings = new SettingsService(directory.FilePath("settings.json"));
        settings.Update(new PetSettings { ClickThrough = true, AutoSleep = false });
        var assets = new AssetCatalog(FindAssets());
        var pet = new PetWindow(settings, assets, directory.FilePath("companion.json"));
        var session = Field<CompanionSession>(pet, "_companion");
        try
        {
            // Exercise the actual hide command while keeping the pet itself offscreen during the test.
            typeof(PetWindow).GetMethod("ToggleVisible", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(pet, null);
            Assert.True(Field<bool>(pet, "_hidden"));
            pet.OpenCompanion();
            var panel = Field<CompanionWindow>(pet, "_companionWindow");
            Assert.True(panel.IsVisible);
            Assert.False(pet.IsVisible);
            Assert.False(session.Engine.Context.IsVisible);
            Assert.True(session.Engine.HasActiveWindow);
            Assert.True(settings.Current.ClickThrough);
            panel.WindowState = WindowState.Minimized;

            pet.OpenCompanion();
            Assert.Same(panel, Field<CompanionWindow>(pet, "_companionWindow"));
            Assert.Equal(WindowState.Normal, panel.WindowState);
            Assert.False(pet.IsVisible);
            Assert.True(Field<bool>(pet, "_hidden"));
            Assert.Equal(0, session.State.TotalPoints);
            panel.Close();
            Assert.Null(Field<CompanionWindow?>(pet, "_companionWindow"));
        }
        finally
        {
            Field<CompanionWindow?>(pet, "_companionWindow")?.Close();
            session.Dispose();
            Field<PlatformService>(pet, "_platform").Dispose();
            typeof(PetWindow).GetField("_closing", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(pet, true);
            pet.Close();
        }
    });

    private static string FindAssets()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            var candidate = Path.Combine(directory.FullName, "assets", "strawberry-cat");
            if (File.Exists(Path.Combine(candidate, "manifest.json"))) return candidate;
        }
        throw new DirectoryNotFoundException("Production strawberry-cat assets are unavailable.");
    }
}
