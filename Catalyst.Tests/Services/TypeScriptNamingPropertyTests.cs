using System.Text;
using System.Text.Json;
using Shouldly;

namespace Catalyst.Tests.Services;

/// <summary>
/// The naming rules checked against inputs the example tables never reach: control characters, quotes, non-ASCII
/// text and reserved words in every position. The oracles below are written from the TypeScript grammar, not taken
/// from the code under test.
/// </summary>
public class TypeScriptNamingPropertyTests
{
    private const int Seed = 20261217;
    private const int Cases = 3000;

    private static readonly string[] ReservedWords =
    [
        "break",
        "case",
        "catch",
        "class",
        "const",
        "continue",
        "debugger",
        "default",
        "delete",
        "do",
        "else",
        "enum",
        "export",
        "extends",
        "false",
        "finally",
        "for",
        "function",
        "if",
        "import",
        "in",
        "instanceof",
        "new",
        "null",
        "return",
        "super",
        "switch",
        "this",
        "throw",
        "true",
        "try",
        "typeof",
        "var",
        "void",
        "while",
        "with",
        "yield",
        "let",
        "static",
        "implements",
        "interface",
        "package",
        "private",
        "protected",
        "public",
        "await",
        "boolean",
        "byte",
        "char",
        "double",
        "final",
        "float",
        "goto",
        "int",
        "long",
        "native",
        "short",
        "synchronized",
        "throws",
        "transient",
        "volatile",
        "abstract",
    ];

    private static readonly string[] GeneratedFileNames =
    [
        "ProblemDetail",
        "ApiResult",
        "ClientOptions",
        "RequestOptions",
        "createClient",
        "Promise",
        "Record",
        "Array",
        "string",
        "number",
        "boolean",
        "unknown",
        "any",
    ];

    private static readonly string[] Words = ["Item", "Dto", "a", "B2", "get", "Pet", "_x", "$y"];

    private static readonly string[] Fragments =
    [
        "a",
        "Z",
        "q",
        "7",
        "_",
        "$",
        "-",
        ".",
        " ",
        "[",
        "]",
        "\"",
        "\\",
        "'",
        "`",
        "{",
        "}",
        "/",
        "\n",
        "\r",
        "\t",
        "\0",
        "é",
        "日",
        "Ω",
        "\u2028",
        "😀",
    ];

    private static bool IsAsciiIdentifier(string text)
    {
        return text.Length > 0
            && (char.IsAsciiLetter(text[0]) || text[0] is '_' or '$')
            && text.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$');
    }

    private static string RandomText(Random random)
    {
        int roll = random.Next(100);
        if (roll < 12)
        {
            return Property.Pick(random, ReservedWords);
        }

        if (roll < 20)
        {
            return Property.Pick(random, GeneratedFileNames);
        }

        StringBuilder text = new();
        int parts = random.Next(0, 7);
        for (int i = 0; i < parts; i++)
        {
            text.Append(
                random.Next(3) == 0
                    ? Property.Pick(random, Words)
                    : Property.Pick(random, Fragments)
            );
        }

        return text.ToString();
    }

