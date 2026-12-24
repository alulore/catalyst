using Shouldly;

namespace Catalyst.Tests.Services;

public class OpenApiParserTests
{
    [Fact]
    public void Parse()
    {
        string json = File.ReadAllText(TestPaths.SpecPath("enterprise"));

        Result<OpenApiParseResult> result = OpenApiParser.Parse(json);

        result.IsSuccess.ShouldBeTrue();
        result.Value.ShouldNotBeNull().Document.ShouldNotBeNull();
        result.Value.ShouldNotBeNull().Diagnostic.ShouldNotBeNull();

        string json2 = File.ReadAllText(TestPaths.FixturePath("openapi-invalid.json"));

        Result<OpenApiParseResult> result2 = OpenApiParser.Parse(json2);

        result2.IsSuccess.ShouldBeTrue();
        result2.Value.ShouldNotBeNull().Diagnostic.Errors.ShouldNotBeEmpty();

        Result<OpenApiParseResult> result3 = OpenApiParser.Parse(string.Empty);

        result3.IsSuccess.ShouldBeFalse();

        const string yaml = """
            openapi: 3.0.1
            info: { title: Yaml, version: "1" }
            paths: {}
            components:
              schemas:
                Pet: { type: object, properties: { name: { type: string } } }
                Owner:
                  type: object
                  properties:
                    pet:
                      nullable: true
                      allOf:
                        - $ref: '#/components/schemas/Pet'
            """;

        OpenApiDocument document = OpenApiParser.Parse(yaml).Value.ShouldNotBeNull().Document;
        string code = SpecLoader.CreateGenerator(document).Generate();

        code.ShouldContain("pet?: Pet | null;", Case.Sensitive);
    }

    [Fact]
    public void IsYaml_DetectsTheFormatFromTheExtensionThenTheContent() =>
        Cases.Each(
            (string content, string? sourceName, bool expected) =>
            {
                OpenApiParser.IsYaml(content, sourceName).ShouldBe(expected);
            },
            [
                ("openapi: 3.0.1\ninfo: {}", null, true),
                ("{\"openapi\":\"3.0.1\"}", null, false),
                ("  \n{\"openapi\":\"3.0.1\"}", "spec", false),
                ("{\"openapi\":\"3.0.1\"}", "spec.yaml", true),
                ("{\"openapi\":\"3.0.1\"}", "https://example.com/spec.YML?token=1", true),
                ("openapi: 3.0.1", "spec.json", false),
            ]
        );

    [Fact]
    public void Parse_QuotesTheReadersErrors_WhenThereIsNoDocument()
    {
        Result<OpenApiParseResult> result = OpenApiParser.Parse("{ \"openapi\": ");

        result.IsSuccess.ShouldBeFalse();
        result.ErrorMessage.ShouldStartWith("Failed to parse OpenAPI document: ", Case.Sensitive);
        result.ErrorMessage.ShouldNotContain("empty result", Case.Sensitive);
    }
}
