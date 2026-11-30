using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using TablePet.Core;

namespace TablePet.App;

public partial class PetWindow
{
    private bool _signResting;
    private bool _signFlipping;
    private Rect _signClipBounds;
    private ImageSource? _workingSignArt;
    private ImageSource? _restingSignArt;

    private void UpdateWorkSign()
    {
        if (WorkSign is null) return;
        var visible = _behavior.WorkPhase != WorkPhase.None &&
            (_behavior.WorkPropsOpacity > 0 || _behavior.IsWorkResting);
        WorkSign.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (!visible) return;
        // Split the authored foreground at its existing sign. No second floating window.
        if (WorkSignArt.Source is null && _assets.Clips.TryGetValue("work_props", out var props))
        {
            var source = _assets.Image(props.Frames[0].File);
            var crop = WorkSignArtwork.Working(source);
            WorkSign.Clip = WorkSignArtwork.FrameGeometry;
            _workingSignArt = crop;
            _restingSignArt = WorkSignArtwork.Resting(crop);
            WorkSignArt.Source = crop;
        }
        var bounds = new Rect(0, 0, Width, Height);
        if (bounds != _signClipBounds)
        {
            _signClipBounds = bounds;
            var outline = WorkSignArtwork.FrameGeometry.Clone();
            outline.Transform = new MatrixTransform(Width / 512, 0, 0, Height / 512,
                335 * Width / 512, 422 * Height / 512);
            WorkPropsImage.Clip = new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(bounds), outline);
        }
        WorkSign.Opacity = _behavior.IsWorkResting ? 1 : _behavior.WorkPropsOpacity;
        WorkSign.ToolTip = _behavior.IsWorkResting ? "继续工作" : "休息一下";
        if (!_signFlipping && _signResting != _behavior.IsWorkResting)
        {
            _signFlipping = true;
            var closing = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(110));
            closing.Completed += (_, _) =>
            {
                _signResting = _behavior.IsWorkResting;
                WorkSignArt.Source = _signResting ? _restingSignArt : _workingSignArt;
                var opening = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(110));
                opening.Completed += (_, _) => _signFlipping = false;
                WorkSignFlip.BeginAnimation(ScaleTransform.ScaleXProperty, opening);
            };
            WorkSignFlip.BeginAnimation(ScaleTransform.ScaleXProperty, closing);
        }
    }

    private void WorkSign_Down(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (WorkPromptActive || _settings.Current.ClickThrough || _systemPaused || _signFlipping) return;
        EndPointer(cancel: true);
        _interaction.Cancel();
        WorkSign.CaptureMouse();
    }

    private void WorkSign_Up(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        if (!WorkSign.IsMouseCaptured) return;
        WorkSign.ReleaseMouseCapture();
        if (WorkPromptActive || !WorkSign.IsMouseOver || _settings.Current.ClickThrough || _systemPaused) return;
        _behavior.ToggleResting();
        _companion?.SynchronizeContext();
        UpdateRenderingSubscription();
    }
}