    [Fact]
    public void IsValidIdentifier_AgreesWithTheGrammar_ForAnyText()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            text =>
                TypeScriptNaming.IsValidIdentifier(text) == IsAsciiIdentifier(text)
                    ? null
                    : $"IsValidIdentifier said {TypeScriptNaming.IsValidIdentifier(text)}",
            Property.Escaped
        );
    }

    /// <summary>A trailing newline once slipped past the identifier check, because "$" matches before a final line break.</summary>
    [Theory]
    [InlineData("a\n")]
    [InlineData("name\n")]
    [InlineData("\n")]
    public void IsValidIdentifier_RejectsAFinalLineBreak(string text)
    {
        TypeScriptNaming.IsValidIdentifier(text).ShouldBeFalse();
    }

    [Fact]
    public void SanitizeIdentifier_AlwaysYieldsAnIdentifier_OrAQuotedReservedWord()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            text =>
            {
                string binding = TypeScriptNaming.SanitizeIdentifier(text, asParameter: true);
                if (!IsAsciiIdentifier(binding) || ReservedWords.Contains(binding))
                {
                    return $"parameter binding {Property.Escaped(binding)} is not a plain identifier";
                }

                string name = TypeScriptNaming.SanitizeIdentifier(text);
                bool quotedReserved =
                    name.Length > 2
                    && name[0] == '"'
                    && name[^1] == '"'
                    && IsAsciiIdentifier(name[1..^1]);
                bool plain = IsAsciiIdentifier(name) && !ReservedWords.Contains(name);
                return quotedReserved || plain
                    ? null
                    : $"name {Property.Escaped(name)} is neither a plain identifier nor a quoted reserved word";
            },
            Property.Escaped
        );
    }

    [Fact]
    public void SanitizeIdentifier_KeepsAnIdentifierThatIsNotReserved()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            text =>
            {
                if (!IsAsciiIdentifier(text) || ReservedWords.Contains(text) || text == "_")
                {
                    return null;
                }

                string sanitized = TypeScriptNaming.SanitizeIdentifier(text, asParameter: true);
                return sanitized == text ? null : $"changed to {Property.Escaped(sanitized)}";
            },
            Property.Escaped
        );
    }

    [Fact]
    public void ToTypeIdentifier_AlwaysYieldsAnIdentifierThatIsNotAReservedWord()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            text =>
            {
                string identifier = TypeScriptNaming.ToTypeIdentifier(text);
                if (!IsAsciiIdentifier(identifier) || ReservedWords.Contains(identifier))
                {
                    return $"produced {Property.Escaped(identifier)}";
                }

                bool keepsItself = IsAsciiIdentifier(text) && !ReservedWords.Contains(text);
                return !keepsItself || identifier == text
                    ? null
                    : $"changed a usable name to {Property.Escaped(identifier)}";
            },
            Property.Escaped
        );
    }

    private sealed record NameSet(List<string> Keys, List<string> Reserved);

    private static NameSet RandomNameSet(Random random)
    {
        List<string> keys = [];
        int count = random.Next(1, 13);
        for (int i = 0; i < count; i++)
        {
            string key = random.Next(3) switch
            {
                0 => RandomText(random),
                1 => Property.Pick(random, Words) + Property.Pick(random, [".", "-", "_", " ", ""]),
                _ => "Item"
                    + Property.Pick(random, [".Dto", "_Dto", "-Dto", "_Dto_2", " Dto", "Dto"]),
            };
            if (!keys.Contains(key))
            {
                keys.Add(key);
            }
        }

        List<string> reserved = random.Next(3) == 0 ? ["PetClient", "Item_Dto", "Item"] : [];
        return new NameSet(keys, reserved);
    }

    private static string ShowNameSet(NameSet set) =>
        $"keys [{string.Join(", ", set.Keys.Select(Property.Escaped))}] reserved [{string.Join(", ", set.Reserved)}]";

    [Fact]
    public void BuildComponentNames_GivesEveryKeyAUniqueIdentifierThatIsNotTaken()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomNameSet,
            set =>
            {
                Dictionary<string, string> names = TypeScriptNaming.BuildComponentNames(
                    set.Keys,
                    set.Reserved
                );

                if (
                    !names
                        .Keys.OrderBy(k => k, StringComparer.Ordinal)
                        .SequenceEqual(set.Keys.OrderBy(k => k, StringComparer.Ordinal))
                )
                {
                    return "the keys of the result are not the keys given";
                }

                foreach ((string key, string name) in names)
                {
                    if (!IsAsciiIdentifier(name))
                    {
                        return $"{Property.Escaped(key)} became {Property.Escaped(name)}, not an identifier";
                    }

                    if (
                        ReservedWords.Contains(name)
                        || GeneratedFileNames.Contains(name)
                        || set.Reserved.Contains(name)
                    )
                    {
                        return $"{Property.Escaped(key)} took the taken name {name}";
                    }

                    bool usable =
                        IsAsciiIdentifier(key)
                        && !ReservedWords.Contains(key)
                        && !GeneratedFileNames.Contains(key)
                        && !set.Reserved.Contains(key);
                    if (usable && name != key)
                    {
                        return $"the usable key {key} was renamed to {name}";
                    }
                }

                return names.Values.Distinct().Count() == names.Count
                    ? null
                    : "two keys share a name";
            },
            ShowNameSet
        );
    }

    [Fact]
    public void BuildComponentNames_NeverHandsOutAKeyWithALineBreakAsAName()
    {
        Dictionary<string, string> names = TypeScriptNaming.BuildComponentNames(["a\n", "b\r\n"]);

        names["a\n"].ShouldBe("a");
        names["b\r\n"].ShouldBe("b");
    }

    private static readonly string[] Verbs = ["get", "put", "post", "delete", "patch", "head"];

    private sealed record VerbCase(string Verb, string Name, bool PathDerived, string Rest);

    private static string Letters(Random random, int length, bool upperFirst)
    {
        StringBuilder text = new();
        for (int i = 0; i < length; i++)
        {
            char letter = (char)('a' + random.Next(26));
            text.Append(i == 0 && upperFirst ? char.ToUpperInvariant(letter) : letter);
        }

        return text.ToString();
    }

    private static string RandomCase(Random random, string word)
    {
        return new string(
            word.Select(c => random.Next(2) == 0 ? char.ToUpperInvariant(c) : c).ToArray()
        );
    }

    private static string ShowVerbCase(VerbCase verbCase) =>
        $"name {Property.Escaped(verbCase.Name)} verb {verbCase.Verb} pathDerived {verbCase.PathDerived}";

    private static string LowerFirstLetter(string text) =>
        char.ToLowerInvariant(text[0]) + text[1..];

    /// <summary>The verb is dropped when a new word follows it, whichever way the verb itself is cased.</summary>
    [Fact]
    public void StripHttpVerbPrefix_DropsTheVerb_WhenANewWordStartsRightAfterIt()
    {
        Property.ForAll(
            Seed,
            Cases,
            random =>
            {
                string verb = Property.Pick(random, Verbs);
                string word = Letters(random, random.Next(1, 8), upperFirst: true);
                return new VerbCase(
                    verb,
                    RandomCase(random, verb) + word,
                    random.Next(2) == 0,
                    word
                );
            },
            verbCase =>
            {
                string result = TypeScriptNaming.StripHttpVerbPrefix(
                    verbCase.Name,
                    verbCase.Verb,
                    verbCase.PathDerived
                );
                return result == LowerFirstLetter(verbCase.Rest)
                    ? null
                    : $"gave {Property.Escaped(result)}";
            },
            ShowVerbCase
        );
    }

    /// <summary>"Postcode" keeps its "post": a lower-case letter after the verb means the verb is part of a longer word.</summary>
    [Fact]
    public void StripHttpVerbPrefix_NeverStripsInsideAWord_UnlessThePathDerivedTheName()
    {
        Property.ForAll(
            Seed,
            Cases,
            random =>
            {
                string verb = Property.Pick(random, Verbs);
                string rest = Letters(random, random.Next(1, 8), upperFirst: false);
                return new VerbCase(verb, verb + rest, random.Next(2) == 0, rest);
            },
            verbCase =>
            {
                string result = TypeScriptNaming.StripHttpVerbPrefix(
                    verbCase.Name,
                    verbCase.Verb,
                    verbCase.PathDerived
                );
                string expected = verbCase.PathDerived ? verbCase.Rest : verbCase.Name;
                return result == expected ? null : $"gave {Property.Escaped(result)}";
            },
            ShowVerbCase
        );
    }

    [Fact]
    public void StripHttpVerbPrefix_KeepsTheName_WhenADigitFollowsTheVerb_OrNoVerbStartsIt()
    {
        Property.ForAll(
            Seed,
            Cases,
            random =>
            {
                string verb = Property.Pick(random, Verbs);
                bool digitFollows = random.Next(2) == 0;
                string name = digitFollows
                    ? verb + random.Next(10) + Letters(random, random.Next(0, 4), upperFirst: false)
                    : Letters(random, random.Next(1, 8), upperFirst: random.Next(2) == 0);
                return new VerbCase(verb, name, random.Next(2) == 0, string.Empty);
            },
            verbCase =>
            {
                bool startsWithVerb = verbCase.Name.StartsWith(
                    verbCase.Verb,
                    StringComparison.OrdinalIgnoreCase
                );
                bool nextIsLetter =
                    verbCase.Name.Length > verbCase.Verb.Length
                    && char.IsLetter(verbCase.Name[verbCase.Verb.Length]);
                if (startsWithVerb && nextIsLetter)
                {
                    return null;
                }

                string result = TypeScriptNaming.StripHttpVerbPrefix(
                    verbCase.Name,
                    verbCase.Verb,
                    verbCase.PathDerived
                );
                return result == LowerFirstLetter(verbCase.Name)
                    ? null
                    : $"gave {Property.Escaped(result)}";
            },
            ShowVerbCase
        );
    }

    /// <summary>Quotes, backslashes and control characters must not end a string literal early or break its line.</summary>
    [Fact]
    public void QuoteKey_KeepsIdentifiersBare_AndQuotesEverythingElseSoItReadsBackAsTheKey()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            key =>
            {
                string quoted = TypeScriptNaming.QuoteKey(key);
                if (IsAsciiIdentifier(key))
                {
                    return quoted == key ? null : $"quoted an identifier as {quoted}";
                }

                return ReadDoubleQuoted(quoted) == key
                    ? null
                    : $"{Property.Escaped(quoted)} does not read back as the key";
            },
            Property.Escaped
        );
    }

    private static string? ReadDoubleQuoted(string literal)
    {
        try
        {
            return JsonSerializer.Deserialize<string>(literal);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static string? ReadSingleQuoted(string literal)
    {
        bool quoted = literal.Length >= 2 && literal[0] == '\'' && literal[^1] == '\'';
        return quoted ? Unescape(literal[1..^1], '\'') : null;
    }

    /// <summary>Reads escapes the way a TypeScript parser does; null when a bare closing quote, line break or "${" is left in the text.</summary>
    private static string? Unescape(string text, char quote)
    {
        StringBuilder result = new();
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == '\\')
            {
                i++;
                result.Append(
                    text[i] switch
                    {
                        'n' => '\n',
                        'r' => '\r',
                        char other => other,
                    }
                );
                continue;
            }

            if (c == quote || c is '\n' or '\r')
            {
                return null;
            }

            if (quote == '`' && c == '$' && i + 1 < text.Length && text[i + 1] == '{')
            {
                return null;
            }

            result.Append(c);
        }

        return result.ToString();
    }

    [Fact]
    public void SingleQuotedLiteral_AndTemplateLiteralText_ReadBackAsTheTextTheyWereGiven()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomText,
            text =>
            {
                string? single = ReadSingleQuoted(TypeScriptNaming.SingleQuotedLiteral(text));
                string? template = Unescape(TypeScriptNaming.TemplateLiteralText(text), '`');
                return single == text && template == text
                    ? null
                    : $"single reads back as {single ?? "malformed"}, template as {template ?? "malformed"}";
            },
            Property.Escaped
        );
    }
}
