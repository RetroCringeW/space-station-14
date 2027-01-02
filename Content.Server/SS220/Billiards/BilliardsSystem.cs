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
    private const float FeltSearchRadius = 1.85f;
    // The master is the middle of the left side, not the centre of the footprint.
    private static readonly Vector2 TableCentre = new(0.5f, 0f);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BilliardSectionComponent, StartCollideEvent>(OnPocket);
        SubscribeLocalEvent<BilliardSectionComponent, InteractUsingEvent>(OnUseSection);
        SubscribeLocalEvent<BilliardSectionComponent, InteractHandEvent>(OnTakeBall);
        SubscribeLocalEvent<BilliardBallComponent, InteractUsingEvent>(OnPlaceBallOnBall);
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
            HandleShot(ent, args.User, args.ClickLocation, (args.Used, cue));
            return;
        }

        if (TryComp<BilliardRackComponent>(args.Used, out var rack))
        {
            args.Handled = true;
            UseRackOnSection(ent, args.User, args.ClickLocation, (args.Used, rack));
            return;
        }

        if (HasComp<BilliardBallComponent>(args.Used))
        {
            args.Handled = true;
            PlaceBall(ent, args.User, args.ClickLocation, args.Used);
        }
    }

    private bool TryGetTableForInteraction(EntityUid section, EntityUid user, out EntityUid table)
    {
        if (TryGetTable(section, out table))
            return true;

        Notify(user, "ss220-billiards-incomplete");
        return false;
    }

    private void UseRackOnSection(EntityUid section, EntityUid user, EntityCoordinates click, Entity<BilliardRackComponent> rack)
    {
        if (!TryGetTableForInteraction(section, user, out var table))
            return;

        var spot = _transform.ToMapCoordinates(click);
        if (_hands.IsHolding(user, rack.Owner) && IsOnFelt(table, spot) && _interaction.InRangeUnobstructed(user, click))
            RackBalls(table, user, rack);
    }

    private void OnPlaceBallOnBall(Entity<BilliardBallComponent> target, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<BilliardBallComponent>(args.Used) || !TryGetTargetSection(target, out var section))
            return;

        args.Handled = true;
        PlaceBall(section, args.User, args.ClickLocation, args.Used);
    }

    private void PlaceBall(EntityUid section, EntityUid user, EntityCoordinates click, EntityUid ball)
    {
        if (!TryGetTableForInteraction(section, user, out var table) || Transform(table).GridUid is not { } grid)
            return;

        var spot = _transform.ToMapCoordinates(click);
        if (!IsOnFelt(table, spot, BallPlacementInset) || !_interaction.InRangeUnobstructed(user, click))
        {
            Notify(user, "ss220-billiards-place-on-felt");
            return;
        }

        if (!_hands.TryDrop(user, ball, click))
            return;

        // A normal item drop is clamped to the player's feet/reach. Placement on this
        // table instead uses the already validated felt position on the actual grid.
        _transform.SetCoordinates(ball, _transform.ToCoordinates(grid, spot));
        _physics.SetLinearVelocity(ball, Vector2.Zero);
        _physics.SetAngularVelocity(ball, 0f);
    }

    private void OnAim(Entity<BilliardCueComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target || !TryGetTargetSection(target, out var section))
            return;

        args.Handled = true;
        HandleShot(section, args.User, args.ClickLocation, ent);
    }

    // A ball's sprite can receive a click instead of the section beneath it.
    private bool TryGetTargetSection(EntityUid target, out EntityUid section)
    {
        section = target;
        if (HasComp<BilliardSectionComponent>(target))
            return true;

        if (!HasComp<BilliardBallComponent>(target) || _containers.IsEntityInContainer(target) ||
            Transform(target).GridUid is not { } grid || !TryComp<MapGridComponent>(grid, out var gridComp))
            return false;

        foreach (var candidate in _map.GetAnchoredEntities((grid, gridComp), Transform(target).Coordinates))
        {
            if (!HasComp<BilliardSectionComponent>(candidate))
                continue;

            section = candidate;
            return true;
        }

        return false;
    }

    private void HandleShot(EntityUid section, EntityUid user, EntityCoordinates aim, Entity<BilliardCueComponent> cue)
    {
        if (!_shotPower.HasTwoHandedGrip(user, cue.Owner))
        {
            Notify(user, "ss220-billiards-need-two-hands");
            return;
        }

        if (!TryGetTableForInteraction(section, user, out var table) || Transform(table).GridUid is not { } grid)
            return;

        var target = _transform.ToMapCoordinates(aim);
        if (!IsOnFelt(table, target))
            return;

        Entity<PhysicsComponent>? white = null;
        foreach (var ball in GetFeltBalls(table, grid))
        {
            if (Transform(ball).ParentUid != grid || !TryComp<PhysicsComponent>(ball, out var body))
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

            white = (ball.Owner, body);
        }

        if (white is not { } cueBall)
        {
            Notify(user, "ss220-billiards-one-cue-ball");
            return;
        }

        if (!_interaction.InRangeUnobstructed(user, cueBall.Owner))
        {
            Notify(user, "ss220-billiards-out-of-reach");
            return;
        }

        var delta = target.Position - _transform.GetWorldPosition(cueBall);
        if (delta.LengthSquared() < 0.0025f)
            return;

        // One ground-plane impulse. Ball-ball and cushion collisions belong to Robust.
        var speed = cue.Comp.ShotSpeed * _shotPower.GetMultiplier(cue.Owner);
        _physics.ApplyLinearImpulse(cueBall, Vector2.Normalize(delta) * cueBall.Comp.Mass * speed, body: cueBall.Comp);
    }

    // Match the grid and rotated footprint, excluding balls in hands or in the return tray.
    private IEnumerable<Entity<BilliardBallComponent>> GetFeltBalls(EntityUid table, EntityUid grid)
    {
        var centre = new EntityCoordinates(table, TableCentre);
        foreach (var ball in _lookup.GetEntitiesInRange<BilliardBallComponent>(centre, FeltSearchRadius, LookupFlags.Dynamic))
        {
            if (!TerminatingOrDeleted(ball) && Transform(ball).GridUid == grid && !_containers.IsEntityInContainer(ball) &&
                IsOnFelt(table, _transform.GetMapCoordinates(ball)))
                yield return ball;
        }
    }

    private bool IsOnFelt(EntityUid table, MapCoordinates position, float inset = 0f)
    {
        if (position.MapId != Transform(table).MapID)
            return false;

        var offset = _transform.ToCoordinates(table, position).Position - TableCentre;
        return IsWithinFeltBounds(offset, inset);
    }

    private static bool IsWithinFeltBounds(Vector2 offsetFromCentre, float inset)
    {
        return MathF.Abs(offsetFromCentre.X) < 1f - inset && MathF.Abs(offsetFromCentre.Y) < 1.5f - inset;
    }

    private void Notify(EntityUid user, string message, params (string, object)[] args)
    {
        _popup.PopupEntity(Loc.GetString(message, args), user, user);
    }
}
