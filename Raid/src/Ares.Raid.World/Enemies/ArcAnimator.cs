using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;

namespace Ares.Raid.World.Enemies;

/// <summary>
/// The animations one ARC's clients are told to play (<see cref="ArcAnimationSet"/>): those its alertness plays, and the
/// ball of a rolling ARC, which folds while it is alerted or for a moment then, and may open for an attack or, one side of
/// it, while it rests. The cover over a giant's core opens and closes too, and weapons play theirs.
/// </summary>
/// <param name="set">The animations of its class.</param>
public sealed class ArcAnimator(ArcAnimationSet set)
{
    // How long after it was alerted, or calmed down, a ball folds or unfolds (seconds).
    private const double FoldDelaySeconds = 0.5;

    private readonly ArcAnimation[] _animations =
    [
        .. ArcAnimations.Unplayed(set.Count).Animations.Select((animation, index) => set.FromSpawn.Contains(index) ? animation with { PlayMode = ArcAnimationPlayMode.Forward } : animation),
    ];
    private int _alertness = ArcAiState.Idle;
    private double _changedAt = double.NegativeInfinity;

    // The animation that opened its ball, while it is open.
    private int? _opened;

    // The animation of the side that opened last.
    private int _side;

    // Where each weapon is that plays an animation, and since when on the raid clock, by capability.
    private readonly Dictionary<int, (ArcWeaponStage Stage, double Since)> _weapons = [];

    // When the shockwave or the laser that runs started, on the raid clock; null while none does.
    private double? _attackedAt;

    /// <summary>The variable's slot in the ARC's blackboard.</summary>
    public int Slot => set.Slot;

    /// <summary>The variable's values now.</summary>
    /// <returns>The values.</returns>
    public IReadOnlyList<PendulumValue> Values() => new ArcAnimations(_animations).Values();

    /// <summary>Plays what the ARC's alertness calls for.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="alertness">Its alertness.</param>
    public void Update(double now, int alertness)
    {
        if (alertness != _alertness)
        {
            Change(alertness);
            if ((alertness == ArcAiState.Idle) != (_alertness == ArcAiState.Idle))
            {
                _changedAt = now;
            }

            _alertness = alertness;
        }

        if (set.Fold is not { } fold)
        {
            return;
        }

        if (set.FoldedSeconds is { } folded)
        {
            // It closes the moment it is alerted, and opens again after a while.
            PlayWhile(fold, alertness != ArcAiState.Idle && now - _changedAt < folded);
        }
        else if (now - _changedAt >= FoldDelaySeconds)
        {
            PlayWhile(fold, alertness != ArcAiState.Idle);
        }
    }

    /// <summary>Opens the cover over its core (<see cref="ArcAnimationSet.CoreCover"/>), and closes it again.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="attack">Whether a shockwave or a laser of its runs, from its wind-up until it has wound down.</param>
    /// <param name="stunned">Whether it is stunned.</param>
    /// <param name="shielded">Whether its shield is up.</param>
    public void CoverCore(double now, bool attack, bool stunned, bool shielded = false)
    {
        if (set.CoreCover is not { } cover)
        {
            return;
        }

        _attackedAt = attack ? _attackedAt ?? now : null;
        PlayWhile(cover.Animation, (cover.WhileStunned && stunned) || (cover.WhileShielded && shielded) || now - _attackedAt < cover.AttackSeconds);
    }

    /// <summary>Plays what goes with a landing (<see cref="ArcAnimationSet.Landed"/>, <see cref="ArcAnimationSet.OpenCore"/>), and plays it back afterwards.</summary>
    /// <param name="landed">Whether it stands on its legs, or is about to.</param>
    /// <param name="open">Whether its core is open.</param>
    public void Land(bool landed, bool open)
    {
        if (set.Landed is { } animation)
        {
            PlayWhile(animation, landed);
        }

        if (set.OpenCore is { } core)
        {
            PlayWhile(core, open);
        }
    }

    /// <summary>Opens its hatch (<see cref="ArcAnimationSet.Breached"/>), and closes it again.</summary>
    /// <param name="open">Whether it is open.</param>
    public void Breach(bool open)
    {
        if (set.Breached is { } animation)
        {
            PlayWhile(animation, open);
        }
    }

    /// <summary>Plays the animation of a stagger (<see cref="ArcAnimationSet.Stagger"/>), and plays it back afterwards.</summary>
    /// <param name="staggers">Whether it staggers.</param>
    public void Stagger(bool staggers)
    {
        if (set.Stagger is { } animation)
        {
            PlayWhile(animation, staggers);
        }
    }

    /// <summary>Opens its ball for an attack, the half that faces its target; one already open stays as it is.</summary>
    /// <param name="upright">Whether the ball's Z axis points up.</param>
    /// <param name="alongX">Whether its target is on the side of the ball's X axis.</param>
    public void Open(bool upright, bool alongX)
    {
        if (set.Opening is not { } opening || _opened is not null)
        {
            return;
        }

        int half = opening.Facing(upright, alongX);
        _opened = half;
        Play(half, ArcAnimationPlayMode.Forward, false);
        Play(opening.Weapons, ArcAnimationPlayMode.Forward, false);
    }

