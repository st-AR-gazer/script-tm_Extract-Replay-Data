using System.Text.Json;
using System.Text.Json.Nodes;

namespace ReplayDataExtractor;

internal sealed record ExtractionRequest(
    string ReplayFile,
    JsonNode Selection,
    string? OutputFile,
    bool IncludeNulls,
    bool PrettyPrint,
    int MaxDepth,
    int MaxCollectionItems)
{
    public JsonSerializerOptions JsonOptions => new()
    {
        WriteIndented = PrettyPrint
    };

    public static ExtractionRequest Load(string requestFilePath)
    {
        if (!File.Exists(requestFilePath))
        {
            throw new FileNotFoundException($"Request file not found: {requestFilePath}");
        }

        var requestJson = File.ReadAllText(requestFilePath);
        var rootNode = JsonNode.Parse(requestJson) as JsonObject
            ?? throw new InvalidOperationException("Request JSON must be an object.");

        var replayFile = RequireString(rootNode, "replayFile");

        var selectionNode = rootNode["selection"]?.DeepClone();
        if (selectionNode is null && rootNode["paths"] is JsonArray pathsArray)
        {
            selectionNode = PathSelectionBuilder.FromPaths(pathsArray);
        }

        if (selectionNode is null)
        {
            throw new InvalidOperationException("Request must include 'selection' or 'paths'.");
        }

        var outputFile = ReadOptionalString(rootNode, "outputFile");
        var includeNulls = ReadBool(rootNode, "includeNulls", defaultValue: true);
        var prettyPrint = ReadBool(rootNode, "prettyPrint", defaultValue: true);
        var maxDepth = ReadInt(rootNode, "maxDepth", defaultValue: 20, min: 1, max: 512);
        var maxCollectionItems = ReadInt(rootNode, "maxCollectionItems", defaultValue: 100_000, min: 1, max: 10_000_000);

        return new ExtractionRequest(
            ReplayFile: replayFile,
            Selection: selectionNode,
            OutputFile: outputFile,
            IncludeNulls: includeNulls,
            PrettyPrint: prettyPrint,
            MaxDepth: maxDepth,
            MaxCollectionItems: maxCollectionItems);
    }

    private static string RequireString(JsonObject root, string propertyName)
    {
        var value = ReadOptionalString(root, propertyName);
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new InvalidOperationException($"Request property '{propertyName}' is required.");
        }

        return value;
    }

    private static string? ReadOptionalString(JsonObject root, string propertyName)
    {
        var node = root[propertyName];
        if (node is null)
        {
            return null;
        }

        if (node is not JsonValue valueNode || !valueNode.TryGetValue<string>(out var value))
        {
            throw new InvalidOperationException($"Request property '{propertyName}' must be a string.");
        }

        return value;
    }

    private static bool ReadBool(JsonObject root, string propertyName, bool defaultValue)
    {
        var node = root[propertyName];
        if (node is null)
        {
            return defaultValue;
        }

        if (node is not JsonValue valueNode || !valueNode.TryGetValue<bool>(out var value))
        {
            throw new InvalidOperationException($"Request property '{propertyName}' must be true or false.");
        }

        return value;
    }

    private static int ReadInt(JsonObject root, string propertyName, int defaultValue, int min, int max)
    {
        var node = root[propertyName];
        if (node is null)
        {
            return defaultValue;
        }

        if (node is not JsonValue valueNode || !valueNode.TryGetValue<int>(out var value))
        {
            throw new InvalidOperationException($"Request property '{propertyName}' must be an integer.");
        }

        if (value < min || value > max)
        {
            throw new InvalidOperationException($"Request property '{propertyName}' must be between {min} and {max}.");
        }

        return value;
    }
}
