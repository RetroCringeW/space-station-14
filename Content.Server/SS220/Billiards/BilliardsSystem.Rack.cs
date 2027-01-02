// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Billiards;

public sealed partial class BilliardsSystem
{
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

        var objectBallCount = slots.Length - 1;
        var balls = new List<EntityUid>(slots.Length);
        GetFeltBalls(table, balls);
        foreach (var ball in tray.ContainedEntities)
        {
            if (HasComp<BilliardBallComponent>(ball))
                balls.Add(ball);
        }

        if (balls.Count != slots.Length)
        {
            Notify(user, "ss220-billiards-rack-count", ("maxNumber", objectBallCount));
            return;
        }

        var numberedBalls = new Dictionary<int, EntityUid>(slots.Length);
        foreach (var ball in balls)
        {
            if (TerminatingOrDeleted(ball) || !TryComp<BilliardBallComponent>(ball, out var component) ||
                !TryComp<PhysicsComponent>(ball, out var body) || Transform(ball).Anchored)
            {
                Notify(user, "ss220-billiards-rack-blocked");
                return;
            }

            if (!tray.Contains(ball) && body.LinearVelocity.LengthSquared() > RestSpeed * RestSpeed)
            {
                Notify(user, "ss220-billiards-wait");
                return;
            }

            if (tray.Contains(ball) && !_containers.CanRemove(ball, tray))
            {
                Notify(user, "ss220-billiards-rack-blocked");
                return;
            }

            if (component.Number < 0 || component.Number > objectBallCount ||
                !numberedBalls.TryAdd(component.Number, ball))
            {
                Notify(user, "ss220-billiards-rack-count", ("maxNumber", objectBallCount));
                return;
            }
        }

        // The range and uniqueness checks guarantee one of each configured ball and one cue ball.
        DebugTools.Assert(numberedBalls.Count == slots.Length);

        // Validate the whole operation before removing any ball from the tray.
        var destinations = new EntityCoordinates[slots.Length];
        for (var i = 0; i < slots.Length; i++)
        {
            var position = _transform.ToMapCoordinates(new EntityCoordinates(table, TableCentre + slots[i].Offset));
            if (!OnFelt(table, position, BallPlacementInset))
            {
                Notify(user, "ss220-billiards-rack-blocked");
                return;
            }

            foreach (var other in _lookup.GetEntitiesInRange<BilliardBallComponent>(position, BallDiameter, LookupFlags.Dynamic))
            {
                if (balls.Contains(other.Owner) || _containers.IsEntityInContainer(other.Owner) ||
                    Transform(other).GridUid != grid)
                    continue;
                if (Vector2.DistanceSquared(_transform.GetWorldPosition(other.Owner), position.Position) < BallDiameter * BallDiameter)
                {
                    Notify(user, "ss220-billiards-rack-blocked");
                    return;
                }
            }

            destinations[i] = _transform.ToCoordinates(grid, position);
        }

        for (var i = 0; i < slots.Length; i++)
        {
            var ball = numberedBalls[slots[i].Number];
            if (tray.Contains(ball))
            {
                // CanRemove was checked for every ball above. Commit without a second
                // cancellable attempt, so one veto cannot leave half the rack moved.
                var removed = _containers.Remove(ball, tray, force: true, destination: destinations[i]);
                DebugTools.Assert(removed);
            }
            else
                _transform.SetCoordinates(ball, destinations[i]);

            _physics.SetLinearVelocity(ball, Vector2.Zero);
            _physics.SetAngularVelocity(ball, 0f);
        }

        Notify(user, "ss220-billiards-rack-ready");
    }
}
