using Ares.Raid.World.Movement;
using Ares.Structs.Game.Inventory;
using Ares.Structs.Game.Movement;

namespace Ares.Raid.World.Inventory;

/// <summary>
/// What the character's mood and the spread of the item in hand read from the movement on the tick before (the persistent
/// action layer's own state, and the speed).
/// </summary>
/// <param name="Zoom">Whether the character aimed.</param>
/// <param name="Sprinting">Whether the action state's locomotion was sprinting.</param>
/// <param name="PrimaryUse">Whether a gadget in hand was used (its primary-use tag).</param>
public readonly record struct MoodInput(bool Zoom, bool Sprinting, bool PrimaryUse)
{
    /// <summary>Seconds since the character's latest aim ended; null when none has.</summary>
    public double? SecondsSinceAim { get; init; }

    /// <summary>Whether the character's movement blocks aiming (heavy landing, roll, vault, ladder).</summary>
    public bool AimBlocked { get; init; }

    /// <summary>Whether the character can use nothing in hand: it is stunned, held, down or carries something.</summary>
    public bool ItemUseBlocked { get; init; }

    /// <summary>Whether the character rode a zipline.</summary>
    public bool OnZipline { get; init; }

    /// <summary>What the character did, as the spread sees it; null when it only stands.</summary>
    public SpreadState? Carriage { get; init; }

    /// <summary>How fast the character moved, in cm/s.</summary>
    public double Speed { get; init; }

    /// <summary>Whether the character's movement keeps it from a primary use (heavy landing, roll, vault, ladder, zipline, down).</summary>
    public bool FireBlocked { get; init; }

    /// <summary>Whether the character was exhausted, which its melee attacks show.</summary>
    public bool Exhausted { get; init; }
}

/// <summary>
/// The character's mood (<c>FPendulumMoodState.Update</c>), simulated each tick from the item in hand and the inventory as
/// they were after the tick before: an action keeps the character in combat for a while; aiming, a switch and a reload
/// hold the cooldown.
/// </summary>
public sealed partial class RaidWeapons
{
    private readonly Dictionary<uint, PawnMood> _moodByFrame = [];
    private PawnMood _mood = PawnMood.Initial;

    /// <summary>The character's mood after a tick (the latest one for a tick not simulated yet).</summary>
    /// <param name="frame">The tick.</param>
    /// <returns>The mood.</returns>
    public PawnMood Mood(uint frame) => _moodByFrame.GetValueOrDefault(frame, _mood);

    /// <summary>Steps the mood for <paramref name="frame"/> from the hand and weapon state after the tick before.</summary>
    private void AdvanceMood(uint frame, MoodInput input)
    {
        PawnMood mood = _mood;
        float cooldown = mood.CooldownSeconds;
        bool hold = false;
        HandState hand = State(frame - 1);
        bool equipping = hand.Target is not null;
        if (mood.Combat)
        {
            if (equipping)
            {
                hold = true;
            }
            else if (mood.LastEquipped)
            {
                cooldown = Arm(cooldown, MoodStateParameters.CombatSeconds);
            }
        }

        if (input.Zoom)
        {
            cooldown = Arm(cooldown, MoodStateParameters.CombatSeconds);
            hold = true;
        }

        bool fired = mood.LastFired;
        bool reloaded = mood.LastReloaded;
        Guid current = hand.Current.Item ?? DefaultItem();
        if (Equipped().FirstOrDefault(item => item?.Id == current) is { } held)
        {
            HeldFirearm gun = Get(held);
            bool reloading = gun.Reloading || gun.State == WeaponProtocol.DryFireState;
            bool firing = gun.State == WeaponProtocol.FiringState;
            if (!firing && fired)
            {
                // The shot's cooldown: a sprinting shot keeps a short one; others add the time between shots.
                double seconds = input.Sprinting ? MoodStateParameters.SprintingShotCombatSeconds
                    : MoodStateParameters.CombatSeconds + (1f / MathF.Max((float)Stats(gun).FireRate / 60f, 1e-8f));
                cooldown = Arm(cooldown, seconds);
            }

            if (mood.Combat)
            {
                if (reloading)
                {
                    hold = true;
                }
                else if (reloaded)
                {
                    cooldown = Arm(cooldown, MoodStateParameters.CombatSeconds);
                }
            }

            (fired, reloaded) = (firing, reloading);
        }
        else if (current == Hand(InventoryBlackboard.MeleeSlot)?.Id)
        {
            (fired, reloaded) = (_swing.Phase != MeleeAttackPhase.Idle, false);
            cooldown = fired ? Arm(cooldown, MoodStateParameters.MeleeCombatSeconds) : cooldown;
        }
        else if (current != DefaultUnarmed())
        {
            if (!input.PrimaryUse && fired)
            {
                cooldown = Arm(cooldown, MoodStateParameters.CombatSeconds);
            }

            (fired, reloaded) = (input.PrimaryUse, false);
        }
        else
        {
            (fired, reloaded, cooldown) = (false, false, 0f);
        }

        if (!hold)
        {
            cooldown = MathF.Max(cooldown - (float)PawnBlackboard.TickSeconds, 0f);
        }

        _mood = new PawnMood(cooldown, cooldown > MoodStateParameters.CombatThresholdSeconds || fired, fired, reloaded, equipping);
        _moodByFrame[frame] = _mood;
        _moodByFrame.Remove(frame - 64);
        return;

        static float Arm(float cooldown, double seconds) => (float)Math.Max(cooldown, seconds);
    }
}
