// © SS220, An EULA/CLA with a hosting restriction, full text: https://raw.githubusercontent.com/SerbiaStrong-220/space-station-14/master/CLA.txt

using System.Numerics;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Events;

namespace Content.Server.SS220.Billiards;

public sealed partial class BilliardsSystem
{
    [Dependency] private SharedAudioSystem _billiardAudio = default!;

    private static readonly TimeSpan BilliardImpactCooldown = TimeSpan.FromSeconds(0.08);
    private const float MinAudibleImpactSpeed = 0.25f;
    private const float MaxAudibleImpactSpeed = 4.5f;

    private void InitializeBilliardAudio()
    {
        SubscribeLocalEvent<BilliardBallComponent, StartCollideEvent>(OnBilliardImpact);
    }

    private void OnBilliardImpact(Entity<BilliardBallComponent> ent, ref StartCollideEvent args)
    {
        if (!args.OurFixture.Hard || !args.OtherFixture.Hard || args.PointCount == 0 ||
            _containers.IsEntityInContainer(ent))
            return;

        TryComp<BilliardBallComponent>(args.OtherEntity, out var otherBall);
        if (otherBall == null &&
            (!HasComp<BilliardSectionComponent>(args.OtherEntity) || args.OtherFixtureId == "footprint"))
            return;

        if (otherBall != null && _containers.IsEntityInContainer(args.OtherEntity))
            return;

        // Both balls receive the same collision notification. Mark both so only one sound plays.
        var now = _timing.CurTime;
        if (now < ent.Comp.NextImpactSound || (otherBall != null && now < otherBall.NextImpactSound))
            return;

        var relativeVelocity = _physics.GetMapLinearVelocity(ent, args.OurBody) -
                               _physics.GetMapLinearVelocity(args.OtherEntity, args.OtherBody);
        // Grazing contacts are quieter than direct hits at the same speed.
        var impactSpeed = MathF.Abs(Vector2.Dot(relativeVelocity, args.WorldNormal));
        if (impactSpeed < MinAudibleImpactSpeed)
            return;

        ent.Comp.NextImpactSound = now + BilliardImpactCooldown;
        if (otherBall != null)
            otherBall.NextImpactSound = ent.Comp.NextImpactSound;

        var intensity = Math.Clamp((impactSpeed - MinAudibleImpactSpeed) /
            (MaxAudibleImpactSpeed - MinAudibleImpactSpeed), 0f, 1f);
        var volume = -19f + intensity * 15f;
        var sound = otherBall != null ? ent.Comp.BallImpactSound : ent.Comp.CushionImpactSound;
        _billiardAudio.PlayPvs(sound, Transform(ent).Coordinates,
            AudioParams.Default.WithVolume(volume).WithMaxDistance(7f));
    }

    /// <summary>Play at the pocket section, not at the ball after it has entered the return container.</summary>
    private void PlayPocketSound(EntityUid ball, EntityUid section)
    {
        if (!TryComp<BilliardBallComponent>(ball, out var component))
            return;

        _billiardAudio.PlayPvs(component.PocketSound, Transform(section).Coordinates,
            AudioParams.Default.WithVolume(-7f).WithMaxDistance(7f));
    }
}
