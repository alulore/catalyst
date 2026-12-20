using System.Text.Json.Nodes;
using Shouldly;
using static Catalyst.Tests.JsonShape;

namespace Catalyst.Tests.Commands;

/// <summary>
/// The documented --json documents, held to their exact fields, order and kinds in every mode and for each kind of
/// failure. The shapes are spelled out here from the README, independently of the production types.
/// </summary>
[Collection("AnsiConsole")]
public class JsonEnvelopeTests
{
    private static readonly JsonShape Issue = Fields(
        Required("code", Text),
        Required("message", Text)
    );

    private static readonly JsonShape Result = Fields(
        Required("name", NullableText),
        Required("source", Text),
        Required("outputPath", NullableText),
        Required("status", OneOf("written", "unchanged", "upToDate", "stale", "missing", "failed")),
        Required("warnings", ListOf(Issue)),
        Required("error", NullOr(Issue))
    );

    private static readonly JsonShape Spec = Fields(
        Required("title", NullableText),
        Required("version", NullableText),
        Required("openapi", NullableText),
        Required("pathCount", Whole),
        Required("schemaCount", Whole),
        Required(
            "operations",
            ListOf(
                Fields(
                    Required("method", Text),
                    Required("path", Text),
                    Required("operationId", NullableText),
                    Required("summary", NullableText)
                )
            )
        )
    );

    private static readonly JsonShape Diagnostic = Fields(
        Required("severity", OneOf("error", "warning")),
        Required("pointer", NullableText),
        Required("message", Text)
    );

    private static readonly JsonShape GenOpenApi = Fields(
        Required("schemaVersion", Whole),
        Required("command", Text),
        Required("mode", OneOf("validate", "generate", "check")),
        Required("success", Flag),
        Required("exitCode", Whole),
        Required("results", ListOf(Result)),
        Optional("spec", Spec),
        Optional("diagnostics", ListOf(Diagnostic)),
        Required("error", NullOr(Issue))
    );

    private static readonly JsonShape Operation = Fields(
        Required("method", Text),
        Required("path", Text),
        Required("call", Text)
    );

    private static readonly JsonShape Change = Fields(
        Required("severity", OneOf("breaking", "non-breaking")),
        Required("kind", Text),
        Required("operation", NullOr(Operation)),
        Required("type", NullableText),
        Required("member", NullableText),
        Required("before", NullableText),
        Required("after", NullableText),
        Required("message", Text)
    );

    private static readonly JsonShape ApiDiffDocument = Fields(
        Required("schemaVersion", Whole),
        Required("command", Text),
        Required("success", Flag),
        Required("exitCode", Whole),
        Required("changes", ListOf(Change)),
        Required("summary", Fields(Required("breaking", Whole), Required("nonBreaking", Whole))),
        Required("error", NullOr(Issue))
    );

    private static readonly JsonShape ApiFailureDocument = Fields(
        Required("schemaVersion", Whole),
        Required("command", Text),
        Required("success", Flag),
        Required("exitCode", Whole),
        Optional("suggestions", ListOf(Text)),
        Required("error", NullOr(Issue))
    );

    private static JsonNode Document(CommandRun run)
    {
        run.Error.ShouldBe(string.Empty);
        return JsonNode.Parse(run.Output).ShouldNotBeNull();
    }

    private static void AssertGenOpenApi(CommandRun run, string mode, int exitCode)
    {
        JsonNode document = Document(run);

        GenOpenApi.Problems(document).ShouldBeEmpty();
        run.ExitCode.ShouldBe(exitCode);
        document["exitCode"].ShouldNotBeNull().GetValue<int>().ShouldBe(exitCode);
        document["success"].ShouldNotBeNull().GetValue<bool>().ShouldBe(exitCode == 0);
        document["schemaVersion"].ShouldNotBeNull().GetValue<int>().ShouldBe(1);
        document["command"].ShouldNotBeNull().GetValue<string>().ShouldBe("gen openapi");
        document["mode"].ShouldNotBeNull().GetValue<string>().ShouldBe(mode);
        if (mode != "validate")
        {
            document["spec"].ShouldBeNull();
            document["diagnostics"].ShouldBeNull();
        }
        else if (document["error"] == null)
        {
            document["spec"].ShouldNotBeNull();
        }
        foreach (JsonNode? result in document["results"].ShouldNotBeNull().AsArray())
        {
            JsonNode entry = result.ShouldNotBeNull();
            (entry["status"].ShouldNotBeNull().GetValue<string>() == "failed").ShouldBe(
                entry["error"] != null
            );
        }
    }

