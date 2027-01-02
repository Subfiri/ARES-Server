using Ares.Raid.Transport;
using Ares.Raid.World.Actors;
using Ares.Raid.World.Inventory;
using Ares.Raid.World.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Players;

/// <summary>
/// The character's electric shock for its own client: the stun and the slow, then the immunity in its active effects, and
/// the speed attribute the slow replaces. While the character is stunned its weapons neither fire, reload, use nor equip
/// anything and no interaction starts; the ones it ran end as the stun starts.
/// </summary>
public sealed partial class PlayerChannels
{
    // The shock the client was shown: its phase, when its stun started, and the replication ids of the phase's effects.
    private ElectrifiedPhase _electrifiedShown;
    private double _electrifiedShownAt;
    private int[] _electrifiedEffects = [];

    // The classes of the effects of an electric shock, and the stuns of the bursts of raiders' items and of the attacks of large ARCs.
    private static string[] ElectrifiedEffectClasses => [ElectrifiedEffects.Stun.EffectClass, ElectrifiedEffects.Slow.EffectClass, ElectrifiedEffects.Immunity.EffectClass];
    private static string[] BlastStunEffectClasses => [.. ElectrifiedEffects.BlastStuns.Select(stun => stun.EffectClass)];
    private static string[] LargeArcStunEffectClasses => [ElectrifiedEffects.GiantStun.EffectClass, ElectrifiedEffects.TrailStun.EffectClass];

    // What a Surge Coil's stun brings with it instead of the usual slow and immunity.
    private static string[] SurgeCoilEffectClasses => [ElectrifiedEffects.SurgeCoilSlow.EffectClass, ElectrifiedEffects.SurgeCoilImmunity.EffectClass];

    private bool Stunned(double now) => _member.Electrification.IsStunned(_raid.WorldSeconds(now));

    // Shows the client each change of the character's shock: the effects of the phase that ended go, the speed attribute
    // follows the slow, and the effects of the new phase come with the time they started at. A client that gets here late is
    // shown the phase that runs then.
    private void ServiceElectrified(ReliableSender sender, double now)
    {
        if (!_abilitiesGranted)
        {
            return;
        }

        PlayerElectrification shock = _member.Electrification;
        ElectrifiedPhase phase = shock.PhaseAt(_raid.WorldSeconds(now));
        double stunnedAt = phase == ElectrifiedPhase.None ? 0 : shock.StunnedAt;
        if (phase == _electrifiedShown && stunnedAt.Equals(_electrifiedShownAt))
        {
            return;
        }

        // Only the slow, the second of the stun's effects, ends before the stun does.
        bool stunGoesOn = phase == ElectrifiedPhase.StunnedOnly && _electrifiedShown == ElectrifiedPhase.Stunned && stunnedAt.Equals(_electrifiedShownAt);
        if (phase is ElectrifiedPhase.Stunned or ElectrifiedPhase.StunnedOnly && !stunGoesOn)
        {
            InterruptInteractions(sender, Interruption.Stunned, now);
        }

        _effects.Remove(sender, stunGoesOn ? _electrifiedEffects[1..] : _electrifiedEffects);
        _electrifiedEffects = stunGoesOn ? _electrifiedEffects[..1] : [];
        (_electrifiedShown, _electrifiedShownAt) = (phase, stunnedAt);
        ShowMaxSpeed(sender);
        if (stunGoesOn)
        {
            return;
        }

        SelfEffect[] effects = phase switch
        {
            ElectrifiedPhase.StunnedOnly => [Effect(shock.Stun)],
            ElectrifiedPhase.Stunned => [Effect(shock.Stun), Effect(ElectrifiedEffects.SlowOf(shock.Stun)) with { ModifierMagnitudes = [ElectrifiedEffects.SlowMaxSpeedModifier] }],
            ElectrifiedPhase.Immune => [Effect(ElectrifiedEffects.ImmunityOf(shock.Stun))],
            _ => [],
        };
        if (effects.Length > 0)
        {
            _electrifiedEffects = _effects.Add(sender, effects, phase == ElectrifiedPhase.Immune ? shock.ImmuneAt : stunnedAt).Ids;
        }
    }

