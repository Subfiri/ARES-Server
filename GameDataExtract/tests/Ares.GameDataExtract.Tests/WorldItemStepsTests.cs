using Ares.GameDataExtract.Items;
using Ares.GameDataExtract.Properties;
using Ares.Structs.Core.Assets;

namespace Ares.GameDataExtract.Tests;

/// <summary>The timed steps of a thrown item: which one leads to which, and after how long.</summary>
public sealed class WorldItemStepsTests
{
    private const int Start = 0;
    private const int Manual = 2;

    private static readonly StructSchema s_trigger = new("WorldItemTrigger",
    [
        new PropertyField("OptionalName", PropertyType.Name),
        new PropertyField("TriggerType", PropertyType.Int32),
        new PropertyField("WithDelay", PropertyType.Float),
        new PropertyField("bDestroyItem", PropertyType.Bool),
        new PropertyField("OtherManualTriggersToRun", PropertyType.ArrayOf(PropertyType.Name)),
    ]);

    // As the Seeker Grenade has them: one way from the throw, and one from the target it found.
    private static readonly WorldItemSteps s_seeks = new(
    [
        Step("TargetFound", Manual, 0, runs: "OnSpawn"),
        Step("OnSpawn", Manual, 0.6f, runs: "OnSpawnEnd"),
        Step("OnSpawnEnd", Manual, 0.2f, destroys: true),
        Step("StartTimeOutTimer", Start, 3, runs: "OnTimeOut"),
        Step("OnTimeOut", Manual, 0, runs: "DestroyActor"),
        Step("DestroyActor", Manual, 0.5f, destroys: true),
    ]);

    [Fact]
    public void A_step_happens_after_all_that_lead_to_it()
    {
        Assert.Equal((0.6, 0.8), (s_seeks.Between("TargetFound", "OnSpawn"), s_seeks.UntilGone("TargetFound")));
        Assert.Equal(3, s_seeks.FromThrow("OnTimeOut"));
        Assert.Equal((3, 3.5), s_seeks.GivesUp());
    }

    [Fact]
    public void One_that_nothing_leads_to_never_happens()
    {
        Assert.Null(s_seeks.FromThrow("OnSpawn"));
        Assert.Null(s_seeks.Between("OnSpawn", "TargetFound"));
        Assert.Equal((true, false, false), (s_seeks.Has("OnSpawn"), s_seeks.Has("OnScatter"), s_seeks.IsEmpty));
        Assert.Null(new WorldItemSteps([Step("OnStart", Start, 1)]).GivesUp());
        Assert.True(new WorldItemSteps([]).IsEmpty);
    }

    [Fact]
    public void Steps_that_lead_back_to_themselves_end_nowhere()
    {
        WorldItemSteps rounds = new([Step("There", Start, 1, runs: "Back"), Step("Back", Manual, 1, runs: "There")]);

        Assert.Null(rounds.GivesUp());
        Assert.Equal(2, rounds.FromThrow("Back"));
    }

    private static PropertyBag Step(string name, int type, float delay, string? runs = null, bool destroys = false)
    {
        Dictionary<string, object> values = new() { ["OptionalName"] = name, ["TriggerType"] = type, ["WithDelay"] = delay, ["bDestroyItem"] = destroys };
        if (runs is not null)
        {
            values["OtherManualTriggersToRun"] = (object[])[runs];
        }

        return new PropertyBag(s_trigger, values);
    }
}
