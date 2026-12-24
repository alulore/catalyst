using Shouldly;

namespace Catalyst.Tests.Services;

/// <summary>Schema JSON to TypeScript type string, through the generator's inline resolver.</summary>
public class TypeMappingTests
{
    private static string Resolve(string openApiVersion, string schemaJson)
    {
        string spec = $$"""
            {
              "openapi": "{{openApiVersion}}",
              "info": { "title": "Types", "version": "1" },
              "paths": {},
              "components": {
                "schemas": {
                  "Pet": { "type": "object", "properties": { "name": { "type": "string" } } },
                  "Status": { "type": "string", "enum": ["a", "b"] },
                  "Subject": {{schemaJson}}
                }
              }
            }
            """;

        OpenApiDocument document = SpecLoader.Parse(spec);
        return SpecLoader
            .CreateGenerator(document)
            .ResolveInlineType(
                document.Components.ShouldNotBeNull().Schemas.ShouldNotBeNull()["Subject"]
            );
    }

    [Fact]
    public void Resolve_Works()
    {
        Cases.Each(
            (string schemaJson, string expected) =>
            {
                Resolve("3.1.0", schemaJson).ShouldBe(expected);
            },
            [
                ("""{ "type": "string" }""", "string"),
                ("""{ "type": "string", "format": "date-time" }""", "string"),
                ("""{ "type": "integer" }""", "number"),
                ("""{ "type": "number" }""", "number"),
                ("""{ "type": "boolean" }""", "boolean"),
                ("""{ "type": "null" }""", "null"),
                ("""{}""", "any"),
                ("""{ "$ref": "#/components/schemas/Pet" }""", "Pet"),
                ("""{ "type": "array", "items": { "type": "string" } }""", "string[]"),
                ("""{ "type": "array" }""", "any[]"),
                (
                    """{ "type": "array", "items": { "$ref": "#/components/schemas/Pet" } }""",
                    "Pet[]"
                ),
                (
                    """{ "type": "array", "items": { "oneOf": [{ "type": "string" }, { "type": "integer" }] } }""",
                    "(string | number)[]"
                ),
                ("""{ "type": "object" }""", "Record<string, unknown>"),
                (
                    """{ "type": "object", "additionalProperties": { "type": "string" } }""",
                    "Record<string, string>"
                ),
                ("""{ "additionalProperties": { "type": "integer" } }""", "Record<string, number>"),
                (
                    """{ "type": "object", "additionalProperties": { "type": "object", "properties": { "a": { "type": "string" } } } }""",
                    "Record<string, { a?: string }>"
                ),
                (
                    """{ "type": "object", "required": ["x-trace"], "properties": { "x-trace": { "type": "string" }, "n": { "type": "number" } } }""",
                    """{ "x-trace": string; n?: number }"""
                ),
                ("""{ "type": ["string", "null"] }""", "string | null"),
                ("""{ "type": ["string", "integer"] }""", "string | number"),
                (
                    """{ "type": ["array", "null"], "items": { "type": "string" } }""",
                    "string[] | null"
                ),
                (
                    """{ "type": "array", "items": { "type": ["string", "null"] } }""",
                    "(string | null)[]"
                ),
                (
                    """{ "oneOf": [{ "type": "null" }, { "$ref": "#/components/schemas/Pet" }] }""",
                    "Pet | null"
                ),
                (
                    """{ "oneOf": [{ "type": "string" }, { "type": "number" }, { "type": "null" }, { "type": "null" }] }""",
                    "string | number | null"
                ),
                ("""{ "oneOf": [{ "type": "string" }, { "type": "string" }] }""", "string"),
                (
                    """{ "anyOf": [{ "type": "string" }, { "type": "integer" }] }""",
                    "string | number"
                ),
                (
                    """{ "anyOf": [{ "$ref": "#/components/schemas/Pet" }, { "type": "null" }] }""",
                    "Pet | null"
                ),
                ("""{ "allOf": [{ "$ref": "#/components/schemas/Pet" }] }""", "Pet"),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }, { "$ref": "#/components/schemas/Status" }] }""",
                    "Pet & Status"
                ),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }, { "type": "object", "properties": { "extra": { "type": "string" } } }] }""",
                    "Pet & { extra?: string }"
                ),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }], "properties": { "own": { "type": "integer" } } }""",
                    "Pet & { own?: number }"
                ),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }, { "oneOf": [{ "type": "string" }, { "type": "integer" }] }] }""",
                    "Pet & (string | number)"
                ),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }, { "type": "null" }] }""",
                    "Pet | null"
                ),
                ("""{ "type": "string", "enum": ["a", "b"] }""", "\"a\" | \"b\""),
                (
                    """{ "type": "string", "enum": ["say \"hi\"", "back\\slash"] }""",
                    "\"say \\\"hi\\\"\" | \"back\\\\slash\""
                ),
                ("""{ "type": "integer", "enum": [0, 1, 2] }""", "0 | 1 | 2"),
                ("""{ "type": "number", "enum": [-1, 1.5] }""", "-1 | 1.5"),
                ("""{ "enum": ["a", 1, true] }""", "\"a\" | 1 | true"),
                ("""{ "type": ["string", "null"], "enum": ["a", null] }""", "\"a\" | null"),
            ]
        );

        Cases.Each(
            (string schemaJson, string expected) =>
            {
                Resolve("3.0.1", schemaJson).ShouldBe(expected);
            },
            [
                ("""{ "type": "string", "nullable": true }""", "string | null"),
                (
                    """{ "nullable": true, "allOf": [{ "$ref": "#/components/schemas/Pet" }] }""",
                    "Pet | null"
                ),
                (
                    """{ "allOf": [{ "$ref": "#/components/schemas/Pet" }], "nullable": false }""",
                    "Pet"
                ),
                (
                    """{ "nullable": true, "oneOf": [{ "type": "string" }, { "type": "integer" }] }""",
                    "string | number | null"
                ),
                (
                    """{ "nullable": true, "anyOf": [{ "$ref": "#/components/schemas/Pet" }] }""",
                    "Pet | null"
                ),
            ]
        );
    }
}
