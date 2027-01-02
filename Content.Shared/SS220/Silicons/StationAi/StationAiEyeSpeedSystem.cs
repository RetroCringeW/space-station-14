// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Network;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Silicons.StationAi;

[Serializable, NetSerializable]
public sealed class SetStationAiEyeSpeedEvent(float speed) : EntityEventArgs
{
    public float Speed { get; } = speed;
}

[Serializable, NetSerializable]
public sealed class StepStationAiEyeSpeedEvent(int direction) : EntityEventArgs
{
    public int Direction { get; } = direction;
}

public sealed partial class StationAiEyeSpeedSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeAllEvent<SetStationAiEyeSpeedEvent>(OnSetSpeed);
        SubscribeAllEvent<StepStationAiEyeSpeedEvent>(OnStepSpeed);
        SubscribeLocalEvent<StationAiEyeSpeedComponent, StationAiEyeAttachedEvent>(OnEyeAttached);
    }

    private void OnSetSpeed(SetStationAiEyeSpeedEvent message, EntitySessionEventArgs args)
    {
        if (TryGetControlledEye(args, out var ai, out var eye))
            SetSpeed(ai, eye, message.Speed);
    }

    private void OnStepSpeed(StepStationAiEyeSpeedEvent message, EntitySessionEventArgs args)
    {
        if (message.Direction is not (-1 or 1) || !TryGetControlledEye(args, out var ai, out var eye))
            return;

        var current = eye.Comp.BaseSprintSpeed;
        var speed = Math.Clamp(current + message.Direction, ai.Comp.MinSpeed, ai.Comp.MaxSpeed);
        if (speed != current)
            SetSpeed(ai, eye, speed);
    }

    private void SetSpeed(Entity<StationAiEyeSpeedComponent> ai, Entity<MovementSpeedModifierComponent> eye, float speed)
    {
        if (!float.IsFinite(speed) || speed < ai.Comp.MinSpeed || speed > ai.Comp.MaxSpeed)
            return;

        speed = Math.Clamp(MathF.Round(speed), ai.Comp.MinSpeed, ai.Comp.MaxSpeed);
        if (_net.IsServer)
            ai.Comp.Speed = speed;

        ApplySpeed(eye, speed);
    }

    private void OnEyeAttached(Entity<StationAiEyeSpeedComponent> ent, ref StationAiEyeAttachedEvent args)
    {
        if (ent.Comp.Speed is { } speed && TryGetEyeMovement(ent, out var eye))
            SetSpeed(ent, eye, speed);
    }

    private bool TryGetControlledEye(EntitySessionEventArgs args,
        out Entity<StationAiEyeSpeedComponent> ai,
        out Entity<MovementSpeedModifierComponent> eye)
    {
        ai = default;
        eye = default;
        if (args.SenderSession.AttachedEntity is not { } brain ||
            !_blocker.CanComplexInteract(brain) ||
            !TryComp<StationAiEyeSpeedComponent>(brain, out var settings) ||
            !TryGetEyeMovement(brain, out eye))
            return false;

        ai = (brain, settings);
        return true;
    }

    private bool TryGetEyeMovement(EntityUid ai, out Entity<MovementSpeedModifierComponent> eye)
    {
        eye = default;
        if (!_stationAi.TryGetRemoteEye(ai, out var uid) ||
            !TryComp<MovementSpeedModifierComponent>(uid, out var movement) ||
            movement.BaseSprintSpeed <= 0f)
        {
            return false;
        }

        eye = (uid.Value, movement);
        return true;
    }

    private void ApplySpeed(Entity<MovementSpeedModifierComponent> eye, float speed)
    {
        if (eye.Comp.BaseSprintSpeed == speed)
            return;

        var walkSpeed = eye.Comp.BaseWalkSpeed / eye.Comp.BaseSprintSpeed * speed;
        _movementSpeed.ChangeBaseSpeed(eye, walkSpeed, speed, eye.Comp.Acceleration, eye.Comp);
    }
}
