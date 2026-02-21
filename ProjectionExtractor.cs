using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json.Nodes;

namespace ReplayDataExtractor;

internal readonly record struct ProjectionOptions(bool IncludeNulls, int MaxDepth, int MaxCollectionItems);

internal sealed class ProjectionExtractor
{
    private static readonly JsonNode TrueSelector = JsonValue.Create(true)!;
    private static readonly ConcurrentDictionary<Type, TypePropertyMetadata> TypeMetadataCache = new();

    private readonly ProjectionOptions _options;

    public ProjectionExtractor(ProjectionOptions options)
    {
        _options = options;
    }

    public List<string> Warnings { get; } = [];

    public JsonNode? ProjectRoot(object? source, JsonNode selector)
    {
        var ancestors = new HashSet<object>(ReferenceEqualityComparer.Instance);
        return ProjectValue(source, selector, "$", depth: 0, ancestors);
    }

    private JsonNode? ProjectValue(object? source, JsonNode selector, string path, int depth, HashSet<object> ancestors)
    {
        if (depth > _options.MaxDepth)
        {
            Warnings.Add($"Max depth ({_options.MaxDepth}) reached at '{path}'.");
            return JsonValue.Create("[MaxDepthExceeded]");
        }

        if (IsTruthySelector(selector))
        {
            return SerializeFullValue(source, path, depth, ancestors);
        }

        if (selector is not JsonObject selectorObject)
        {
            throw new InvalidOperationException($"Selector at '{path}' must be a JSON object or true.");
        }

        if (source is null)
        {
            return null;
        }

        if (source is IDictionary dictionary)
        {
            return ProjectDictionary(dictionary, selectorObject, path, depth, ancestors);
        }

        if (source is IEnumerable enumerable && source is not string && LooksLikeEnumerableSelector(selectorObject))
        {
            return ProjectEnumerable(enumerable, selectorObject, path, depth, ancestors);
        }

        return ProjectObject(source, selectorObject, path, depth, ancestors);
    }

    private JsonNode ProjectObject(object source, JsonObject selector, string path, int depth, HashSet<object> ancestors)
    {
        var result = new JsonObject();
        var sourceType = source.GetType();
        var metadata = GetTypeMetadata(sourceType);

        foreach (var (requestedName, childSelectorNode) in selector)
        {
            var childSelector = childSelectorNode ?? TrueSelector;

            if (string.Equals(requestedName, "$type", StringComparison.OrdinalIgnoreCase))
            {
                if (IsTruthySelector(childSelector))
                {
                    result[requestedName] = sourceType.FullName ?? sourceType.Name;
                }

                continue;
            }

            if (!metadata.Lookup.TryGetValue(requestedName, out var property))
            {
                Warnings.Add($"Property '{requestedName}' was not found at '{path}' (type '{sourceType.FullName}').");
                if (_options.IncludeNulls)
                {
                    result[requestedName] = null;
                }

                continue;
            }

            object? propertyValue;
            try
            {
                propertyValue = property.GetValue(source);
            }
            catch (Exception ex)
            {
                Warnings.Add($"Failed to read '{path}.{property.Name}': {ex.Message}");
                if (_options.IncludeNulls)
                {
                    result[requestedName] = null;
                }

                continue;
            }

            var projected = ProjectValue(propertyValue, childSelector, $"{path}.{property.Name}", depth + 1, ancestors);
            if (projected is not null || _options.IncludeNulls)
            {
                result[requestedName] = projected;
            }
        }

        return result;
    }

    private JsonNode ProjectDictionary(IDictionary dictionary, JsonObject selector, string path, int depth, HashSet<object> ancestors)
    {
        var result = new JsonObject();

        if (selector.TryGetPropertyValue("*", out var wildcardSelector))
        {
            var index = 0;
            foreach (DictionaryEntry entry in dictionary)
            {
                if (index >= _options.MaxCollectionItems)
                {
                    Warnings.Add($"Dictionary item limit ({_options.MaxCollectionItems}) reached at '{path}'.");
                    break;
                }

                var key = entry.Key?.ToString() ?? string.Empty;
                var projected = ProjectValue(entry.Value, wildcardSelector ?? TrueSelector, $"{path}.{key}", depth + 1, ancestors);
                if (projected is not null || _options.IncludeNulls)
                {
                    result[key] = projected;
                }

                index++;
            }

            return result;
        }

        foreach (var (requestedName, childSelectorNode) in selector)
        {
            var childSelector = childSelectorNode ?? TrueSelector;
            if (TryGetDictionaryEntry(dictionary, requestedName, out var value))
            {
                var projected = ProjectValue(value, childSelector, $"{path}.{requestedName}", depth + 1, ancestors);
                if (projected is not null || _options.IncludeNulls)
                {
                    result[requestedName] = projected;
                }
            }
            else
            {
                Warnings.Add($"Dictionary key '{requestedName}' was not found at '{path}'.");
                if (_options.IncludeNulls)
                {
                    result[requestedName] = null;
                }
            }
        }

        return result;
    }