    private static string CreateTempDirectory()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-envelope-tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static CommandRun GenOpenApiRun(params string[] arguments) =>
        CommandHarness.Run(["gen", "openapi", .. arguments, "--json"]);

    [Fact]
    public void Validate_HasTheSpecAndDiagnostics_AndNoResults()
    {
        CommandRun run = GenOpenApiRun("--source", TestPaths.SpecPath("minimal"));

        AssertGenOpenApi(run, "validate", 0);
        JsonNode document = Document(run);
        document["spec"].ShouldNotBeNull();
        document["diagnostics"].ShouldNotBeNull();
        document["results"].ShouldNotBeNull().AsArray().ShouldBeEmpty();
    }

    [Fact]
    public void Validate_OfASpecWithErrors_ReportsDiagnosticsAndSpecInvalid()
    {
        CommandRun run = GenOpenApiRun("--source", TestPaths.FixturePath("openapi-invalid.json"));

        AssertGenOpenApi(run, "validate", 1);
        JsonNode document = Document(run);
        document["diagnostics"].ShouldNotBeNull().AsArray().ShouldNotBeEmpty();
        document["error"]
            .ShouldNotBeNull()["code"]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe("SPEC_INVALID");
    }

    [Fact]
    public void GenerateAndCheck_HaveOneResultWithItsWarnings_AndNoSpec()
    {
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "out", "api.ts");
            File.Copy(TestPaths.SpecPath("edge-cases"), spec);

            CommandRun written = GenOpenApiRun("--source", spec, "--output", output);
            CommandRun unchanged = GenOpenApiRun("--source", spec, "--output", output);
            CommandRun upToDate = GenOpenApiRun("--source", spec, "--output", output, "--check");
            File.WriteAllText(output, "// old");
            CommandRun stale = GenOpenApiRun("--source", spec, "--output", output, "--check");
            CommandRun missing = GenOpenApiRun(
                "--source",
                spec,
                "--output",
                Path.Combine(dir, "gone.ts"),
                "--check"
            );

