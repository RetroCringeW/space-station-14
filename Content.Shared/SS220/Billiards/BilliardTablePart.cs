// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Billiards;

// Keys for the five required slots in the accelerator-style assembly blueprint.
[Serializable, NetSerializable]
public enum BilliardTablePart : byte
{
    NorthWest,
    NorthEast,
    OppositeRail,
    SouthWest,
    SouthEast
}
