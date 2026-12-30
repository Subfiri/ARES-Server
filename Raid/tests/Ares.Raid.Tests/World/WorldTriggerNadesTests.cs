using Ares.Raid.World.Actors;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Physics;

namespace Ares.Raid.Tests.World;

public sealed class WorldTriggerNadesTests
{
    private static RoundShooter Owner(long id = 1) => new(id, 10, 100, default, false);

    [Fact]
    public void Defaults_expose_verified_trigger_names_and_push()
    {
        Assert.Equal("WORLDITEM_RemoteUse", TriggerNadeDefaults.RemoteUseTrigger);
        Assert.Equal("OnDetonationStart", TriggerNadeDefaults.DetonationStartTrigger);
        Assert.Equal("OnDetonationEnd", TriggerNadeDefaults.DetonationEndTrigger);
        Assert.Equal("OnDead", TriggerNadeDefaults.DeadTrigger);
        Assert.Equal("OnDisasrmed_Server", TriggerNadeDefaults.DisarmedTrigger);
        Assert.True(TriggerNadeDefaults.FriendlyFire);
        Assert.Equal(ForceMagnitude.Heavy, TriggerNadeDefaults.Push.Force);
        Assert.Equal(ForceMagnitude.Medium, TriggerNadeDefaults.Push.Reach);
    }

    [Fact]
    public void Remote_use_all_disarms_and_damages_track_lifecycle()
    {
        List<RaidTriggerNade> detonated = [];
        WorldTriggerNades nades = new(detonated.Add);

        RaidTriggerNade first = nades.Place(Owner(1), new Vector3D(10, 20, 30), new Rotator(0, 90, 0), 5.0);
        RaidTriggerNade second = nades.Place(Owner(1), default, default, 6.0);
        Assert.Equal(2, nades.All.Count);
        Assert.Equal(90, first.Rotation.Yaw);
        Assert.Equal(5.0, first.PlacedAt);

        Assert.False(nades.Disarm(first.Index, TriggerNadeDefaults.DisarmHoldDurationSeconds - 0.1));
        Assert.True(nades.Disarm(first.Index, TriggerNadeDefaults.DisarmHoldDurationSeconds));
        Assert.Contains(TriggerNadeDefaults.DisarmedTag, first.Tags);

        Assert.Equal(1, nades.RemoteUseAll(1, 10.0));
        Assert.True(nades.Damage(second.Index, TriggerNadeDefaults.MaxHealth, 10.5));
        Assert.True(second.IsDead);
        Assert.Single(detonated);
        Assert.Equal(second.Index, detonated[0].Index);
    }
}
