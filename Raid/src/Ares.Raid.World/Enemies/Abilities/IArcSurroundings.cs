using System.Numerics;
using Ares.Common.Game.Enemies;
using Ares.Common.GameData;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Enemies.Movement;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Enemies;

namespace Ares.Raid.World.Enemies.Abilities;

/// <summary>What the ability of an ARC (<see cref="IArcAbility"/>) finds around the ARC and does to it.</summary>
internal interface IArcSurroundings
{
    /// <summary>
    /// The raid's players, the same for every ARC whose ability of one kind asks within a tick: one that another ARC just
    /// killed is still among them.
    /// </summary>
    IReadOnlyList<ArcSensedPlayer> Players { get; }

    /// <summary>The map's collision, or null.</summary>
    CollisionWorld? Collision { get; }

    /// <summary>Works out whom an explosion or a charge reaches; null when they reach no one.</summary>
    ArcBlast? Blast { get; }

    /// <summary>The players ARCs can hold on to; null when they hold on to no one.</summary>
    IArcGrabs? Grabs { get; }

    /// <summary>Where an ARC is now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>Its pose.</returns>
    ArcPose Pose(WorldArc arc);

    /// <summary>Whether an ARC is dead by now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True for a wreck.</returns>
    bool IsWreck(WorldArc arc);

    /// <summary>Whether an ARC is dead or gone from the raid by now.</summary>
    /// <param name="index">The ARC's index in <see cref="WorldArcs.All"/>.</param>
    /// <returns>True for one that fights no more.</returns>
    bool Gone(int index);

    /// <summary>Whether an ARC accompanied another, which called it to its side, and that one is gone.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True for one left alone.</returns>
    bool Abandoned(WorldArc arc);

    /// <summary>Whether an ARC sleeps, since no player is near.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True while it does.</returns>
    bool Asleep(WorldArc arc);

    /// <summary>What an ARC knows of its target, in combat or not; the situation only names a target it fights.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The perception.</returns>
    ArcPerception Perception(WorldArc arc);

    /// <summary>Whether the operator holds an ARC idle, so that its weapons leave everyone alone.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>True for one held idle.</returns>
    bool HeldIdle(WorldArc arc);

    /// <summary>Ends the hold an operator's fire pattern put on an ARC, unless the operator changed it meanwhile.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="hold">The pattern's hold.</param>
    /// <param name="previous">The one before, which the ARC gets back; null for none.</param>
    void GiveBack(WorldArc arc, ArcForcedAlertness hold, ArcForcedAlertness? previous);

    /// <summary>How far a hit tilts an ARC off its level.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The angle, in degrees; 0 for one no hit throws about.</returns>
    double Tilt(WorldArc arc);

    /// <summary>Whether nothing is above a place.</summary>
    /// <param name="place">The place, in world centimetres.</param>
    /// <returns>True under open sky.</returns>
    bool UnderOpenSky(Vector3D place);

    /// <summary>
    /// How dangerous the other living ARCs of an ARC's group, those from its spawner and the one that called it, are together
    /// (<see cref="ArcThreat"/>).
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="enough">Counted no further than past this.</param>
    /// <returns>The danger; 0 for one without a group.</returns>
    int GroupThreat(WorldArc arc, int enough);

    /// <summary>The players an ARC sees now. A target it lost sight of may be anywhere by now.</summary>
    /// <param name="arc">The ARC.</param>
    /// <returns>The players.</returns>
    IReadOnlyList<ArcSensedPlayer> SeenBy(WorldArc arc);

    /// <summary>A bullet or fragment of an ARC flies off.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="weapon">What fired it.</param>
    /// <param name="muzzle">Where it starts, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="flight">How it flies.</param>
    void Launch(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcBulletFlight flight);

    /// <summary>A missile or shell of an ARC flies off, which clients see as an actor.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="weapon">What fired it.</param>
    /// <param name="muzzle">Where it starts, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="flight">How it flies.</param>
    /// <param name="target">Where it is fired at, for a shell that bursts near there.</param>
    /// <returns>The missile.</returns>
    WorldMissile LaunchMissile(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, Vector3 velocity, double now, ArcBulletFlight flight, Vector3D target = default);

