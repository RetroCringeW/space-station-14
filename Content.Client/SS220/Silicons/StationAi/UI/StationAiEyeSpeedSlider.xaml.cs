// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Resources;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.XAML;

namespace Content.Client.SS220.Silicons.StationAi.UI;

public sealed partial class StationAiEyeSpeedSlider : Slider
{
    [Dependency] private IResourceCache _resourceCache = default!;

    public string ScaleTexture { get; set; } = default!;
    public string PointerTexture { get; set; } = default!;
    public Color SelectedColor { get; set; }
    public float IdleOpacity { get; set; }

    private readonly float _scaleWidth;

    public event Action<float>? SpeedSelected;
    public event Action<int>? SpeedStepRequested;

    public StationAiEyeSpeedSlider()
    {
        RobustXamlLoader.Load(this);
        IoCManager.InjectDependencies(this);
        var scale = _resourceCache.GetTexture(ScaleTexture);
        var pointer = _resourceCache.GetTexture(PointerTexture);
        SetSize = scale.Size;
        _scaleWidth = scale.Width;
        _grabber.MinWidth = pointer.Width;
        BackgroundStyleBoxOverride = new StyleBoxTexture { Texture = scale };
        FillStyleBoxOverride = new StyleBoxEmpty();
        ForegroundStyleBoxOverride = new StyleBoxEmpty();
        GrabberStyleBoxOverride = new StyleBoxTexture { Texture = pointer };
        AddSpeedLabel();

        Modulate = Color.White.WithAlpha(IdleOpacity);
        OnMouseEntered += _ => Modulate = Color.White;
        OnMouseExited += _ => Modulate = Color.White.WithAlpha(IdleOpacity);
        OnReleased += _ => SpeedSelected?.Invoke(Value);
    }

    /// <summary>
    /// Adjusts the slider to the eye's projected width in UI units while keeping the end ticks aligned.
    /// </summary>
    public void SetEyeWidth(float width)
    {
        var pointerWidth = _grabber.MinWidth;
        // Slider reserves half the pointer at each end of the track.
        width += pointerWidth;
        if (SetWidth == width)
            return;

        SetWidth = width;
        // Keep the outer ticks aligned with the fixed-width pointer at both ends.
        var inset = pointerWidth / 2 * (_scaleWidth - width) / (_scaleWidth - pointerWidth);
        LayoutContainer.SetMarginLeft(_backgroundPanel, inset);
        LayoutContainer.SetMarginRight(_backgroundPanel, -inset);
    }

    private void AddSpeedLabel()
    {
        var label = new Label
        {
            Text = Value.ToString("0"),
            FontOverride = _resourceCache.GetFont("/Fonts/RobotoMono/RobotoMono-Regular.ttf", 10),
            FontColorOverride = SelectedColor,
        };

        // Let the number follow the pointer without changing its width or the slider's hit area.
        _grabber.AddChild(new LayoutContainer { InheritChildMeasure = false, Children = { label } });
        LayoutContainer.SetAnchorPreset(label, LayoutContainer.LayoutPreset.CenterBottom);
        LayoutContainer.SetGrowHorizontal(label, LayoutContainer.GrowDirection.Both);
        OnValueChanged += slider => label.Text = slider.Value.ToString("0");
    }

    protected override void MouseWheel(GUIMouseWheelEventArgs args)
    {
        args.Handle();
        if (Grabbed || args.Delta.Y == 0)
            return;

        SpeedStepRequested?.Invoke(Math.Sign(args.Delta.Y));
    }
}
