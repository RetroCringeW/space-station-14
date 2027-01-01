// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Billiards;

/// <summary>Stores the selected shot power on the item, not on its holder or the table.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class AdjustableShotPowerComponent : Component
{
    public const int LevelCount = 5;

    /// <summary>One-based level, expressed as a fraction of the item's maximum shot speed.</summary>
    [DataField, AutoNetworkedField]
    public int Level = 4;

    /// <summary>Whether the holder needs the item's two-handed grip to change its power.</summary>
    [DataField, AutoNetworkedField]
    public bool RequiresWield;
}
