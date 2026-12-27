using System.Numerics;
using Ares.Common.GameData;
using Ares.Common.Maps;
using Ares.Common.Testing;
using Ares.Raid.Tests.World.Collision;
using Ares.Raid.World.Collision;
using Ares.Raid.World.Quests;
using Ares.Structs.Core.Geometry;
using Ares.Structs.Game.Collision;
using Ares.Structs.Game.World;

namespace Ares.Raid.Tests.Quests;

/// <summary>What a photo has to show of a target for it to count.</summary>
public sealed class PhotoTargetsTests
{
    private const string Tower = "DA_Photo_Tower";

    // A box four metres wide and high, ten metres ahead of the camera.
    private static readonly QuestPhotoTarget s_target = Target(new Vector3D(1000, 0, 500), 200);
    private static readonly Vector3D s_camera = new(0, 0, 500);

    [Theory]
    [InlineData(0, 0, PhotoVerdict.Shown)]
    [InlineData(30, 0, PhotoVerdict.Shown)]
    [InlineData(40, 0, PhotoVerdict.OutOfFrame)]
    [InlineData(-40, 0, PhotoVerdict.OutOfFrame)]
    [InlineData(180, 0, PhotoVerdict.OutOfFrame)]
    [InlineData(0, 20, PhotoVerdict.Shown)]
    [InlineData(0, 30, PhotoVerdict.OutOfFrame)]
    [InlineData(0, -30, PhotoVerdict.OutOfFrame)]
    public void It_has_to_be_in_the_frame(double yaw, double pitch, PhotoVerdict verdict) =>
        Assert.Equal(verdict, PhotoTargets.Judge(s_target, new PhotoView(s_camera, new Rotator(pitch, yaw, 0), 48.5), null));

    [Fact]
    public void It_has_to_fill_enough_of_the_photo_which_a_longer_lens_does_from_farther_away()
    {
        Vector3D far = new(-5000, 0, 500);
        Assert.Equal(PhotoVerdict.TooSmall, Judge(far, 48.5));
        Assert.Equal(PhotoVerdict.Shown, Judge(far, 10.3));
        Assert.Equal(PhotoVerdict.TooFar, Judge(new Vector3D(-19100, 0, 500), 1));
        Assert.Equal(PhotoVerdict.Inside, Judge(new Vector3D(900, 0, 500), 48.5));
    }

    [Fact]
    public void Something_in_front_hides_it_but_not_what_is_in_its_own_place()
    {
        Assert.Equal(PhotoVerdict.Shown, Judge(s_camera, 48.5, Wall(1000, 300)));
        Assert.Equal(PhotoVerdict.Shown, Judge(s_camera, 48.5, Wall(1500, 300)));
        Assert.Equal(PhotoVerdict.Hidden, Judge(s_camera, 48.5, Wall(500, 300)));

        // One that only covers the middle leaves four of the five points.
        Assert.Equal(PhotoVerdict.Shown, Judge(s_camera, 48.5, Wall(500, 20)));
    }

    [Fact]
    public void The_targets_of_a_map_are_found_by_the_numbers_of_goals()
    {
        QuestTargets names = QuestGoals.Targets([new QuestTarget(7, Tower, QuestTargetKind.Photo), new QuestTarget(8, "DA_Photo_Elsewhere", QuestTargetKind.Photo)]);
        PhotoTargets targets = PhotoTargets.Of(names, new SyntheticGameData().WithMap(map => map with { QuestPhotoTargets = [s_target] }).Build().Maps[0]);
        Assert.Equal(s_target, Assert.Single(targets.Find(7)));
        Assert.Empty(targets.Find(8));
        Assert.Empty(targets.Find(9));
    }

    private static PhotoVerdict Judge(Vector3D from, double fieldOfView, CollisionWorld? collision = null) =>
        PhotoTargets.Judge(s_target, new PhotoView(from, default, fieldOfView), collision);

    private static QuestPhotoTarget Target(Vector3D centre, double half) => new("/Game/Cell", "Tower", [Tower], centre, centre, new Vector3D(half, half, half));

    // A wall across the view, half as thick as a metre, so far either way from the middle of the target.
    private static CollisionWorld Wall(double x, float half)
    {
        MapCollisionBuilder builder = SyntheticMaps.Builder();
        builder.AddPlacement(builder.AddBody(SyntheticMaps.Body("wall", boxes: [SyntheticMaps.Box(new Vector3(25, half, half))])), builder.AddCell("/Game/Cell", []),
            SyntheticMaps.At(x, 0, 500), CollisionChannelMask.Of(CollisionChannel.Visibility));
        return new CollisionWorld(builder.Build());
    }
}
