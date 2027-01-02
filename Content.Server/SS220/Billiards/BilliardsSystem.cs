// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Content.Server.Machines.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Machines.Components;
using Content.Shared.Popups;
using Content.Shared.SS220.Billiards;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server.SS220.Billiards;

public sealed partial class BilliardsSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MultipartMachineSystem _machines = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AdjustableShotPowerSystem _shotPower = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IGameTiming _timing = default!;

    private const string ReturnId = "billiard-return";
    private const string PocketId = "pocket";
    private const float BallDiameter = 0.125f;
    private const float BallPlacementInset = 0.2f;
    private const float RestSpeed = 0.08f;
    // The master is the middle of the left side, not the centre of the footprint.
    private static readonly Vector2 TableCentre = new(0.5f, 0f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BilliardSectionComponent, StartCollideEvent>(OnPocket);
        SubscribeLocalEvent<BilliardSectionComponent, InteractUsingEvent>(OnUseSection);
        SubscribeLocalEvent<BilliardSectionComponent, InteractHandEvent>(OnTakeBall);
        SubscribeLocalEvent<BilliardCueComponent, AfterInteractEvent>(OnAim);
        InitializeBilliardAudio();
    }

    private bool TryGetTable(EntityUid section, out EntityUid table)
    {
        table = section;
        if (TryComp<MultipartMachinePartComponent>(section, out var part))
        {
            if (part.Master is not { } master)
                return false;

            table = master;
        }

        if (TerminatingOrDeleted(table) || !Transform(table).Anchored
            || !TryComp<MultipartMachineComponent>(table, out var machine))
            return false;

        // A section might also be deleted by admin tools without being unwrenched first.
        _machines.Rescan((table, machine));
        return _machines.IsAssembled((table, machine)) &&
               (section == table || _machines.HasPartEntity((table, machine), section));
    }

    private void OnPocket(Entity<BilliardSectionComponent> ent, ref StartCollideEvent args)
    {
        if (args.OurFixtureId != PocketId || !HasComp<BilliardBallComponent>(args.OtherEntity) ||
            _containers.IsEntityInContainer(args.OtherEntity) || !TryGetTable(ent, out var table) ||
            !_containers.TryGetContainer(table, ReturnId, out var tray))
            return;

        // The existing ball is retained in the master's tray, not deleted or duplicated.
        if (!_containers.Insert(args.OtherEntity, tray))
            return;

        PlayPocketSound(args.OtherEntity, ent.Owner);
    }

    private void OnTakeBall(Entity<BilliardSectionComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || !_containers.TryGetContainer(ent, ReturnId, out var tray))
            return;

        args.Handled = true;
        if (tray.ContainedEntities.Count == 0)
        {
            Notify(args.User, "ss220-billiards-tray-empty");
            return;
        }

        _hands.TryPickupAnyHand(args.User, tray.ContainedEntities[0]);
    }

    private void OnUseSection(Entity<BilliardSectionComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryComp<BilliardCueComponent>(args.Used, out var cue))
        {
            args.Handled = true;
            TryShoot(ent, args.User, args.ClickLocation, (args.Used, cue));
            return;
        }

        if (!TryComp<BilliardRackComponent>(args.Used, out var rack) && !HasComp<BilliardBallComponent>(args.Used))
            return;

        args.Handled = true;
        if (!TryGetTable(ent, out var table))
        {
            Notify(args.User, "ss220-billiards-incomplete");
            return;
        }

        var spot = _transform.ToMapCoordinates(args.ClickLocation);
        if (rack != null)
        {
            if (_hands.IsHolding(args.User, args.Used) && OnFelt(table, spot) &&
                _interaction.InRangeUnobstructed(args.User, args.ClickLocation))
                RackBalls(table, args.User, (args.Used, rack));

            return;
        }

        if (!OnFelt(table, spot, BallPlacementInset) || !_interaction.InRangeUnobstructed(args.User, args.ClickLocation))
        {
            Notify(args.User, "ss220-billiards-place-on-felt");
            return;
        }

        // Never drop a second ball inside an existing ball, even if the latter is asleep.
        foreach (var other in _lookup.GetEntitiesInRange<BilliardBallComponent>(spot, BallDiameter, LookupFlags.Dynamic))
        {
            if (Transform(other).ParentUid == Transform(table).GridUid &&
                Vector2.DistanceSquared(_transform.GetWorldPosition(other), spot.Position) <= BallDiameter * BallDiameter)
            {
                Notify(args.User, "ss220-billiards-place-on-felt");
                return;
            }
        }

        if (!_hands.TryDrop(args.User, args.Used, args.ClickLocation))
            return;

        // A normal item drop is clamped to the player's feet/reach. Placement on this
        // table instead uses the already validated felt position on the actual grid.
        var grid = Transform(table).GridUid!.Value;
        _transform.SetCoordinates(args.Used, _transform.ToCoordinates(grid, spot));
        _physics.SetLinearVelocity(args.Used, Vector2.Zero);
        _physics.SetAngularVelocity(args.Used, 0f);
    }

    private void OnAim(Entity<BilliardCueComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        // The crosshair can land on an object ball instead of the turf beneath it.
        if (HasComp<BilliardSectionComponent>(target))
        {
            args.Handled = true;
            TryShoot(target, args.User, args.ClickLocation, ent);
            return;
        }

        if (!HasComp<BilliardBallComponent>(target) || _containers.IsEntityInContainer(target) ||
            Transform(target).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return;

        foreach (var section in _map.GetAnchoredEntities((grid, gridComp), Transform(target).Coordinates))
        {
            if (!HasComp<BilliardSectionComponent>(section))
                continue;

            args.Handled = true;
            TryShoot(section, args.User, args.ClickLocation, ent);
            return;
        }
    }

    private void TryShoot(EntityUid section, EntityUid user, EntityCoordinates aim, Entity<BilliardCueComponent> cue)
    {
        if (!_shotPower.HasTwoHandedGrip(user, cue.Owner))
        {
            Notify(user, "ss220-billiards-need-two-hands");
            return;
        }

        if (!TryGetTable(section, out var table))
        {
            Notify(user, "ss220-billiards-incomplete");
            return;
        }

        var target = _transform.ToMapCoordinates(aim);
        if (!OnFelt(table, target))
            return;

        EntityUid? white = null;
        var centre = new EntityCoordinates(table, TableCentre);
        foreach (var ball in _lookup.GetEntitiesInRange<BilliardBallComponent>(centre, 1.85f, LookupFlags.Dynamic))
        {
            // Do not hit a ball in someone's hand, in the tray, or on the next table.
            if (!IsOnThisFelt(table, ball) || !TryComp<PhysicsComponent>(ball, out var body))
                continue;

            if (body.LinearVelocity.LengthSquared() > RestSpeed * RestSpeed)
            {
                Notify(user, "ss220-billiards-wait");
                return;
            }

            if (!ball.Comp.CueBall)
                continue;

            if (white != null)
            {
                Notify(user, "ss220-billiards-one-cue-ball");
                return;
            }

            white = ball.Owner;
        }

        if (white is not { } cueBall || !TryComp<PhysicsComponent>(cueBall, out var cueBody))
        {
            Notify(user, "ss220-billiards-one-cue-ball");
            return;
        }

        if (!_interaction.InRangeUnobstructed(user, cueBall))
        {
            Notify(user, "ss220-billiards-out-of-reach");
            return;
        }

        var delta = target.Position - _transform.GetWorldPosition(cueBall);
        if (delta.LengthSquared() < 0.0025f)
            return;

        // One ground-plane impulse. Ball-ball and cushion collisions belong to Robust.
        var speed = cue.Comp.ShotSpeed * _shotPower.GetMultiplier(cue.Owner);
        _physics.ApplyLinearImpulse(cueBall, Vector2.Normalize(delta) * cueBody.Mass * speed, body: cueBody);
    }

    private bool IsOnThisFelt(EntityUid table, EntityUid ball)
    {
        return !TerminatingOrDeleted(ball) && Transform(table).GridUid is { } grid &&
               Transform(ball).ParentUid == grid && OnFelt(table, _transform.GetMapCoordinates(ball));
    }

    // The range only gets candidates. Both the grid and the rotated footprint must match:
    // this deliberately excludes other tables' balls and balls in hands/containers.
    private void GetFeltBalls(EntityUid table, List<EntityUid> balls)
    {
        balls.Clear();
        var centre = new EntityCoordinates(table, TableCentre);
        foreach (var ball in _lookup.GetEntitiesInRange<BilliardBallComponent>(centre, 1.85f, LookupFlags.Dynamic))
        {
            if (IsOnThisFelt(table, ball))
                balls.Add(ball.Owner);
        }
    }

    private bool OnFelt(EntityUid table, MapCoordinates position, float inset = 0f)
    {
        if (position.MapId != Transform(table).MapID)
            return false;

        var offset = _transform.ToCoordinates(table, position).Position - TableCentre;
        return MathF.Abs(offset.X) < 1f - inset && MathF.Abs(offset.Y) < 1.5f - inset;
    }

    private void Notify(EntityUid user, string message, params (string, object)[] args)
    {
        _popup.PopupEntity(Loc.GetString(message, args), user, user);
    }
}
