namespace ReplayDataExtractor;

internal sealed record CliArguments(bool ShowHelp, string? RequestFile, string? OutputFile)
{
    public static CliArguments Parse(string[] args)
    {
        if (args.Length == 0)
        {
            return new CliArguments(ShowHelp: true, RequestFile: null, OutputFile: null);
        }

        var showHelp = false;
        string? requestFile = null;
        string? outputFile = null;

        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            switch (arg)
            {
                case "-h":
                case "--help":
                case "/?":
                    showHelp = true;
                    break;

                case "-r":
                case "--request":
                    requestFile = ReadNextValue(args, ref index, arg);
                    break;

                case "-o":
                case "--output":
                    outputFile = ReadNextValue(args, ref index, arg);
                    break;

                default:
                    if (arg.StartsWith('-') || arg.StartsWith('/'))
                    {
                        throw new ArgumentException($"Unknown argument '{arg}'. Use --help for usage.");
                    }

                    if (requestFile is null)
                    {
                        requestFile = arg;
                    }
                    else
                    {
                        throw new ArgumentException(
                            $"Unexpected argument '{arg}'. Provide only one request file path.");
                    }

                    break;
            }
        }

        if (showHelp)
        {
            return new CliArguments(ShowHelp: true, RequestFile: requestFile, OutputFile: outputFile);
        }

        if (string.IsNullOrWhiteSpace(requestFile))
        {
            throw new ArgumentException("Missing request JSON path. Use --help for usage.");
        }

        return new CliArguments(ShowHelp: false, RequestFile: requestFile, OutputFile: outputFile);
    }

    private static string ReadNextValue(string[] args, ref int index, string option)
    {
        if (index + 1 >= args.Length)
        {
            throw new ArgumentException($"Missing value for '{option}'.");
        }

        index++;
        return args[index];
    }

    public static void PrintHelp()
    {
        Console.WriteLine("ReplayDataExtractor - extract selected fields from a .Replay.Gbx file");
        Console.WriteLine();
        Console.WriteLine("Usage:");
        Console.WriteLine("  ReplayDataExtractor.exe --request request.json [--output output.json]");
        Console.WriteLine("  ReplayDataExtractor.exe request.json");
        Console.WriteLine();
        Console.WriteLine("Request JSON fields:");
        Console.WriteLine("  replayFile (string, required): path to .Replay.Gbx");
        Console.WriteLine("  selection (object|true, required unless paths is provided): projection spec");
        Console.WriteLine("  paths (string[], optional): dot/bracket paths, auto-converted to selection");
        Console.WriteLine("  outputFile (string, optional): output json path (can be overridden by --output)");
        Console.WriteLine("  includeNulls (bool, optional, default=true)");
        Console.WriteLine("  prettyPrint (bool, optional, default=true)");
        Console.WriteLine("  maxDepth (int, optional, default=20)");
        Console.WriteLine("  maxCollectionItems (int, optional, default=100000)");
        Console.WriteLine();
        Console.WriteLine("Selection syntax:");
        Console.WriteLine("  - Object keys are property names to include");
        Console.WriteLine("  - Use true at a leaf to include full value");
        Console.WriteLine("  - Use '*' for every element in lists/arrays");
        Console.WriteLine("  - Use numeric keys like '0' to select specific list indexes");
    }
}