    private JsonNode ProjectEnumerable(IEnumerable enumerable, JsonObject selector, string path, int depth, HashSet<object> ancestors)
    {
        if (selector.TryGetPropertyValue("*", out var wildcardSelector))
        {
            var resultArray = new JsonArray();
            var index = 0;

            foreach (var item in enumerable)
            {
                if (index >= _options.MaxCollectionItems)
                {
                    Warnings.Add($"Collection item limit ({_options.MaxCollectionItems}) reached at '{path}'.");
                    break;
                }

                var projected = ProjectValue(item, wildcardSelector ?? TrueSelector, $"{path}[{index}]", depth + 1, ancestors);
                if (projected is not null || _options.IncludeNulls)
                {
                    resultArray.Add(projected);
                }

                index++;
            }

            return resultArray;
        }

        var indexSelectors = new List<(string RequestedKey, int Index, JsonNode Selector)>();
        foreach (var (requestedKey, childSelectorNode) in selector)
        {
            if (!TryParseIndexToken(requestedKey, out var parsedIndex))
            {
                throw new InvalidOperationException(
                    $"Selector '{requestedKey}' at '{path}' is invalid for a collection. " +
                    "Use '*' or non-negative integer indexes.");
            }

            indexSelectors.Add((requestedKey, parsedIndex, childSelectorNode ?? TrueSelector));
        }

        indexSelectors.Sort((left, right) => left.Index.CompareTo(right.Index));
        var highestIndex = indexSelectors.Count > 0 ? indexSelectors[^1].Index : -1;
        var materialized = MaterializeUntil(enumerable, highestIndex + 1, path);

        var resultObject = new JsonObject();
        foreach (var (requestedKey, selectedIndex, childSelector) in indexSelectors)
        {
            var value = selectedIndex >= 0 && selectedIndex < materialized.Count ? materialized[selectedIndex] : null;
            var projected = ProjectValue(value, childSelector, $"{path}[{selectedIndex}]", depth + 1, ancestors);
            if (projected is not null || _options.IncludeNulls)
            {
                resultObject[requestedKey] = projected;
            }
        }

        return resultObject;
    }

    private List<object?> MaterializeUntil(IEnumerable enumerable, int itemCount, string path)
    {
        var list = new List<object?>();
        var index = 0;

        foreach (var item in enumerable)
        {
            if (index >= _options.MaxCollectionItems)
            {
                Warnings.Add($"Collection item limit ({_options.MaxCollectionItems}) reached at '{path}'.");
                break;
            }

            list.Add(item);
            index++;

            if (list.Count >= itemCount)
            {
                break;
            }
        }

        return list;
    }

    private static bool LooksLikeEnumerableSelector(JsonObject selector)
    {
        if (selector.Count == 0)
        {
            return false;
        }

        foreach (var (key, _) in selector)
        {
            if (key == "*" || TryParseIndexToken(key, out _))
            {
                continue;
            }

            return false;
        }

        return true;
    }

    private JsonNode? SerializeFullValue(object? value, string path, int depth, HashSet<object> ancestors)
    {
        if (value is null)
        {
            return null;
        }

        if (TryCreateSimpleNode(value, out var simpleNode))
        {
            return simpleNode;
        }

        if (value is JsonNode node)
        {
            return node.DeepClone();
        }

        var type = value.GetType();
        var shouldTrackReference = !type.IsValueType && value is not string;

        if (shouldTrackReference && !ancestors.Add(value))
        {
            Warnings.Add($"Circular reference detected at '{path}' ({type.FullName}).");
            return JsonValue.Create("[CircularReference]");
        }

        try
        {
            if (value is IDictionary dictionary)
            {
                return SerializeDictionary(dictionary, path, depth, ancestors);
            }

            if (value is IEnumerable enumerable && value is not string)
            {
                return SerializeEnumerable(enumerable, path, depth, ancestors);
            }

            var metadata = GetTypeMetadata(type);
            var result = new JsonObject();

            foreach (var property in metadata.Properties)
            {
                object? propertyValue;
                try
                {
                    propertyValue = property.GetValue(value);
                }
                catch (Exception ex)
                {
                    Warnings.Add($"Failed to read '{path}.{property.Name}': {ex.Message}");
                    continue;
                }

                var childNode = ProjectValue(propertyValue, TrueSelector, $"{path}.{property.Name}", depth + 1, ancestors);
                if (childNode is not null || _options.IncludeNulls)
                {
                    result[property.Name] = childNode;
                }
            }

            return result;
        }
        finally
        {
            if (shouldTrackReference)
            {
                ancestors.Remove(value);
            }
        }
    }

