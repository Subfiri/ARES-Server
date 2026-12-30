using Ares.Raid.World.Players;
using Ares.Structs.Game.Characters;
using Ares.Structs.Game.Replication;

namespace Ares.Raid.Tests.World;

public sealed class PlayerLifeLogTests
{
    [Fact]
    public void A_give_up_logs_the_request_the_death_and_each_step_of_the_death_exit_in_order()
    {
        (ScriptedPlayer session, double at) = PlayerDeathTests.Ready();
        Assert.True(session.Member.Vitals.Down());
        session.Service(at += 0.05);
        session.PawnCall(FunctionNames.ServerForceSelfDeath, []);
        for (int step = 0; step < 5; step++)
        {
            session.Service(at += 0.05);
        }

        session.ComponentCall(DepartureTests.ControllerChannel, session.Player.Controller, PlayerClasses.SpectatorManagerComponent, DepartureTests.ReadyToSpectate(session));
        session.Service(at + 0.05);
        session.Channels.Closed();

        IReadOnlyList<string> events = session.Raid.LifeLog.Events;
        Assert.Equal(
        [
            PlayerLifeLog.Downed,
            PlayerLifeLog.GiveUpReceived,
            PlayerLifeLog.Killed,
            PlayerLifeLog.DeathShown,
            PlayerLifeLog.EndOfRoundComponentSent,
            PlayerLifeLog.EndOfRoundComponentAcknowledged,
            FunctionNames.ClientFinalizeInventory,
            FunctionNames.ClientStartEndOfRoundTransition,
            FunctionNames.ReceiveEndOfRoundJourneySummary,
            FunctionNames.EndOfRoundJourneyDataTransferComplete,
            PlayerLifeLog.ReadyToSpectateReceived,
            FunctionNames.ClientStartEndOfRound,
            PlayerLifeLog.ConnectionClosed,
        ], events.Select(entry => entry.Split(' ')[2]));

        // Each line has the world and wall-clock times; the steps after the death the milliseconds since it.
        const string Times = @" world \d+\.\d{3} utc \d{4}-\d\d-\d\dT\d\d:\d\d:\d\d\.\d{3}Z";
        Assert.Matches($"^player {session.Member.Id} {PlayerLifeLog.GiveUpReceived}{Times}$", events[1]);
        Assert.Matches($"^player {session.Member.Id} {PlayerLifeLog.Killed} {PlayerDeathCause.GaveUp}{Times}$", events[2]);
        Assert.Matches($@"^player {session.Member.Id} {FunctionNames.ClientStartEndOfRoundTransition}{Times} death\+\d+ms$", events[7]);
    }
}
