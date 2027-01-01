// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Billiards;

/// <summary>
/// A cue aimed by clicking a point on the felt.
/// </summary>
[RegisterComponent]
public sealed partial class BilliardCueComponent : Component
{
    /// <summary>Maximum launch speed in tiles per second.</summary>
    [DataField]
    public float ShotSpeed = 2.4f;
}