    /// <summary>Closes its ball after an attack, or when it dies.</summary>
    public void Close()
    {
        if (set.Opening is not { } opening || _opened is not { } half)
        {
            return;
        }

        _opened = null;
        Play(half, ArcAnimationPlayMode.Backward, false);
        Play(opening.Weapons, ArcAnimationPlayMode.Backward, false);
    }

    /// <summary>Raises its gun while it shoots, and lowers it afterwards.</summary>
    /// <param name="shoots">Whether it shoots, from its wind-up until it has wound down.</param>
    public void Shoot(bool shoots)
    {
        if (set.Shooting is not { } gun || (!shoots && _animations[gun].PlayMode == ArcAnimationPlayMode.Stopped))
        {
            return;
        }

        Play(gun, shoots ? ArcAnimationPlayMode.Forward : ArcAnimationPlayMode.Backward, false);
    }

    /// <summary>Plays what a weapon of its calls for (<see cref="ArcAnimationSet.OnWeapon"/>).</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="worldTime">Seconds since the raid's world started, which is what clients are told.</param>
    /// <param name="capabilityId">The weapon's capability.</param>
    /// <param name="stage">Where the weapon is in its attack.</param>
    public void Follow(double now, double worldTime, int capabilityId, ArcWeaponStage stage)
    {
        (ArcWeaponStage before, double since) = _weapons.GetValueOrDefault(capabilityId);
        bool entered = stage != before;
        if (entered)
        {
            since = now;
            _weapons[capabilityId] = (stage, since);
        }

        foreach (ArcWeaponAnimation animation in set.OnWeapon.Where(animation => animation.CapabilityId == capabilityId))
        {
            double started = animation.Timed ? worldTime : ArcAnimation.NotTimed;
            bool over = (animation.BackOnceFired && stage is ArcWeaponStage.CoolingDown or ArcWeaponStage.Idle)
                || (animation.BackAfterSeconds is { } back && (stage != animation.Stage || now - since >= back));
            if (entered && stage == animation.Stage)
            {
                Play(animation.Index, ArcAnimationPlayMode.Forward, animation.Restarts, started);
            }
            else if (over && _animations[animation.Index].PlayMode == ArcAnimationPlayMode.Forward)
            {
                Play(animation.Index, ArcAnimationPlayMode.Backward, animation.Restarts, started);
            }
        }
    }

    /// <summary>Plays the kick of a muzzle that fires (<see cref="ArcAnimationSet.OnMuzzle"/>), from its start each time.</summary>
    /// <param name="muzzle">Which of the weapon's muzzles.</param>
    public void Kick(int muzzle)
    {
        if (muzzle < set.OnMuzzle.Count)
        {
            Play(set.OnMuzzle[muzzle], ArcAnimationPlayMode.Forward, true);
        }
    }

    /// <summary>When it opened the side of its ball that is open, on the raid clock; null while none is.</summary>
    public double? SideOpenedAt { get; private set; }

    /// <summary>Opens a side of its ball (<see cref="ArcAnimationSet.Sides"/>), and closes the one that is open.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="animation">The side's animation.</param>
    public void OpenSide(double now, int animation)
    {
        CloseSide();
        (SideOpenedAt, _side) = (now, animation);
        Play(animation, ArcAnimationPlayMode.Forward, false);
    }

    /// <summary>Closes the side of its ball that is open.</summary>
    public void CloseSide()
    {
        if (SideOpenedAt is null)
        {
            return;
        }

        SideOpenedAt = null;
        Play(_side, ArcAnimationPlayMode.Backward, false);
    }

    // An ARC that starts to fight at once was alert on its way there.
    private void Change(int alertness)
    {
        foreach (ArcAlertnessAnimation animation in set.OnAlertness)
        {
            bool reached = animation.Alertness == alertness || (animation.Alertness > _alertness && animation.Alertness < alertness);
            if (reached && (animation.From ?? _alertness) == _alertness)
            {
                Play(animation.Index, ArcAnimationPlayMode.Forward, animation.Restarts);
            }
            else if (animation.Reverts && animation.Alertness == _alertness)
            {
                Play(animation.Index, ArcAnimationPlayMode.Backward, animation.Restarts);
            }
        }
    }

    // Plays an animation, and plays it back afterwards. One that never played, such as a ball's that never folded, stays so.
    private void PlayWhile(int index, bool plays)
    {
        if (plays || _animations[index].PlayMode != ArcAnimationPlayMode.Stopped)
        {
            Play(index, plays ? ArcAnimationPlayMode.Forward : ArcAnimationPlayMode.Backward, false);
        }
    }

    // One that restarts counts its first time and each time it plays again in the same mode.
    private void Play(int index, ArcAnimationPlayMode mode, bool restart, double started = ArcAnimation.NotTimed)
    {
        ArcAnimation played = _animations[index];
        if (restart && (played.PlayMode == mode || played.PlayMode == ArcAnimationPlayMode.Stopped))
        {
            _animations[index] = new ArcAnimation(mode, unchecked((byte)(played.RestartCounter + 1)), started);
        }
        else if (played.PlayMode != mode)
        {
            _animations[index] = played with { PlayMode = mode, StartTime = started };
        }
    }
}
