using System.Globalization;
using System.Text.Json;
using Ares.Structs.Game.Enemies;
using Ares.WalkTraining;
using Ares.WalkTraining.Learning;
using Ares.WalkTraining.Places;
using Ares.WalkTraining.Scoring;
using Ares.WalkTraining.Videos;

const string Help = """
    Measures how the Leaper walks, over the same places every time, and lets many learn to walk.

      ARES-WalkTraining measure --data <folder> [--map <world>] [--seeds <count>] [--targets <file>] [--save <file>]
      ARES-WalkTraining speed   --data <folder> [--place <name>]
      ARES-WalkTraining videos  --data <folder> --out <folder> [--clip <name>] [--places <file>] [--blender <program>] [--ffmpeg <program>]
      ARES-WalkTraining climb   --data <folder> [--places <file>]
      ARES-WalkTraining survey  --data <folder> --save <file> [--count <count>]
      ARES-WalkTraining field   --data <folder> --share <file> --lesson <file> --exercise <file> [--count <count>] [--seed <number>]

      --data      the folder ARES-GameDataExtract wrote from your copy of the game
      --threads   how many threads it may use (all by default)
      --walk      a walk that was learned (its .json file), instead of the one a raid works out by itself
      --map       also measures stretches of this map's ground, such as TheDam_02_P
      --targets   compares the walk with the numbers of this file
      --table     adds the scores to this table (.csv)
      --save      writes the numbers as such a file
      --script    draws with another Blender script than render_walk.py

    climb tries made-up ground that gets harder and harder, and says how far the walk gets.
    survey measures the ground of all maps, and keeps the hardest stretches in a file. climb and videos also take those with --places. Such videos show the game's own ground.
    field is what learning/train.py starts: it moves the Leapers that learn and shares a file in memory with it.
    """;

Dictionary<string, string> options = [];
for (int index = 1; index + 1 < args.Length; index += 2)
{
    options[args[index]] = args[index + 1];
}

if (args.Length % 2 == 0 || !options.TryGetValue("--data", out string? folder))
{
    Console.WriteLine(Help);
    return 2;
}

int threads = Number("--threads", Environment.ProcessorCount);
WalkData data = WalkData.Load(folder);
WalkSubject leaper = WalkSubject.Of(Arcs.Leaper, data.Game, data.Content);
WalkCandidate walk = options.TryGetValue("--walk", out string? learned) ? WalkCandidate.Learned(Path.GetFileNameWithoutExtension(learned), WalkLesson.Load(leaper, learned)) : WalkCandidate.Computed();
switch (args[0])
{
    case "measure":
        WalkPlace[] places = [.. WalkPlaces.All, .. options.TryGetValue("--map", out string? map) ? MapWalkPlaces.Of(leaper, data, map) : []];
        IReadOnlyList<WalkRun> runs = new WalkSuite(leaper, threads).Run(walk, places, [.. Enumerable.Range(1, Number("--seeds", 4))]);
        Console.WriteLine(WalkReport.Numbers(runs, places[0].Name));
        if (options.TryGetValue("--targets", out string? targets))
        {
            WalkScore score = WalkScore.Of(WalkTargets.Load(targets), runs);
            Console.WriteLine(WalkReport.Scores([(walk.Name, score)]));
            Console.WriteLine(WalkReport.Worst(score, score.Places.Keys.First(), 20));
            if (options.TryGetValue("--table", out string? table))
            {
                (string titles, string row) = WalkReport.Row(walk.Name, score, runs);
                File.AppendAllText(table, (File.Exists(table) ? "" : titles + "\n") + row + "\n");
            }
        }

        if (options.TryGetValue("--save", out string? save))
        {
            WalkTargets.From(walk.Name, runs).Save(save);
        }

        return 0;
    case "climb":
        Console.WriteLine(WalkLadder.Table([WalkLadder.Climb(leaper, walk, threads)]));
        if (options.TryGetValue("--places", out string? stretches))
        {
            Console.WriteLine(WalkLadder.Arrivals(leaper, [walk], MapWalkPlaces.Load(stretches, data), Number("--seeds", 6), threads));
        }

        return 0;
    case "speed":
        foreach (int count in new[] { 1, threads }.Distinct())
        {
            WalkSpeed speed = WalkSpeed.Measure(leaper, walk, WalkPlaces.Find(options.GetValueOrDefault("--place", "flat")), count, seconds: 5);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{speed.Threads} threads: {speed.Steps:n0} steps and {speed.Decisions:n0} decisions a second"));
        }

        return 0;
    case "videos" when options.TryGetValue("--out", out string? output):
        WalkVideos videos = new(leaper, output)
        {
            Blender = options.GetValueOrDefault("--blender", "blender"),
            Ffmpeg = options.GetValueOrDefault("--ffmpeg", "ffmpeg"),
            Script = options.GetValueOrDefault("--script", WalkVideos.OwnScript),
            Threads = threads,
        };
        foreach (WalkClip clip in WalkClip.All.Where(clip => options.GetValueOrDefault("--clip", clip.Name) == clip.Name))
        {
            Console.WriteLine(videos.Make(clip, learned is null ? [walk] : [walk, WalkCandidate.Computed()]));
        }

        foreach (WalkPlace stretch in options.TryGetValue("--places", out string? shown) ? MapWalkPlaces.Load(shown, data) : [])
        {
            Console.WriteLine(videos.Make(WalkClip.Of(stretch), learned is null ? [walk] : [walk, WalkCandidate.Computed()], stretch));
        }

        return 0;
    case "survey" when options.TryGetValue("--save", out string? kept):
        Survey survey = Survey.Of(leaper, data);
        Console.WriteLine(survey.Table());
        MapWalkPlaces.Save(kept, survey.Hardest(Number("--count", MapWalkPlaces.Measured)));
        return 0;
    case "field" when options.TryGetValue("--share", out string? share) && options.TryGetValue("--lesson", out string? lesson) && options.TryGetValue("--exercise", out string? exercise):
        using (WalkField field = new(leaper, WalkLesson.Parse(File.ReadAllText(lesson)), WalkExercise.Parse(File.ReadAllText(exercise)), Number("--count", 512), threads, Number("--seed", 1), share, () => MapWalkPlaces.ToLearn(leaper, data)))
        {
            // It answers each line with one, the first one with what is where in the file, and ends with the one who asks.
            Console.WriteLine(JsonSerializer.Serialize(field.Layout, JsonSerializerOptions.Web));
            while (Console.ReadLine() is { } line)
            {
                if (line.Length > 0)
                {
                    field.Change(WalkExercise.Parse(line));
                }
                else
                {
                    field.Step();
                }

                Console.WriteLine();
            }
        }

        return 0;
    default:
        Console.WriteLine(Help);
        return 2;
}

int Number(string name, int otherwise) => options.TryGetValue(name, out string? value) ? int.Parse(value, CultureInfo.InvariantCulture) : otherwise;
