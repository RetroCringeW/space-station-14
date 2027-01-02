// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Audio;

namespace Content.Server.SS220.Billiards;

/// <summary>
/// A physical billiard ball; only the white cue ball can receive a cue stroke.
/// </summary>
[RegisterComponent]
public sealed partial class BilliardBallComponent : Component
{
    /// <summary>Zero identifies the cue ball; one through fifteen identify object balls.</summary>
    [DataField]
    public int Number = -1;

    public bool CueBall => Number == 0;

    [DataField]
    public SoundSpecifier BallImpactSound = new SoundPathSpecifier("/Audio/Effects/glass_knock.ogg");

    [DataField]
    public SoundSpecifier CushionImpactSound = new SoundPathSpecifier("/Audio/Effects/Footsteps/wood1.ogg");

    [DataField]
    public SoundSpecifier PocketSound = new SoundPathSpecifier("/Audio/Items/Dice/dice1.ogg");

    public TimeSpan NextImpactSound;
}
