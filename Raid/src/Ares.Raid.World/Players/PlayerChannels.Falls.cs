using System.Globalization;
using Ares.Common.Game.Players;
using Ares.Raid.World.Movement;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>
/// Fall damage: each heavy landing of the character's simulation that is not a recovery roll deals the damage of its fall
/// (<see cref="FallDamage.Land"/>) as any hit does, through the raid's player damage, as damage that ignores the shield
/// with the fall's damage cue. A fall that downs the character tells its simulation so, which then goes from the landing
/// straight into the downed node. A raider who falls while down loses downed health the same way.
/// </summary>
public sealed partial class PlayerChannels
{
    // Landings whose first ticks lie this close together are one landing that re-simulated ticks moved: a heavy landing
    // needs a longer fall than this before the next one.
    private static readonly uint s_sameLandingTicks = (uint)Math.Ceiling(0.25 / PawnBlackboard.TickSeconds);

    // The latest input frame the simulation was seen in a heavy landing; a landing that starts well after it is new.
    private uint _landingSeen;

    // The life state change a fall made, which the simulation is given as a fatal fall.
    private int? _fallStatusVersion;

    // The fall damage of a heavy landing that started since the latest one seen, read after each simulated frame.
    private void FeedFalls()
    {
        // While a teleport waits for the client's reports from its destination, the ticks run on reports from both places;
        // the simulation starts again at the destination and runs them again once they arrive.
        if (_teleport is not null || _frames.Movement is not { Latest: (var frame, var at, _) latest } movement || (latest.Landing ?? latest.Downed?.Fell) is not { } landing)
        {
            return;
        }

        bool started = landing.StartFrame > _landingSeen + s_sameLandingTicks || _landingSeen == 0;
        _landingSeen = Math.Max(_landingSeen, frame);
        PlayerVitals vitals = _member.Vitals;
        if (!started || landing.Recovery || vitals.Status is not (PlayerStateStatus.Alive or PlayerStateStatus.Dbno))
        {
            return;
        }

        // A raider who is down has no health to survive the fall with: it takes their downed health.
        bool down = vitals.Status == PlayerStateStatus.Dbno;
        FallDamageModifiers modifiers = SkilledCharacter.Falls(_member.Skills, _member.FallDamageArmorModifier, _member.OnCrashPad);
        FallDamageResult fall = FallDamage.Land(landing.FallHeight, landing.ImpactVerticalSpeed, down ? 0 : vitals.Health, modifiers);
        if (!(fall.Damage > 0))
        {
            return;
        }

        int before = vitals.StatusVersion;
        _raid.PlayerDamage.Apply(_member, new PlayerHit(ArcDamageType.ArmorBypass, fall.Damage, null), "fall",
            new PlayerHitSource(0, null, null, at, at, default, _raid.GameData.Data.Names.FallDamageTag), PlayerDeathCause.Fall);
        if (down || vitals.StatusVersion == before)
        {
            return;
        }

        // The game applies the damage as the landing starts: the whole landing plays out with the character down, and the
        // client gets frames of that landing before it learns the character is down. A Snap Hook that is out would hold them back.
        _member.Weapons.CallHookBack(landing.StartFrame);
        _fallStatusVersion = vitals.StatusVersion;
        FeedVitals(landing.StartFrame);
        movement.Revise(_input);
        HeavyLandingClip clip = movement.Latest.Landing?.Clip ?? landing.Clip;
        _raid.LifeLog.Add(_member.Id, PlayerLifeLog.FatalLanding, _raid.WorldSeconds(_raid.Clock()), string.Create(CultureInfo.InvariantCulture,
            $"fall {landing.FallHeight:0.##} from frame {landing.StartFrame}, clip {clip.Name} of {HeavyLandingMovement.Duration(clip)} ticks"));
    }
}
