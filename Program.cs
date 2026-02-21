using GBX.NET;
using GBX.NET.Engines.Game;
using GBX.NET.LZO;
using ReplayDataExtractor;

return App.Run(args);

internal static class App
{
    public static int Run(string[] args)
    {
        try
        {
            var cli = CliArguments.Parse(args);
            if (cli.ShowHelp)
            {
                CliArguments.PrintHelp();
                return 0;
            }

            var request = ExtractionRequest.Load(cli.RequestFile!);
            var replayPath = PathResolver.ResolveExistingPath(request.ReplayFile, cli.RequestFile!);
            var outputPath = PathResolver.ResolveOutputPath(cli.OutputFile, request.OutputFile, cli.RequestFile!);

            Gbx.LZO = new Lzo();

            var node = Gbx.ParseNode(replayPath)
                ?? throw new InvalidOperationException($"Unable to parse node from '{replayPath}'.");
            if (node is not CGameCtnReplayRecord replay)
            {
                throw new InvalidOperationException(
                    $"Expected a replay node (CGameCtnReplayRecord), but '{replayPath}' is '{node.GetType().FullName}'.");
            }

            var extractor = new ProjectionExtractor(
                new ProjectionOptions(request.IncludeNulls, request.MaxDepth, request.MaxCollectionItems));
            var projected = extractor.ProjectRoot(replay, request.Selection);

            var json = projected?.ToJsonString(request.JsonOptions) ?? "null";

            if (outputPath is null)
            {
                Console.WriteLine(json);
            }
            else
            {
                PathResolver.EnsureParentDirectory(outputPath);
                File.WriteAllText(outputPath, json);
                Console.WriteLine($"Output written to: {outputPath}");
            }

            foreach (var warning in extractor.Warnings)
            {
                Console.Error.WriteLine($"Warning: {warning}");
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }
}
