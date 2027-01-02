# WalkTraining

[Back to ARES-Server](../README.md) · [Contributing](../CONTRIBUTING.md)

Teaches an ARC to walk, measures how it walks and makes videos of it. No server needs this: it is for whoever works on a way
of walking and wants to know whether it got better. So far it looks at the Leaper's calm walk.

It uses the physics, the senses and the networks of the raid itself (`Ares.Raid.World`), so what is learned and measured here is
what a raid would show.

It needs the [game data](../docs/game-data.md) you extracted from your own copy of the game. The body of the Leaper and the ground
of the maps come from there and are never part of this repository. Don't share files with either in them.

## Measuring

```sh
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- measure --data <folder>
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- climb --data <folder>
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- survey --data <folder> --save <file>
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- speed --data <folder>
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- videos --data <folder> --out <folder>
```

Without more they look at the walk the raid works out by itself. `--walk <file>` takes a learned one instead.

- `measure` prints the numbers of the walk. `--save <file>` writes them, and `--targets <file>` scores the walk against such a file.
- `climb` lets it walk over eleven kinds of made-up ground, each with ten levels from tame to harder than any ARC can cross, and
  says how many levels it gets over. Only compare walks that physics moves: nothing can topple the one the raid works out.
  `--places <file>` also lets it try the stretches `survey` kept.
