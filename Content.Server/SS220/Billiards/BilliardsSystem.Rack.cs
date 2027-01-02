// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Billiards;

public sealed partial class BilliardsSystem
{
    private void RackBalls(EntityUid table, EntityUid user, Entity<BilliardRackComponent> rack)
    {
        if (Transform(table).GridUid is not { } grid || !_containers.TryGetContainer(table, ReturnId, out var tray))
            return;

        if (!TryBuildRackSlots(rack.Comp, out var slots))
        {
            Log.Error($"Invalid billiard rack layout on {ToPrettyString(rack.Owner)}.");
            Notify(user, "ss220-billiards-rack-blocked");
            return;
        }

        if (!TryCollectRackBalls(table, grid, user, tray, slots.Length, out var ballsByNumber, out var attachedBallPositions))
            return;

        if (!TryPlanRackPlacement(table, grid, slots, ballsByNumber, attachedBallPositions, out var placements))
        {
            Notify(user, "ss220-billiards-rack-blocked");
            return;
        }

        ApplyRackPlacement(tray, placements);
        Notify(user, "ss220-billiards-rack-ready");
    }

    private static bool TryBuildRackSlots(BilliardRackComponent rack, out (int Number, Vector2 Offset)[] slots)
    {
        slots = [];
        var objectBallCount = rack.RowCount * (rack.RowCount + 1L) / 2;
        if (rack.RowCount <= 0 || rack.BallOrder.Length != objectBallCount ||
            !float.IsFinite(rack.BallGap) || rack.BallGap < 0f ||
            !float.IsFinite(rack.CueBallY) || !float.IsFinite(rack.ApexY) || rack.ApexY - rack.CueBallY < BallDiameter)
            return false;

        slots = new (int, Vector2)[rack.BallOrder.Length + 1];
        slots[0] = (0, new Vector2(0f, rack.CueBallY));
        var spacing = BallDiameter + rack.BallGap;
        var rowHeight = spacing * (MathF.Sqrt(3f) / 2f);
        var seen = new bool[slots.Length];
        var slot = 1;
        for (var row = 0; row < rack.RowCount; row++)
        {
            var y = rack.ApexY + row * rowHeight;
            for (var column = 0; column <= row; column++, slot++)
            {
                var number = rack.BallOrder[slot - 1];
                if (number < 1 || number >= slots.Length || seen[number])
                    return false;

                seen[number] = true;
                var x = (column - row / 2f) * spacing;
                if (!float.IsFinite(x) || !float.IsFinite(y))
                    return false;

                slots[slot] = (number, new Vector2(x, y));
            }
        }

        return true;
    }

    private bool TryCollectRackBalls(
        EntityUid table,
        EntityUid grid,
        EntityUid user,
        BaseContainer tray,
        int ballCount,
        out Dictionary<int, EntityUid> ballsByNumber,
        out List<Vector2> attachedBallPositions)
    {
        var objectBallCount = ballCount - 1;
        var balls = new List<Entity<BilliardBallComponent>>(ballCount);
        ballsByNumber = new Dictionary<int, EntityUid>(ballCount);
        attachedBallPositions = [];
        foreach (var ball in GetFeltBalls(table, grid))
        {
            if (Transform(ball).ParentUid == grid)
                balls.Add(ball);
            else
                attachedBallPositions.Add(_transform.GetWorldPosition(ball));
        }

        foreach (var ball in tray.ContainedEntities)
        {
            if (TryComp<BilliardBallComponent>(ball, out var component))
                balls.Add((ball, component));
        }

        if (balls.Count != ballCount)
        {
            Notify(user, "ss220-billiards-rack-count", ("maxNumber", objectBallCount));
            return false;
        }

        foreach (var ball in balls)
        {
            if (TerminatingOrDeleted(ball) || !TryComp<PhysicsComponent>(ball, out var body) || Transform(ball).Anchored)
            {
                Notify(user, "ss220-billiards-rack-blocked");
                return false;
            }

            var inTray = tray.Contains(ball);
            if (!inTray && body.LinearVelocity.LengthSquared() > RestSpeed * RestSpeed)
            {
                Notify(user, "ss220-billiards-wait");
                return false;
            }

            if (inTray && !_containers.CanRemove(ball, tray))
            {
                Notify(user, "ss220-billiards-rack-blocked");
                return false;
            }

            var number = ball.Comp.Number;
            if (number < 0 || number > objectBallCount || !ballsByNumber.TryAdd(number, ball.Owner))
            {
                Notify(user, "ss220-billiards-rack-count", ("maxNumber", objectBallCount));
                return false;
            }
        }

        // The range and uniqueness checks guarantee one of each configured ball and one cue ball.
        DebugTools.Assert(ballsByNumber.Count == ballCount);
        return true;
    }

    private bool TryPlanRackPlacement(
        EntityUid table,
        EntityUid grid,
        (int Number, Vector2 Offset)[] slots,
        Dictionary<int, EntityUid> ballsByNumber,
        List<Vector2> attachedBallPositions,
        out (EntityUid Ball, EntityCoordinates Destination)[] placements)
    {
        placements = new (EntityUid, EntityCoordinates)[slots.Length];
        for (var i = 0; i < slots.Length; i++)
        {
            var (number, offset) = slots[i];
            if (!IsWithinFeltBounds(offset, BallPlacementInset))
                return false;

            var position = _transform.ToMapCoordinates(new EntityCoordinates(table, TableCentre + offset));
            foreach (var attachedPosition in attachedBallPositions)
            {
                if (Vector2.DistanceSquared(attachedPosition, position.Position) < BallDiameter * BallDiameter)
                    return false;
            }

            placements[i] = (ballsByNumber[number], _transform.ToCoordinates(grid, position));
        }

        return true;
    }

    private void ApplyRackPlacement(BaseContainer tray, (EntityUid Ball, EntityCoordinates Destination)[] placements)
    {
        foreach (var (ball, destination) in placements)
        {
            if (tray.Contains(ball))
            {
                // CanRemove was checked for every ball above. Commit without a second
                // cancellable attempt, so one veto cannot leave half the rack moved.
                var removed = _containers.Remove(ball, tray, force: true, destination: destination);
                DebugTools.Assert(removed);
            }
            else
                _transform.SetCoordinates(ball, destination);

            _physics.SetLinearVelocity(ball, Vector2.Zero);
            _physics.SetAngularVelocity(ball, 0f);
        }
    }
}
