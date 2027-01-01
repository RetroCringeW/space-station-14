// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Utility;

namespace Content.Server.SS220.Billiards;

public sealed partial class BilliardsSystem
{
    private const float RackSpacing = BallDiameter + 0.004f;

    // Positions are relative to the felt centre, with the triangle's apex facing the cue ball.
    private static readonly Vector2[] RackOffsets =
    [
        new(0f, 0.64f),
        new(0f, -0.48f),
        new(-RackSpacing / 2f, -0.48f - RackSpacing * 0.8660254f),
        new(RackSpacing / 2f, -0.48f - RackSpacing * 0.8660254f),
        new(-RackSpacing, -0.48f - RackSpacing * 1.7320508f),
        new(0f, -0.48f - RackSpacing * 1.7320508f),
        new(RackSpacing, -0.48f - RackSpacing * 1.7320508f)
    ];

    private void RackBalls(EntityUid table, EntityUid user)
    {
        if (Transform(table).GridUid is not { } grid || !_containers.TryGetContainer(table, ReturnId, out var tray))
            return;

        var balls = new List<EntityUid>(ObjectBallCount + 1);
        GetFeltBalls(table, balls);
        foreach (var ball in tray.ContainedEntities)
        {
            if (HasComp<BilliardBallComponent>(ball))
                balls.Add(ball);
        }

        if (balls.Count != ObjectBallCount + 1)
        {
            Notify(user, "ss220-billiards-rack-count");
            return;
        }

        EntityUid? white = null;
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

            if (!component.CueBall)
                continue;

            if (white != null)
            {
                Notify(user, "ss220-billiards-rack-count");
                return;
            }

            white = ball;
        }

        if (white is not { } cueBall)
        {
            Notify(user, "ss220-billiards-rack-count");
            return;
        }

        balls.Remove(cueBall);
        balls.Sort();
        balls.Insert(0, cueBall);

        // Validate the whole operation before removing any ball from the tray.
        var destinations = new EntityCoordinates[RackOffsets.Length];
        for (var i = 0; i < RackOffsets.Length; i++)
        {
            var position = _transform.ToMapCoordinates(new EntityCoordinates(table, TableCentre + RackOffsets[i]));
            if (!OnFelt(table, position, 0.2f))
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

        for (var i = 0; i < balls.Count; i++)
        {
            var ball = balls[i];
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