- `survey` measures the ground of all maps wherever spawners send the Leaper, and keeps the hardest stretches in a file.
- `videos` needs [Blender](https://www.blender.org/) 5 and ffmpeg.

## Learning

Many Leapers walk at once, each with the body, the senses and the physics of a raid, and one network decides for all of them. What
comes of it is rewarded or costs something, and the network learns from that (Soft Actor-Critic). It starts with random numbers.

### What you need

- **Your own extracted game data** of the build this version of ARES supports: the folder `ARES-GameDataExtract extract` writes, as
  [for a server](../docs/game-data.md). Nothing of its `--older-game` option is needed.
- **The .NET 10 SDK** (version in [`global.json`](../global.json)), git and **Python 3.10 or newer**. This was made with 3.12.
- **A graphics card** PyTorch can use, with about 5 GB free. It also works without one, only many times slower.
- **Memory:** about 8 GB free for the recipes here.
- Nothing of it needs a server, an account or the game to run.

It was only tried on Linux with an AMD card (a Ryzen 7 9800X3D and a Radeon with 16 GB). Windows, NVIDIA cards and other AMD cards
should work, as nothing in it is made for one of them, but nobody tried yet. The times below are of this computer, with 12 threads.

### Setting it up

All commands are for the folder of your ARES-Server clone.

1. Make a Python environment of its own, and turn it on in every terminal you learn in:

   ```sh
   python3 -m venv WalkTraining/learning/venv
   source WalkTraining/learning/venv/bin/activate
   ```

   On Windows: `py -m venv WalkTraining\learning\venv`, then `WalkTraining\learning\venv\Scripts\activate`.
2. Put PyTorch into it. Take the line for your computer. [PyTorch's own page](https://pytorch.org/get-started/locally/) knows
   newer ones and which cards they work with:

   ```sh
   pip install numpy
   pip install torch==2.14.1 --index-url https://download.pytorch.org/whl/rocm7.2   # AMD on Linux
   pip install torch==2.14.1 --index-url https://download.pytorch.org/whl/cu130     # NVIDIA, Linux and Windows
   pip install torch==2.14.1 --index-url https://download.pytorch.org/whl/cpu       # no card
   ```

   There is no AMD line for Windows: this index only has packages for Linux. Without one it learns on the processor.

   With a card that is a download of several GB, which can take a while, and up to 15 GB on the disk. On Linux pip unpacks it in
   `/tmp`; if that is too small, put `TMPDIR=<another folder>` before the command.

   This says whether it knows your card, with `True` at the end. `False` means that it learns on the processor. AMD cards may also
   print `(null): No such file or directory`, which means nothing:

   ```sh
   python -c "import torch; print(torch.cuda.is_available())"
   ```
3. Get Emote, the library that does the learning, at the commit this was made with, and what it uses:

   ```sh
   git clone https://github.com/EmbarkStudios/emote WalkTraining/learning/emote
   git -C WalkTraining/learning/emote checkout 42316c2754384986a63a0f0c1cd6042def3458b9
   pip install tensorboard psutil onnx atomicwrites cloudpickle
   ```

   Don't install Emote itself: it asks for versions of PyTorch that are years old, and works with this one from its folder.

### First the small test

It learns to keep standing while it gets pushed, which shows whether everything works:

```sh
python WalkTraining/learning/train.py WalkTraining/learning/recipes/leaper-stand.json --data <folder>
```

`<folder>` is your game data. The first start also builds the C# part, which takes a minute. Then there is a line every 20 seconds.
Look at `fell`, the share of tries that ended in a fall: it starts at about 0.5 and is below 0.05 after a minute. It ends by itself
after 15 million decisions, which took about 4 minutes here (60,000 to 75,000 a second). Without a graphics card it was about
11,000 a second with 6 threads, so some 25 minutes.

When `fell` doesn't come down, or it stops with an error, something is wrong with the setup, and the walk won't work either.

### Then the walk

```sh
python WalkTraining/learning/train.py WalkTraining/learning/recipes/leaper-walk.json --data <folder> --targets WalkTraining/learning/recipes/leaper-aims.json
```

It takes about 67 minutes here (22,000 decisions a second) and ends by itself after 90 million decisions. What you should see:

| After | |
| --- | --- |
| 1 minute | It falls in every try (`fell 1.00`) |
| 4 minutes | It walks about as fast as it is told (`253 of 250 cm/s`), and `fell` is below 0.05 |
| 19 minutes | Hard ground begins at 25 million decisions. It measures the maps first, which takes a moment. It gets slower and falls again, as the ground gets harder for whoever gets along |

**How good is it?** A walk at 2.8 to 3 metres a second with full strides of 3.5 to 3.8 metres and with weight. The walks saved in the
last quarter of an hour got over six of the ten levels of made-up ground on average (6.0 to 6.5), and arrived in 42 to 49 of 60 tries
on the ten hardest stretches of the maps. It is not done. It lifts its front left leg too high and falls on ground that is really
hard. Whether longer makes it better is open: a run of nearly the same recipe got worse after 100 million decisions. That is why this
one ends where it does.

A third of its tries on hard ground are on the maps of your game data (`"maps"` among the `grounds` of a recipe), wherever spawners
send it, but never on the stretches that `survey` picks. Without them it forgot the ground of the maps the longer it learned. They
take about 3 GB of memory.

Ctrl+C saves and ends a run, and the same command goes on with it. `--minutes` stops it by itself, `--threads` says how much of the
processor it may use, and `--pause-for <programs>` makes it stand aside while one of these programs runs, such as a game.

A run writes into `learning/runs/<recipe>`:

| File | What it is |
| --- | --- |
| `log.csv` | How it gets along: speed, falls, every kind of reward |
| `scores.csv` | The score of every saved walk, with `--targets` |
| `walks/*.json` and `*.weights` | The saved walks, as plain numbers, named after how many million decisions they learned from |
| `state.pt` | Everything needed to go on. It stays on your computer |

To look at a walk, next to the one the raid works out by itself (this needs [Blender](https://www.blender.org/) 5 and ffmpeg):

```sh
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- videos --data <folder> --out <folder for videos> --clip flat-side --walk WalkTraining/learning/runs/leaper-walk/walks/<number>.json
```

Without `--clip` it makes all clips. This says how hard the ground is it gets over:

```sh
dotnet run -c Release --project WalkTraining/src/Ares.WalkTraining.Tool -- climb --data <folder> --walk WalkTraining/learning/runs/leaper-walk/walks/<number>.json
```

Watch the videos, and don't trust the score alone: a walk can have all the right numbers and still look dead.

### Recipes, and sending one in

A recipe is all there is to a walk: the size of the network, what the Leapers are told to do and when it changes, what is rewarded,
the made-up walk it is to look like, and the seed. Copy one, change it and give the copy to `train.py`. The same recipe gives a
similar walk again, though not the very same one, because graphics cards don't count alike.

If yours walks better, or if anything here doesn't work, open an [issue](https://github.com/NobodyByName/ARES-Server/issues) with the
recipe, the table `climb` prints and a video of made-up ground. Trained walks are not merged as files: we train again from the recipe.
Never send `state.pt` or your game data to anybody, and don't use a `state.pt` from somebody else.

The aims in the recipes and in `leaper-aims.json` are round numbers, set by hand from how a Leaper walks in the game. The rewards
are the usual ones for robots with legs, and `rewards.py` and `style.py` name the papers.

### Emote's licence

Emote is by Embark Studios. Its repository has an Apache 2.0 and an MIT licence, and its `pyproject.toml` says MIT. Its
`emote/utils/gamma_matrix.py` comes from [agency](https://github.com/jackharmer/agency) (MIT). Nothing of it is part of this repository.

## How it works

| Folder | What it does |
| --- | --- |
| `Places` | Where it walks: level ground, curves, slopes, steps, rubble, a push from the side, ten minutes without a stop, made-up ground with levels, and stretches of a map |
| `Recording` | Lets a way of walking walk over a place and keeps where every part was. The same seed gives the same walk |
| `Measuring` | Turns that into numbers: speed, step cycle, order of the feet, how they stand, lift, slide and stride, body, joints, effort, falls |
| `Scoring` | Compares numbers with what they should be |
| `Videos` | Cuts clips out of walks, drawn by `video/render_walk.py` from plain shapes |
| `Learning` | Many ARCs that learn at once. `learning/` has the part in Python, which shares a file in memory with it |

A `WalkCandidate` is a way of walking: the computed one, or a network. `WalkSuite` lets candidates walk over the places, and
`WalkLadder` over the made-up ground. ARCs never learn on the very ground they are measured at.

## The score

A target is a number with the spread it has from walk to walk. A number that is as near as another walk of the same kind
would be costs nothing; beyond that it costs its distance in spreads, 10 at most. The spread is never taken smaller than what
somebody who watches would notice (`Fine` of a `WalkMeasure`): those limits are estimates. Every topic counts the same at a
place, and every place counts the same. Look at the legs, the topics and the worst numbers too: a good sum can hide one bad leg.
