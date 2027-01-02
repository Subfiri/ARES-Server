# Landed extractors

[All content files](README.md) · [Content map](../content-map/README.md) (what works)

In a raid with the Close Scrutiny condition ([map conditions](map-conditions.md)), ARCs bring extractors down. The first one
starts to come down 100 seconds into the raid and takes 38 seconds. Another follows every 250 seconds, each at a place of its
own, until the map has no places left: the Blue Gate and the Spaceport have seven, the Dam and the Buried City eight.

An extractor has three rockets, each behind a hatch. It works for seven minutes. The hatches open in turn, one at a time, for
18 seconds, with 10 seconds between them. A rocket launches after 75, 85 and 97 % of the working time, and takes what is behind
its hatch with it.

A raider breaches an open hatch with the raider tool in 8 seconds. A breach that is cut short goes on from there next time.
While someone breaches, the extractor's work stands still. A breached rocket never launches, the others launch a little later,
and the hatch stays open for anyone to search. Once every rocket is breached or gone, the extractor shuts down.

A breach tells the ARCs within 100 metres where the raider is, and calls a group of ARCs. An extractor calls three groups at
most. The game files say which ones.

`landed-extractors.json` sets the rest:

| Field | Meaning |
| --- | --- |
| `waves.enabled` | `false`: an extractor calls no ARCs. Those around it still learn of the raider. |
| `waves.delaySeconds` | How long the trail of an ARC falls before it arrives, drawn for each between `min` and `max`. |
| `waves.spacing` | Distance between the places the ARCs of a group arrive at, in centimetres. |
| `waves.height` | How high above the ground flying ones arrive, in centimetres. |
| `waves.awareness` | How aware of the raider they arrive, from 0 to 255 ([ARC awareness](arc-awareness.md)). |
| `waves.roamRadius` | How far around their place they roam once they calm down, in centimetres. |
| `waveDistance` | How far from the extractor they arrive, in centimetres. |
| `shutdownSeconds` | How long an extractor takes to shut down. |

What is behind a hatch comes from the type pool `Extractor` in `loot-contents.json` ([loot](loot.md)).

## What is a guess

The game files hold the places, the times, the ARCs of a group and how a breach works, but not the server's rules. These are
ARES's guesses:

- Which place comes next is drawn, and so is the extractor's heading.
- Which hatch opens: they take turns, starting with the first, and leave out rockets that are gone or breached.
- The group is called when a breach starts, also one that is cut short. Each comes from another of the three tables.
- How the ARCs arrive, and how long the extractor takes to shut down.
- What is behind a hatch.

## What is missing

- An extractor that comes down doesn't hurt or push anyone, and neither do its thrusters.
- Bullets, ARCs and their sight go through an extractor that is still coming down, and through its rockets and hatches
  afterwards: those move. ARCs on the ground don't plan their way around it.