    /// <summary>A muzzle of an ARC kicks back from a shot, which clients see where the ARC has an animation for it.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="muzzle">Which of its weapon's muzzles.</param>
    void Kick(WorldArc arc, int muzzle);

    /// <summary>A shot pushes an ARC back that flies; one on the ground stands firm.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="muzzle">Where the shot leaves it, in world centimetres.</param>
    /// <param name="place">Where the shot goes, in world centimetres.</param>
    /// <param name="speed">How fast that makes it, in centimetres per second; 0 for not at all.</param>
    void Recoil(WorldArc arc, Double3 muzzle, Double3 place, double speed);

    /// <summary>Whether something a player threw or launched flies near an ARC.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="distance">How near to its frame, in centimetres.</param>
    /// <param name="speed">How fast it has to be at least, in centimetres per second.</param>
    /// <returns>True for one or more.</returns>
    bool ThrownNear(WorldArc arc, double distance, double speed);

    /// <summary>A missile of an ARC that finds its target by itself flies off, which clients see as an actor.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="weapon">What fired it.</param>
    /// <param name="muzzle">Where it starts, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="flight">How it flies.</param>
    void LaunchHoming(WorldArc arc, ArcWeapon weapon, Vector3D muzzle, double now, ArcHomingFlight flight);

    /// <summary>The players and the other ARCs an ARC's explosion reaches.</summary>
    /// <param name="arc">The ARC, which it does not reach.</param>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it goes off, in world centimetres.</param>
    /// <returns>Whom it reaches; null when explosions reach no one.</returns>
    ArcBlastHits? Reach(WorldArc arc, ArcExplosion explosion, Vector3D origin);

    /// <summary>The players and the other ARCs an ARC's explosion would reach, without it going off: nothing else notices.</summary>
    /// <param name="arc">The ARC, which it would not reach.</param>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it would go off, in world centimetres.</param>
    /// <returns>Whom it would reach; null when explosions reach no one.</returns>
    ArcBlastHits? WouldReach(WorldArc arc, ArcExplosion explosion, Vector3D origin);

    /// <summary>An ARC's explosion hurts those it reached.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="explosion">The explosion.</param>
    /// <param name="origin">Where it went off, in world centimetres.</param>
    /// <param name="hits">Whom it reached (<see cref="Reach"/>).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="type">The type of its damage.</param>
    void Hurt(WorldArc arc, ArcExplosion explosion, Vector3D origin, ArcBlastHits? hits, double now, ArcDamageType type);

    /// <summary>An ARC blows itself up: it hurts everyone it reaches and breaks. One that is dead already does not.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="explosion">Its explosion.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    void Explode(WorldArc arc, ArcExplosion explosion, double now);

    /// <summary>
    /// An ARC blows itself up once the abilities of this kind were moved on for every ARC, so that those that run out in the
    /// same tick do not depend on which comes first.
    /// </summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="explosion">Its explosion.</param>
    void ExplodeLast(WorldArc arc, ArcExplosion explosion);

    /// <summary>An ARC's flame touches a player, which burns them once the flamethrowers of every ARC were moved on.</summary>
    /// <param name="hit">The hit.</param>
    void BurnLast(ArcFlameHit hit);

    /// <summary>An ARC's charge hits a player.</summary>
    /// <param name="landing">The hit.</param>
    void Land(ArcRamLanding landing);

    /// <summary>An ARC's laser hurts a player.</summary>
    /// <param name="landing">The hit.</param>
    void Land(ArcLaserLanding landing);

    /// <summary>An ARC's laser starts to scorch the ground.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="scorch">What the laser does to the ground (game data).</param>
    /// <param name="body">The players' bodies.</param>
    /// <param name="location">The first place, in world centimetres.</param>
    /// <param name="normal">The way out of the ground there (unit).</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>The scorched ground, for the places that follow; null when its burn is not known.</returns>
    WorldScorch? Scorch(WorldArc arc, ArcLaserScorch scorch, ArcTargetBody body, Vector3D location, Double3 normal, double now);