    private JsonNode SerializeDictionary(IDictionary dictionary, string path, int depth, HashSet<object> ancestors)
    {
        var result = new JsonObject();
        var index = 0;

        foreach (DictionaryEntry entry in dictionary)
        {
            if (index >= _options.MaxCollectionItems)
            {
                Warnings.Add($"Dictionary item limit ({_options.MaxCollectionItems}) reached at '{path}'.");
                break;
            }

            var key = entry.Key?.ToString() ?? string.Empty;
            var childNode = ProjectValue(entry.Value, TrueSelector, $"{path}.{key}", depth + 1, ancestors);
            if (childNode is not null || _options.IncludeNulls)
            {
                result[key] = childNode;
            }

            index++;
        }

        return result;
    }

    private JsonNode SerializeEnumerable(IEnumerable enumerable, string path, int depth, HashSet<object> ancestors)
    {
        var result = new JsonArray();
        var index = 0;

        foreach (var item in enumerable)
        {
            if (index >= _options.MaxCollectionItems)
            {
                Warnings.Add($"Collection item limit ({_options.MaxCollectionItems}) reached at '{path}'.");
                break;
            }

            var childNode = ProjectValue(item, TrueSelector, $"{path}[{index}]", depth + 1, ancestors);
            if (childNode is not null || _options.IncludeNulls)
            {
                result.Add(childNode);
            }

            index++;
        }

        return result;
    }

    private static bool IsTruthySelector(JsonNode selector)
    {
        return selector is JsonValue valueNode
               && valueNode.TryGetValue<bool>(out var include)
               && include;
    }

    private static bool TryParseIndexToken(string key, out int index)
    {
        if (int.TryParse(key, out index) && index >= 0)
        {
            return true;
        }

        if (key.StartsWith('[') && key.EndsWith(']'))
        {
            var inner = key[1..^1];
            if (int.TryParse(inner, out index) && index >= 0)
            {
                return true;
            }
        }

        index = -1;
        return false;
    }

    private static bool TryCreateSimpleNode(object value, out JsonNode? node)
    {
        switch (value)
        {
            case string s:
                node = JsonValue.Create(s);
                return true;
            case bool b:
                node = JsonValue.Create(b);
                return true;
            case byte x:
                node = JsonValue.Create(x);
                return true;
            case sbyte x:
                node = JsonValue.Create(x);
                return true;
            case short x:
                node = JsonValue.Create(x);
                return true;
            case ushort x:
                node = JsonValue.Create(x);
                return true;
            case int x:
                node = JsonValue.Create(x);
                return true;
            case uint x:
                node = JsonValue.Create(x);
                return true;
            case long x:
                node = JsonValue.Create(x);
                return true;
            case ulong x:
                node = JsonValue.Create(x);
                return true;
            case float x:
                node = JsonValue.Create(x);
                return true;
            case double x:
                node = JsonValue.Create(x);
                return true;
            case decimal x:
                node = JsonValue.Create(x);
                return true;
            case char x:
                node = JsonValue.Create(x.ToString());
                return true;
            case Guid x:
                node = JsonValue.Create(x);
                return true;
            case DateTime x:
                node = JsonValue.Create(x);
                return true;
            case DateTimeOffset x:
                node = JsonValue.Create(x);
                return true;
            case TimeSpan x:
                node = JsonValue.Create(x.ToString("c"));
                return true;
            case Uri x:
                node = JsonValue.Create(x.ToString());
                return true;
            case Type x:
                node = JsonValue.Create(x.FullName ?? x.Name);
                return true;
            case Enum x:
                node = JsonValue.Create(x.ToString());
                return true;
            default:
                node = null;
                return false;
        }
    }

    private static bool TryGetDictionaryEntry(IDictionary dictionary, string requestedKey, out object? value)
    {
        if (dictionary.Contains(requestedKey))
        {
            value = dictionary[requestedKey];
            return true;
        }

        foreach (DictionaryEntry entry in dictionary)
        {
            if (entry.Key is null)
            {
                continue;
            }

            if (string.Equals(entry.Key.ToString(), requestedKey, StringComparison.OrdinalIgnoreCase))
            {
                value = entry.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private static TypePropertyMetadata GetTypeMetadata(Type type)
    {
        return TypeMetadataCache.GetOrAdd(type, static t =>
        {
            var properties = t
                .GetProperties(BindingFlags.Instance | BindingFlags.Public)
                .Where(property => property.GetMethod is not null && property.GetIndexParameters().Length == 0)
                .OrderBy(property => property.Name, StringComparer.Ordinal)
                .ToArray();

            var lookup = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in properties)
            {
                if (!lookup.ContainsKey(property.Name))
                {
                    lookup[property.Name] = property;
                }
            }

            return new TypePropertyMetadata(properties, lookup);
        });
    }

    private sealed record TypePropertyMetadata(
        PropertyInfo[] Properties,
        Dictionary<string, PropertyInfo> Lookup);
}
