# Extraction capsules

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

At the extraction points of Pendola Pass a console calls a capsule. It lands somewhere nearby, players get into its three
pods, and it flies off with them. `extraction-capsules.json` sets when it leaves and what it does to players and ARCs.

| Field | Meaning |
| --- | --- |
| `departure.openSeconds` | How long a landed capsule stays when nobody gets in. |
| `departure.firstPlayerSeconds` | How long it still stays once the first player is in a pod. |
| `departure.graceSeconds` | How long it waits after the latest use of a pod, when it is due to leave. |
| `departure.greatestGraceSeconds` | The longest that uses of the pods can keep it waiting. |
| `podProtection` | `true`: nothing hurts a player in a pod. |
| `noise.enabled` | `false`: ARCs don't hear capsules. |
| `noise.departureSeconds` | How long after its lift-off they still hear it, at the place it stood. They always hear it come down. |

As in the game files, a player in a pod sits still: they can't move, jump, shoot or change weapons until they get out with the
button (which a downed player can't use), ARCs don't notice them, and a downed one stops bleeding. `podProtection` doesn't change
that.

A time in `departure` set to `null` is the game's own: 120 seconds, 12, 5 and 20. How far the noise carries is set for
each ARC, with `elevatorCall` and `elevatorDeparture` ([ARC awareness](arc-awareness.md#hearing)).

## What is a guess

The game files hold the times and the places, but not the server's rules. These are ARES's guesses. The code marks each with
its number.

1. The capsule exists as soon as the press on the console has run, and players then see when it lands.
2. Each raid draws the landing spots at random. A new capsule never takes the spot of one that is still flying away.
3. The first player in a pod brings the departure forward. It stays that way when they get out again.
4. Using a pod keeps a capsule that is due waiting, even when the player stops halfway.
5. Whoever is still getting in when the capsule leaves stays behind. Whoever is getting out leaves with it.
6. The console can call the next capsule once the players of the last one are out of the raid, while that one still flies.
7. A player in a pod can get out again after 4.3 seconds.
8. The door of a pod moves when the player is in or out, not when they start.
9. A pod opens for the others when its player dies or disconnects while the capsule stands on the ground. A stun stops a
   player from getting in, but doesn't throw them out.
10. Nothing hurts a player in a pod.
11. The consoles take no part in the shutdowns of a raid's last minutes: they all shut down when the time runs out.
12. ARCs hear a capsule like an elevator, while it comes down and for 10 seconds after its lift-off.
13. The server stops sending a player their own character while they are in a pod, until they look at the way out. From then on
    it sends them the character as it sits there: facing the capsule, wherever they look.
14. Whoever disconnects from a pod after the lift-off has extracted.
15. A capsule called just before the time runs out leaves early enough to have taken its players when the raid ends. It
    doesn't wait for anyone then.
16. While the capsule flies off, the other players see a character in a pod lean over with it. The angle is that of the capsule's
    own animation.
17. A capsule that touches down pushes players away in even steps: hardest right below it, weaker towards the edge at 4 m.
18. It clears away everything raiders put up within 6 m: mines, barricades and ziplines.

`extraction-capsules.json` changes 3, 4, 10 and 12. The others are fixed.

A capsule touches down about a second before its pods can be used. It then pushes away the players within 4 m, and the mines,
barricades and ziplines that raiders put up within 6 m are gone.

Missing: a player who still stands under the capsule after the push isn't moved out of the way, and one who hooked themselves to
it with a Snap Hook only leaves with it when they are close enough to its hull.
