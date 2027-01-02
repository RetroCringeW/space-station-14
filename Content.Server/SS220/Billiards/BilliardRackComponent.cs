// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

namespace Content.Server.SS220.Billiards;

[RegisterComponent]
public sealed partial class BilliardRackComponent : Component
{
    /// <summary>Number of complete rows in the triangle, not counting the cue ball.</summary>
    [DataField(required: true)]
    public int RowCount;

    /// <summary>Object ball numbers from the apex to the base, left to right within each row.</summary>
    [DataField(required: true)]
    public int[] BallOrder = [];

    /// <summary>Table-local Y of the cue ball, in tiles from the centre of the felt.</summary>
    [DataField(required: true)]
    public float CueBallY;

    /// <summary>Table-local Y of the triangle's tip, in tiles from the centre of the felt.</summary>
    [DataField(required: true)]
    public float ApexY;

    /// <summary>Clearance between neighbouring object balls, in tiles.</summary>
    [DataField]
    public float BallGap;
}