            AssertGenOpenApi(written, "generate", 0);
            AssertGenOpenApi(unchanged, "generate", 0);
            AssertGenOpenApi(upToDate, "check", 0);
            AssertGenOpenApi(stale, "check", 1);
            AssertGenOpenApi(missing, "check", 1);
            Document(written)["results"]
                .ShouldNotBeNull()[0]
                .ShouldNotBeNull()["warnings"]
                .ShouldNotBeNull()
                .AsArray()
                .ShouldNotBeEmpty();
            Document(written)["spec"].ShouldBeNull();
            Document(stale)["results"]
                .ShouldNotBeNull()[0]
                .ShouldNotBeNull()["status"]
                .ShouldNotBeNull()
                .GetValue<string>()
                .ShouldBe("stale");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ConfiguredRun_HasOneResultPerClient_AndTheFailedOnesCarryTheirError()
    {
        string dir = CreateTempDirectory();
        string previous = Directory.GetCurrentDirectory();
        try
        {
            File.Copy(TestPaths.SpecPath("minimal"), Path.Combine(dir, "spec.json"));
            File.WriteAllText(
                Path.Combine(dir, "catalyst.config.json"),
                """
                { "gen": { "openapi": { "clients": [
                  { "name": "Works", "source": "spec.json", "output": "out" },
                  { "name": "NoSource", "output": "out" },
                  { "name": "Missing", "source": "gone.json", "output": "out" }
                ] } } }
                """
            );
            Directory.SetCurrentDirectory(dir);

            CommandRun run = GenOpenApiRun();

            AssertGenOpenApi(run, "generate", 1);
            Document(run)["results"].ShouldNotBeNull().AsArray().Count.ShouldBe(3);
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Failures_AreADocumentWithAnError_AndNothingOnStderr()
    {
        string missing = Path.Combine(Path.GetTempPath(), "catalyst-missing", "api.json");

        CommandRun notFound = GenOpenApiRun("--source", missing);
        CommandRun usage = GenOpenApiRun("--output", "api.ts");
        CommandRun mistyped = GenOpenApiRun("--source", missing, "--outptu", "x.ts");

        AssertGenOpenApi(notFound, "validate", 1);
        AssertGenOpenApi(usage, "generate", 2);
        AssertGenOpenApi(mistyped, "validate", 2);
        Document(notFound)["error"]
            .ShouldNotBeNull()["code"]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe("SOURCE_NOT_FOUND");
        Document(usage)["error"]
            .ShouldNotBeNull()["code"]
            .ShouldNotBeNull()
            .GetValue<string>()
            .ShouldBe("USAGE");
    }

    [Fact]
    public void ApiDiff_HasChangesAndSummary_InTheDocumentedShape()
    {
        string dir = CreateTempDirectory();
        try
        {
            JsonObject spec = (JsonObject)
                JsonNode
                    .Parse(File.ReadAllText(TestPaths.SpecPath("edge-cases")))
                    .ShouldNotBeNull();
            spec["paths"].ShouldNotBeNull().AsObject().Remove("/ping");
            string after = Path.Combine(dir, "after.json");
            File.WriteAllText(after, spec.ToJsonString());

            CommandRun run = CommandHarness.Run(
                "api",
                "diff",
                "--base",
                TestPaths.SpecPath("edge-cases"),
                "--source",
                after,
                "--json"
            );

            JsonNode document = Document(run);
            ApiDiffDocument.Problems(document).ShouldBeEmpty();
            document["changes"].ShouldNotBeNull().AsArray().ShouldNotBeEmpty();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void ApiFailures_ShareTheEnvelope_AndMayCarrySuggestions()
    {
        CommandRun unknown = CommandHarness.Run(
            "api",
            "show",
            "get.serch",
            "--source",
            TestPaths.SpecPath("edge-cases"),
            "--json"
        );
        CommandRun usage = CommandHarness.Run(
            "api",
            "show",
            "--source",
            TestPaths.SpecPath("edge-cases"),
            "--nope",
            "--json"
        );

        ApiFailureDocument.Problems(Document(unknown)).ShouldBeEmpty();
        ApiFailureDocument.Problems(Document(usage)).ShouldBeEmpty();
        Document(unknown)["suggestions"].ShouldNotBeNull().AsArray().ShouldNotBeEmpty();
    }

    /// <summary>The check is only worth something if it fails on a document that has drifted from the shape.</summary>
    [Fact]
    public void TheShapeCheck_FindsAMissingField_AnExtraField_AWrongKind_AndAWrongOrder()
    {
        JsonNode document = Document(GenOpenApiRun("--source", TestPaths.SpecPath("minimal")));
        GenOpenApi.Problems(document).ShouldBeEmpty();

        JsonNode withoutError = document.DeepClone();
        withoutError.AsObject().Remove("error");
        JsonNode withExtra = document.DeepClone();
        withExtra["extra"] = 1;
        JsonNode wrongKind = document.DeepClone();
        wrongKind["exitCode"] = "0";
        JsonNode wrongValue = document.DeepClone();
        wrongValue["mode"] = "verify";
        JsonNode reordered = document.DeepClone();
        reordered.AsObject().Remove("command");
        reordered["command"] = "gen openapi";

        GenOpenApi.Problems(withoutError).ShouldBe(["$: missing field \"error\""]);
        GenOpenApi.Problems(withExtra).ShouldBe(["$: unexpected field \"extra\""]);
        GenOpenApi.Problems(wrongKind).ShouldBe(["$.exitCode: String where Number is required"]);
        GenOpenApi.Problems(wrongValue).ShouldHaveSingleItem().ShouldStartWith("$.mode:");
        GenOpenApi.Problems(reordered).ShouldHaveSingleItem().ShouldStartWith("$: fields come as");
    }
}
