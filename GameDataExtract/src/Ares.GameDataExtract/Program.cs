using Ares.Common;
using Ares.Common.CommandLine;
using Ares.GameDataExtract;
using Ares.Structs.Core;

if (args.Length == 0 || args[0] is "--help" or "-h")
{
    Console.WriteLine(ExtractCommand.Usage);
    return args.Length == 0 ? ExtractCommand.UsageError : ExtractCommand.Success;
}

switch (args[0])
{
    case "--version":
        Console.WriteLine($"ARES-GameDataExtract {AresVersion.Current} (commit {AresVersion.Commit}, game build {GameBuild.GameDataBuildId})");
        return ExtractCommand.Success;
    case InspectCommand.ListName:
        return InspectCommand.RunList(args[1..], Console.Out, Console.Error);
    case InspectCommand.InspectName:
        return InspectCommand.RunInspect(args[1..], Console.Out, Console.Error);
}

if (args[0] != ExtractCommand.Name)
{
    Console.Error.WriteLine(ExtractCommand.Usage);
    Console.Error.WriteLine($"ARES-GameDataExtract: error: unknown command '{args[0]}'");
    return ExtractCommand.UsageError;
}

ExtractCommand command;
try
{
    command = ExtractCommand.Parse(args[1..]);
}
catch (HelpRequestedException)
{
    Console.WriteLine(ExtractCommand.Usage);
    return ExtractCommand.Success;
}
catch (CommandLineException error)
{
    Console.Error.WriteLine(ExtractCommand.Usage);
    Console.Error.WriteLine($"ARES-GameDataExtract: error: {error.Message}");
    return ExtractCommand.UsageError;
}

return command.Run(Console.Out, Console.Error);
