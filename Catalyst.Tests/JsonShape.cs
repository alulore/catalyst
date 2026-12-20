using System.Text.Json;
using System.Text.Json.Nodes;

namespace Catalyst.Tests;

/// <summary>
/// A strict description of a JSON document: the exact fields of an object, in order, each with the kinds it may
/// hold. Checking against it finds a missing field, an unexpected field, a field of the wrong kind, a value outside
/// an allowed set and a field in the wrong place, which deserializing into records would let slip.
/// </summary>
internal abstract record JsonShape
{
    public static JsonShape Text { get; } = new Kind(JsonValueKind.String, false, []);

    public static JsonShape NullableText { get; } = new Kind(JsonValueKind.String, true, []);

    public static JsonShape Whole { get; } = new Kind(JsonValueKind.Number, false, []);

    public static JsonShape Flag { get; } = new Kind(JsonValueKind.True, false, []);

    public static JsonShape OneOf(params string[] values) =>
        new Kind(JsonValueKind.String, false, values);

    public static JsonShape NullOr(JsonShape shape) => new Nullable(shape);

    public static JsonShape ListOf(JsonShape item) => new Items(item);

    /// <summary>Fields in document order; an optional field may be absent, a required one may only be null when its shape allows it.</summary>
    public static JsonShape Fields(params Field[] fields) => new Members(fields);

    public static Field Required(string name, JsonShape shape) => new(name, shape, true);

    public static Field Optional(string name, JsonShape shape) => new(name, shape, false);

    public sealed record Field(string Name, JsonShape Shape, bool IsRequired);

    private sealed record Kind(JsonValueKind Expected, bool AllowsNull, string[] Allowed)
        : JsonShape;

    private sealed record Nullable(JsonShape Inner) : JsonShape;

    private sealed record Items(JsonShape Item) : JsonShape;

    private sealed record Members(Field[] Entries) : JsonShape;

    /// <summary>Every way the node departs from the shape, each with the path where it happens.</summary>
    public List<string> Problems(JsonNode? node, string path = "$")
    {
        List<string> problems = [];
        Collect(node, path, problems);
        return problems;
    }

    private void Collect(JsonNode? node, string path, List<string> problems)
    {
        switch (this)
        {
            case Nullable nullable:
                if (node != null)
                {
                    nullable.Inner.Collect(node, path, problems);
                }

                break;
            case Kind kind:
                CollectKind(kind, node, path, problems);
                break;
            case Items items:
                CollectItems(items, node, path, problems);
                break;
            case Members members:
                CollectMembers(members, node, path, problems);
                break;
        }
    }

    private static void CollectKind(Kind kind, JsonNode? node, string path, List<string> problems)
    {
        if (node == null)
        {
            if (!kind.AllowsNull)
            {
                problems.Add($"{path}: null where {kind.Expected} is required");
            }

            return;
        }

        JsonValueKind actual = node.GetValueKind();
        bool kindMatches =
            actual == kind.Expected
            || (kind.Expected == JsonValueKind.True && actual == JsonValueKind.False);
        if (!kindMatches)
        {
            problems.Add($"{path}: {actual} where {kind.Expected} is required");
            return;
        }

        if (
            kind.Expected == JsonValueKind.Number
            && node.ToJsonString().Contains('.', StringComparison.Ordinal)
        )
        {
            problems.Add($"{path}: {node.ToJsonString()} is not a whole number");
        }

        if (kind.Allowed.Length > 0 && !kind.Allowed.Contains(node.GetValue<string>()))
        {
            problems.Add(
                $"{path}: \"{node.GetValue<string>()}\" is none of {string.Join(", ", kind.Allowed)}"
            );
        }
    }

    private static void CollectItems(
        Items items,
        JsonNode? node,
        string path,
        List<string> problems
    )
    {
        if (node is not JsonArray array)
        {
            problems.Add($"{path}: {Describe(node)} where an array is required");
            return;
        }

        for (int i = 0; i < array.Count; i++)
        {
            items.Item.Collect(array[i], $"{path}[{i}]", problems);
        }
    }

    private static void CollectMembers(
        Members members,
        JsonNode? node,
        string path,
        List<string> problems
    )
    {
        if (node is not JsonObject obj)
        {
            problems.Add($"{path}: {Describe(node)} where an object is required");
            return;
        }

        List<string> names = obj.Select(pair => pair.Key).ToList();
        foreach (string unexpected in names.Where(n => members.Entries.All(f => f.Name != n)))
        {
            problems.Add($"{path}: unexpected field \"{unexpected}\"");
        }

        foreach (Field field in members.Entries)
        {
            if (!names.Contains(field.Name))
            {
                if (field.IsRequired)
                {
                    problems.Add($"{path}: missing field \"{field.Name}\"");
                }

                continue;
            }

            field.Shape.Collect(obj[field.Name], $"{path}.{field.Name}", problems);
        }

        List<string> expectedOrder = members
            .Entries.Select(f => f.Name)
            .Where(names.Contains)
            .ToList();
        List<string> actualOrder = names.Where(expectedOrder.Contains).ToList();
        if (!expectedOrder.SequenceEqual(actualOrder))
        {
            problems.Add(
                $"{path}: fields come as {string.Join(", ", actualOrder)} instead of {string.Join(", ", expectedOrder)}"
            );
        }
    }

    private static string Describe(JsonNode? node) =>
        node == null ? "null" : node.GetValueKind().ToString();
}
