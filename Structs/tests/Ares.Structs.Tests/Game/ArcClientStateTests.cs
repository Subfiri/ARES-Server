using Ares.Structs.Game.Enemies;
using Ares.Structs.Game.Pendulum;
using Ares.Structs.Game.Scripts;

namespace Ares.Structs.Tests.Game;

/// <summary>
/// Whether each ARC's blackboard holds the states its client class reads. The client updates all its ARCs in one loop, and a
/// state it does not find can end that loop for the ARCs after it.
/// </summary>
public sealed class ArcClientStateTests
{
    // The rotation, the two velocities and the location, which every movement state starts with.
    private const int MotionFields = 10;

    // Every ARC's first slots: damage, turret aim, parts, debris, AI state and timers.
    private const int LastSharedSlot = 5;

    private const int Animations = ArcAnimations.DescriptorId;
    private const int Explosions = ArcExplosions.DescriptorId;
    private const int Landing = 20;
    private const int Dispersion = 33;
    private const int StepCycle = ArcStepCycle.DescriptorId;
    private const int Feet = ArcFeet.DescriptorId;
    private const int LegAngles = ArcLegAngles.DescriptorId;

    /// <summary>An ARC's client class names the state it reads its movement from.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="state">The script class of the state.</param>
    [Theory]
    [InlineData("comet", "URollBotMovementNetStateWith2TractionControlWheels")]
    [InlineData("pop", "USurfaceTrackNetState")]
    [InlineData("fireball", "USurfaceTrackNetState")]
    [InlineData("surveyor", "USurfaceTrackNetState")]
    [InlineData("tick", "UConstructableDesiredVelocityMovementIntentNetState")]
    public void An_arcs_movement_is_the_state_its_client_class_names(string arc, string state)
    {
        ArcBlackboard blackboard = Blackboard(arc);
        PendulumVariable transform = Assert.Single(blackboard.InitialState, variable => variable.Slot == blackboard.TransformSlot);

        Assert.Equal(MotionFields + ScriptFields(state), PendulumRegistry.Descriptors[transform.DescriptorId].Fields.Count);
    }

    /// <summary>An ARC has a state for each component of its client class that keeps one.</summary>
    /// <param name="arc">The ARC.</param>
    /// <param name="states">The states' descriptors, in order, without its movement and those every ARC has.</param>
    [Theory]
    [InlineData("wasp", Animations, Dispersion)]
    [InlineData("hornet", Animations, Explosions)]
    [InlineData("firefly", Animations, Explosions)]
    [InlineData("rocketeer", Animations, Explosions, Dispersion)]
    [InlineData("snitch", Animations, Explosions)]
    [InlineData("spotter", Animations, Explosions)]
    [InlineData("pop", Animations, Explosions)]
    [InlineData("fireball", Animations)]
    [InlineData("comet", Animations, Explosions)]
    [InlineData("surveyor", Animations)]
    [InlineData("tick", Explosions)]
    [InlineData("shredder", Animations)]
    [InlineData("skulker", Animations, Landing, Dispersion, LegAngles)]
    [InlineData("leaper", Animations, Dispersion)]
    [InlineData("bastion", Animations, Dispersion)]
    [InlineData("bombardier", Animations)]
    [InlineData("bully", Animations)]
    [InlineData("queen", Animations, Dispersion, StepCycle, Feet)]
    [InlineData("matriarch", Animations, Dispersion, StepCycle, Feet)]
    [InlineData("turret", Dispersion)]
    [InlineData("sentinel", Dispersion)]
    [InlineData("frigatecannon", Animations)]
    public void An_arc_has_the_states_of_its_client_classs_components(string arc, params int[] states)
    {
        ArcBlackboard blackboard = Blackboard(arc);
        IEnumerable<PendulumVariable> own = blackboard.InitialState.Where(variable => variable.Slot > LastSharedSlot && variable.Slot != blackboard.TransformSlot);

        Assert.Equal(states, own.Select(variable => variable.DescriptorId).Order());
    }

    private static ArcBlackboard Blackboard(string arc) => Assert.Single(Arcs.All, known => known.Name == arc).Blackboard;

    // How many fields a script class and its script super classes add: one for a number, three for a vector.
    private static int ScriptFields(string name) => ScriptTypes.ByName.TryGetValue(name, out ScriptTypeDefinition? type)
        ? type.Members.Sum(member => member.Type.TypeName is "FABFloat" or "FABInt" ? 1 : 3) + ScriptFields(type.Super ?? "")
        : 0;
}