    // A character that is down, dead, stunned or held by an ARC does not go on with a melee attack, also when no input of
    // theirs arrives any more. The game's own rules only keep such a character from starting one; that they end a running
    // one is an assumption.
    private void EndBlockedAttack(bool stunned, bool held)
    {
        if (stunned || held || _member.Vitals.Status != PlayerStateStatus.Alive)
        {
            _member.Weapons.EndAttack();
        }
    }

    // One input frame's weapon controls, with what the character's movement on the frame before blocks. A stun blocks
    // firing and using an item as the client's own fire block does, and equipping and reloading as the movement does; an ARC
    // that holds on blocks the same, except equipping. An object in the hands blocks all of it, and aiming. A revived
    // character neither fires, uses an item nor aims until it is up.
    private void ApplyWeapons(WeaponInput input, PlayerMovement? movement, bool stunned, bool held, double now)
    {
        bool carrying = Carrying;
        bool gettingUp = _member.Vitals.IsGettingUp(_raid.WorldSeconds(now));
        bool fireBlocked = stunned || held || carrying || gettingUp;
        WeaponInput controls = fireBlocked ? input with { Flags = input.Flags | (1UL << WeaponProtocol.FireBlockedBit) } : input;
        bool low = movement?.Latest.Stance is CharacterStance.Crouch or CharacterStance.Slide;
        MoodInput mood = (movement?.MoodInput ?? default) with { ItemUseBlocked = fireBlocked || _member.Vitals.Status != PlayerStateStatus.Alive };
        Vector3D? bashAim = _member.Weapons.CanBash ? _input.BashAim(input.Frame, MeleePose.Centre(low) + WeaponBashProtocol.OriginHeight) : null;
        _member.Weapons.Apply(controls, _frames.ItemObjects, stunned || carrying || (movement?.EquipBlocked ?? false), stunned || held || carrying || (movement?.ReloadBlocked ?? false),
            carrying || gettingUp ? mood with { AimBlocked = true } : mood, _input.Aim(input.Frame), _input.Pellets(input.Frame), bashAim,
            _member.Weapons.PutsDownInHand(input.Frame) ? _raid.PlacingFor(_input.View(input.Frame), now, _input.Position(input.Frame)) : null);
        foreach (TakenPhoto photo in _member.Weapons.TakePhotos())
        {
            _raid.Photographed(_member, photo, _input.PhotoView(photo.Frame));
        }

        // A fall on an earlier tick of the same packet may have downed the character.
        EndBlockedAttack(stunned, held);
        MeleePose? aimed = movement is not null && _input.Yaw(input.Frame) is { } yaw && _input.Pitch(input.Frame) is { } pitch
            ? new MeleePose(movement.Latest.Position, low, yaw, pitch)
            : null;
        bool alive = _member.Vitals.Status == PlayerStateStatus.Alive;
        foreach (SprayApplication spray in _member.Weapons.TakeSprays())
        {
            if (alive)
            {
                _raid.Sprays.Apply(_member, spray, aimed, now);
            }
        }

        foreach (FlameSprayDefinition flame in _member.Weapons.TakeFlames())
        {
            if (alive)
            {
                _raid.FlameSprays.Apply(_member, flame, aimed, now);
            }
        }

        if (aimed is not { } pose)
        {
            return;
        }

        if (_member.Weapons.TakeStroke() is { } stroke)
        {
            _raid.MeleeHits.Land(_member, stroke, pose);
        }

        if (_member.Weapons.TakeBash() is { } bash && _raid.MeleeHits.Bash(_member, bash, pose))
        {
            _member.Weapons.LandBash();
        }
    }
}
