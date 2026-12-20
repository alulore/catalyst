using Shouldly;

namespace Catalyst.Tests;

/// <summary>
/// Seeded property checks without a package: every case draws its input from <c>new Random(seed + case)</c>, so a
/// failure names the exact seed that replays it and prints the input that broke the property.
/// </summary>
internal static class Property
{
    /// <summary>Generates <paramref name="cases"/> inputs and expects <paramref name="violation"/> to return null for each.</summary>
    public static void ForAll<T>(
        int seed,
        int cases,
        Func<Random, T> generate,
        Func<T, string?> violation,
        Func<T, string> show
    )
    {
        for (int index = 0; index < cases; index++)
        {
            int caseSeed = seed + index;
            T input = generate(new Random(caseSeed));

            violation(input).ShouldBeNull($"seed {caseSeed}, input {show(input)}");
        }
    }

    public static T Pick<T>(Random random, IReadOnlyList<T> options) =>
        options[random.Next(options.Count)];

    /// <summary>The text with control characters and non-ASCII letters escaped, so a failure message replays exactly.</summary>
    public static string Escaped(string text) => System.Text.Json.JsonSerializer.Serialize(text);
}
