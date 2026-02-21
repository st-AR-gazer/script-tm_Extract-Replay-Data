using System.Text;
using System.Text.Json.Nodes;

namespace ReplayDataExtractor;

internal static class PathSelectionBuilder
{
    public static JsonNode FromPaths(JsonArray paths)
    {
        var root = new JsonObject();

        foreach (var pathNode in paths)
        {
            if (pathNode is not JsonValue valueNode || !valueNode.TryGetValue<string>(out var path) || string.IsNullOrWhiteSpace(path))
            {
                throw new InvalidOperationException("Each entry in 'paths' must be a non-empty string.");
            }

            AddPath(root, path);
        }

        return root;
    }

    private static void AddPath(JsonObject root, string path)
    {
        var tokens = ParseTokens(path);
        if (tokens.Count == 0)
        {
            throw new InvalidOperationException($"Invalid empty path in 'paths': '{path}'.");
        }

        JsonObject current = root;
        for (var index = 0; index < tokens.Count; index++)
        {
            var token = tokens[index];
            var isLast = index == tokens.Count - 1;

            if (isLast)
            {
                var existing = current[token];
                if (existing is JsonObject)
                {
                    continue;
                }

                current[token] = JsonValue.Create(true);
                continue;
            }

            if (current[token] is JsonObject nested)
            {
                current = nested;
                continue;
            }

            if (current[token] is JsonValue)
            {
                throw new InvalidOperationException(
                    $"Path conflict while processing '{path}' at token '{token}'. " +
                    "A leaf selector cannot also contain children.");
            }

            var created = new JsonObject();
            current[token] = created;
            current = created;
        }
    }

    private static List<string> ParseTokens(string path)
    {
        var tokens = new List<string>();
        var buffer = new StringBuilder();

        for (var index = 0; index < path.Length; index++)
        {
            var ch = path[index];
            if (ch == '.')
            {
                FlushBufferAsToken(tokens, buffer, path);
                continue;
            }

            if (ch == '[')
            {
                FlushBufferAsToken(tokens, buffer, path);

                var endBracket = path.IndexOf(']', index + 1);
                if (endBracket < 0)
                {
                    throw new InvalidOperationException($"Missing closing bracket in path '{path}'.");
                }

                var bracketValue = path[(index + 1)..endBracket].Trim();
                if (bracketValue == "*")
                {
                    tokens.Add("*");
                }
                else if (int.TryParse(bracketValue, out var numericIndex) && numericIndex >= 0)
                {
                    tokens.Add(numericIndex.ToString());
                }
                else
                {
                    throw new InvalidOperationException(
                        $"Unsupported bracket token '[{bracketValue}]' in path '{path}'. " +
                        "Only '*' and non-negative integer indexes are allowed.");
                }

                index = endBracket;
                continue;
            }

            buffer.Append(ch);
        }

        FlushBufferAsToken(tokens, buffer, path);

        return tokens;
    }

    private static void FlushBufferAsToken(List<string> tokens, StringBuilder buffer, string path)
    {
        if (buffer.Length == 0)
        {
            return;
        }

        var token = buffer.ToString().Trim();
        if (string.IsNullOrEmpty(token))
        {
            throw new InvalidOperationException($"Invalid token in path '{path}'.");
        }

        tokens.Add(token);
        buffer.Clear();
    }
}
