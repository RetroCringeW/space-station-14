// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using Content.Client.Items;
using Content.Shared.SS220.Billiards;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;

namespace Content.Client.SS220.Billiards;

public sealed partial class AdjustableShotPowerInputSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private AdjustableShotPowerSystem _shotPower = default!;

    private EntityUid? _scrollItem;
    private float _wheelRemainder;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<GUIMouseWheelEventArgs>(OnViewportWheel);
        Subs.ItemStatus<AdjustableShotPowerComponent>(ent => new AdjustableShotPowerStatus(ent.Comp));
    }

    private void OnViewportWheel(GUIMouseWheelEventArgs args)
    {
        if (args.Handled || !ReferenceEquals(args.SourceControl, _eye.MainViewport) || args.Delta.Y == 0f)
            return;

        if (_player.LocalEntity is not { } user || !_shotPower.TryGetActivePowerItem(user, out var item))
        {
            _scrollItem = null;
            _wheelRemainder = 0f;
            return;
        }

        args.Handle();
        if (_scrollItem != item.Owner)
        {
            _scrollItem = item.Owner;
            _wheelRemainder = 0f;
        }

        // High-resolution wheels can deliver fractions; a single event may also contain several notches.
        _wheelRemainder += args.Delta.Y;
        var steps = MathF.Truncate(_wheelRemainder);
        _wheelRemainder -= steps;
        if (steps == 0)
            return;

        var limit = AdjustableShotPowerComponent.LevelCount - 1;
        RaisePredictiveEvent(new AdjustShotPowerEvent(GetNetEntity(item.Owner), (sbyte) Math.Clamp(steps, -limit, limit)));
    }
}
