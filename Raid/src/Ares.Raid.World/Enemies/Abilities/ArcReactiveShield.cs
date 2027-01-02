using System.Globalization;
using Ares.Common.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>
/// The dome of an ARC that goes up by itself (<see cref="ArcReactiveShieldProfile"/>): when the ARC lost much health in a short
/// time, or something thrown or launched comes near. It takes only so many hits, and each makes it last a little longer. The ARC
/// fires no laser while it is up, and it does not go up while the ARC fires at several targets.
/// </summary>
/// <param name="profile">How it works.</param>
/// <param name="deadEye">The ARC's laser for several targets; null for none.</param>
internal sealed class ArcReactiveShield(ArcReactiveShieldProfile profile, ArcDeadEye? deadEye) : IArcShield
{
    // Name of the log line of each time a dome goes up or down.
    private const string EventName = "raid_arc_shield";

    // The shares of its health the ARC lost lately, and when.
    private readonly Queue<(double At, double Share)> _hurt = new();

    // How many hits it has left: as many as it had when it last went down, and those that came back since.
    private int _hits = profile.Hits;

    // When it last went up and down.
    private double _upSince;
    private double _downSince = double.NegativeInfinity;

    // Why it went down where that was not told yet.
    private string? _lost;

    /// <inheritdoc/>
    public ArcShieldView View { get; private set; } = new(false, profile.Hits, false);

    /// <inheritdoc/>
    public double Radius => profile.Radius;

    /// <inheritdoc/>
    public double Height => profile.Height;

    /// <summary>Whether the ARC puts it up as soon as it may, whatever happens around it: one that was breached does.</summary>
    public Func<double, bool>? Wanted { get; init; }

    /// <inheritdoc/>
    public double Seconds { get; private set; } = profile.Seconds;

    /// <inheritdoc/>
    public double BrokeAt { get; private set; } = double.NegativeInfinity;

    /// <summary>Always: no laser leaves it.</summary>
    public bool Silences => true;

    /// <summary>Always.</summary>
    public bool StopsThrown => true;

    /// <inheritdoc/>
    public ArcAbilityKind Kind => ArcAbilityKind.Shield;

    /// <inheritdoc/>
    public bool Idle => !View.Up && _lost is null;

    /// <summary>Never: the ARC flies on.</summary>
    public bool HoldsStill => false;

    /// <summary>Never: it stops the ARC's lasers itself.</summary>
    public bool HoldsOthers => false;

    /// <inheritdoc/>
    public void Update(double now, WorldArc arc, ArcSituation situation, IArcSurroundings world)
    {
        bool off = situation.Dead || situation.Stunned;
        if (View.Up && (off || now - _upSince >= Seconds))
        {
            _hits = off ? _hits : Math.Max(0, _hits - profile.TimeOutHits);
            Lower(now, off ? "was switched off" : "ran out");
        }

        if (_lost is { } lost)
        {
            _lost = null;
            world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"lost its shield after {_downSince - _upSince:0.0} s, which {lost}, with {_hits} hits left"), now);
        }

        while (_hurt.TryPeek(out (double At, double Share) oldest) && now - oldest.At > profile.DamageSeconds)
        {
            _ = _hurt.Dequeue();
        }

        // A wreck's stays as it is.
        if (View.Up || situation.Dead)
        {
            return;
        }

        int hits = Refilled(now);
        View = View with { Hits = hits };
        if (off || hits < profile.LeastHits || now - _downSince < profile.CooldownSeconds || deadEye is { Busy: true } || world.HeldIdle(arc))
        {
            return;
        }

        bool hurt = _hurt.Sum(static each => each.Share) >= profile.DamageShare;
        bool wanted = Wanted?.Invoke(now) == true;
        if (!hurt && !wanted && !world.ThrownNear(arc, profile.Radius + profile.ObjectDistance, profile.ObjectSpeed))
        {
            return;
        }

        (_hits, _upSince, Seconds, View) = (hits, now, profile.Seconds, new ArcShieldView(true, hits, false));
        string why = hurt ? "damage" : wanted ? "its take-off" : "something thrown at it";
        world.Log(EventName, arc, string.Create(CultureInfo.InvariantCulture, $"put up its shield for {why}, with {hits} hits"), now);
    }

    /// <summary>The ARC took damage.</summary>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="share">The share of the health of its body it lost.</param>
    public void Hurt(double now, double share)
    {
        if (share > 0)
        {
            _hurt.Enqueue((now, share));
        }
    }

    /// <inheritdoc/>
    public void Struck(double now)
    {
        if (!View.Up)
        {
            return;
        }

        _hits--;
        Seconds = Math.Min(Seconds + profile.HitSeconds, profile.MostSeconds);
        View = View with { Hits = _hits };
        if (_hits > 0)
        {
            return;
        }

        BrokeAt = now;
        Lower(now, "broke", broke: true);
    }

    /// <inheritdoc/>
    public void Abandon(double now, WorldArc arc, IArcSurroundings world) => View = View with { Up = false };

    private void Lower(double now, string why, bool broke = false) => (_downSince, _lost, View) = (now, why, new ArcShieldView(false, _hits, broke));

    // Its hits by now, while it is down.
    private int Refilled(double now) => (int)Math.Min(profile.Hits, _hits + Math.Floor(Math.Max(0, now - _downSince) / profile.RefillSeconds));
}
