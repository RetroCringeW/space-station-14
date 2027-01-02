// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Wieldable.Components;
using Robust.Shared.Serialization;

namespace Content.Shared.SS220.Billiards;

public sealed partial class AdjustableShotPowerSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeAllEvent<AdjustShotPowerEvent>(OnAdjust);
    }

    private void OnAdjust(AdjustShotPowerEvent msg, EntitySessionEventArgs args)
    {
        if (msg.Steps == 0 || args.SenderSession.AttachedEntity is not { } user ||
            !TryGetActivePowerItem(user, out var item) || GetNetEntity(item.Owner) != msg.Item ||
            !_blocker.CanInteract(user, item.Owner) || !_blocker.CanUseHeldEntity(user, item.Owner))
            return;

        var level = Math.Clamp(item.Comp.Level + (int) msg.Steps, 1, AdjustableShotPowerComponent.LevelCount);
        if (level == item.Comp.Level)
            return;

        item.Comp.Level = level;
        Dirty(item);
    }

    public bool TryGetActivePowerItem(EntityUid user, out Entity<AdjustableShotPowerComponent> item)
    {
        item = default;
        if (!_hands.TryGetActiveItem(user, out var held) || !TryComp<AdjustableShotPowerComponent>(held, out var power) ||
            power.RequiresWield && !HasTwoHandedGrip(user, held.Value))
            return false;

        item = (held.Value, power);
        return true;
    }

    /// <summary>The item and its virtual support grip must both be in this user's hands.</summary>
    public bool HasTwoHandedGrip(EntityUid user, EntityUid item)
    {
        if (!TryComp<WieldableComponent>(item, out var wieldable) || !wieldable.Wielded || !_hands.IsHolding(user, item))
            return false;

        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (TryComp<VirtualItemComponent>(held, out var support) && support.BlockingEntity == item)
                return true;
        }

        return false;
    }

    public static float GetPowerFraction(AdjustableShotPowerComponent power)
    {
        var level = Math.Clamp(power.Level, 1, AdjustableShotPowerComponent.LevelCount);
        return level / (float) AdjustableShotPowerComponent.LevelCount;
    }

    public float GetMultiplier(EntityUid item)
    {
        return TryComp<AdjustableShotPowerComponent>(item, out var power) ? GetPowerFraction(power) : 1f;
    }
}

/// <summary>A signed number of wheel notches, never a client-supplied impulse or ball.</summary>
[Serializable, NetSerializable]
public sealed class AdjustShotPowerEvent(NetEntity item, sbyte steps) : EntityEventArgs
{
    public readonly NetEntity Item = item;
    public readonly sbyte Steps = steps;
}
