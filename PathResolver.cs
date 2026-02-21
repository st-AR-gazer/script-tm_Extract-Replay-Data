namespace ReplayDataExtractor;

internal static class PathResolver
{
    public static string ResolveExistingPath(string path, string requestFilePath)
    {
        var resolved = ResolvePath(path, requestFilePath);
        if (!File.Exists(resolved))
        {
            throw new FileNotFoundException($"File does not exist: {resolved}");
        }

        return resolved;
    }

    public static string? ResolveOutputPath(string? cliOutputPath, string? requestOutputPath, string requestFilePath)
    {
        var selected = string.IsNullOrWhiteSpace(cliOutputPath) ? requestOutputPath : cliOutputPath;
        if (string.IsNullOrWhiteSpace(selected))
        {
            return null;
        }

        return ResolvePath(selected, requestFilePath);
    }

    public static void EnsureParentDirectory(string outputPath)
    {
        var directory = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static string ResolvePath(string path, string requestFilePath)
    {
        if (Path.IsPathRooted(path))
        {
            return Path.GetFullPath(path);
        }

        var requestDirectory = Path.GetDirectoryName(Path.GetFullPath(requestFilePath));
        if (string.IsNullOrWhiteSpace(requestDirectory))
        {
            return Path.GetFullPath(path);
        }

        return Path.GetFullPath(Path.Combine(requestDirectory, path));
    }
}
