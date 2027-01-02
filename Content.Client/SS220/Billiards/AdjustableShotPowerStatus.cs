// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Items.UI;
using Content.Client.Stylesheets;
using Content.Shared.SS220.Billiards;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.SS220.Billiards;

/// <summary>Uses the standard item status panel; scrolling doesn't stack text popups in the world.</summary>
public sealed class AdjustableShotPowerStatus : PollingItemStatusControl<int>
{
    private readonly AdjustableShotPowerComponent _power;
    private readonly Label _label = new() { StyleClasses = { StyleClass.ItemStatus } };

    public AdjustableShotPowerStatus(AdjustableShotPowerComponent power)
    {
        _power = power;
        AddChild(_label);
    }

    protected override int PollData() =>
        (int) MathF.Round(AdjustableShotPowerSystem.GetPowerFraction(_power) * 100f);

    protected override void Update(in int percent)
    {
        _label.Text = Loc.GetString("ss220-billiards-shot-power", ("percent", percent));
    }
}
