// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.GameStates;

namespace Content.Shared.SS220.Silicons.StationAi;

[RegisterComponent, NetworkedComponent]
public sealed partial class StationAiEyeSpeedComponent : Component
{
    /// <summary>
    /// Lowest base flight speed the station AI can select for its remote eye.
    /// </summary>
    [DataField(required: true)]
    public float MinSpeed;

    /// <summary>
    /// Highest base flight speed the station AI can select for its remote eye.
    /// </summary>
    [DataField(required: true)]
    public float MaxSpeed;

    /// <summary>
    /// The selected base flight speed the server restores when the AI gets a new eye.
    /// Null uses the eye prototype's speed.
    /// </summary>
    [DataField]
    public float? Speed;
}