    /// <summary>A walking ARC's body or leg runs into a player.</summary>
    /// <param name="landing">The hit.</param>
    void Land(ArcBumpLanding landing);

    /// <summary>A player is so near a charging ARC that they burn.</summary>
    /// <param name="landing">The ARC and the player.</param>
    void Land(ArcBurnLanding landing);

    /// <summary>An ARC throws a player off who stands on it.</summary>
    /// <param name="landing">The ARC, the player and the push.</param>
    void Land(ArcThrowLanding landing);

    /// <summary>An ARC alerts the others around its target to it.</summary>
    /// <param name="sender">The ARC.</param>
    /// <param name="target">The target component.</param>
    /// <param name="place">Where the target is, in world centimetres.</param>
    /// <param name="profile">How far the alert reaches, and what it does.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>How many ARCs it reached.</returns>
    int Alert(WorldArc sender, ulong target, Vector3D place, ArcAlertSignalProfile profile, double now);

    /// <summary>An ARC tells the others around itself whom it knows of.</summary>
    /// <param name="sender">The ARC.</param>
    /// <param name="target">The target component.</param>
    /// <param name="place">Where the target is, in world centimetres.</param>
    /// <param name="range">How far it reaches, from the ARC.</param>
    /// <param name="awareness">Awareness of the target it raises them to.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>How many ARCs it reached.</returns>
    int Tell(WorldArc sender, ulong target, Vector3D place, double range, double awareness, double now);

    /// <summary>The players around a place that nothing stands in front of.</summary>
    /// <param name="origin">The place, in world centimetres.</param>
    /// <param name="radius">How far from it, in centimetres.</param>
    /// <returns>Each player, and the way from the place to them.</returns>
    IReadOnlyList<ReachedPlayer> Near(Vector3D origin, double radius);

    /// <summary>An ARC throws one of its mines, which lies where it lands from then on.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="layer">Its mines.</param>
    /// <param name="from">Where from, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <returns>Raid clock when it lands; null when it lands nowhere.</returns>
    double? LayMine(WorldArc arc, ArcMineLayer layer, Vector3D from, Vector3 velocity, double now);

    /// <summary>The mines of an ARC that leaves blow up by themselves some time later.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    void TimeOutMines(WorldArc arc, double now);

    /// <summary>An ARC throws a pod that bursts into seekers.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="strike">Its pods.</param>
    /// <param name="from">Where from, in world centimetres.</param>
    /// <param name="velocity">Its velocity, in centimetres per second.</param>
    /// <param name="target">The target component of whom it is meant for.</param>
    /// <param name="targetAt">Where they were last known to be.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    void ThrowPod(WorldArc arc, ArcTrailStrike strike, Vector3D from, Vector3D velocity, ulong target, Vector3D targetAt, double now);

    /// <summary>An ARC calls others in: a group is drawn, which arrives around the point below the ARC.</summary>
    /// <param name="caller">The ARC.</param>
    /// <param name="arrival">Which groups come, and how.</param>
    /// <param name="roamRadius">How far from there they roam once they calmed down, in centimetres.</param>
    /// <param name="target">The component of the target they come for.</param>
    /// <param name="targetPlace">Where the target is, in world centimetres.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    /// <param name="toItsSide">Whether they stay with the ARC, which counts them (<see cref="ArcBackup"/>).</param>
    void CallIn(WorldArc caller, ArcArrivalProfile arrival, double roamRadius, ulong target, Vector3D targetPlace, double now, bool toItsSide);

    /// <summary>An ARC that left is out of the raid.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    void TakeOut(WorldArc arc, double now);

    /// <summary>Logs a fire pattern of an ARC, once its firing ended.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="pattern">How it went.</param>
    void LogPattern(WorldArc arc, ArcPatternSummary pattern);

    /// <summary>Logs what an ARC did.</summary>
    /// <param name="name">The name of the log line.</param>
    /// <param name="arc">The ARC.</param>
    /// <param name="what">What it did, as it follows the ARC's name.</param>
    /// <param name="now">Raid clock, in seconds.</param>
    void Log(string name, WorldArc arc, string what, double now);
}
