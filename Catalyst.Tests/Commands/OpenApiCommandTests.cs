using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Catalyst.Commands.Gen;
using Catalyst.Common.Configuration;
using Shouldly;
using Spectre.Console;

namespace Catalyst.Tests.Commands;

/// <summary>The tests that run the command replace the static AnsiConsole, so they must not overlap.</summary>
[Collection("AnsiConsole")]
public class OpenApiCommandTests
{
    private static CatalystConfig? ConfigOrNone(string[]? skipPaths) =>
        skipPaths == null ? null : ConfigWith(skipPaths);

    private static CatalystConfig ConfigWith(params string[] skipPaths) =>
        new()
        {
            Gen = new GenConfig
            {
                OpenApi = new OpenApiGenConfig { SkipPaths = skipPaths.ToList() },
            },
        };

    [Fact]
    public void Insecure_DefaultsToFalse_SoCertificateValidationStaysOn()
    {
        OpenApiCommand.Settings settings = new();

        settings.Insecure.ShouldBeFalse();
    }

    public sealed record SkipPathsRow(
        string Name,
        string[]? Cli,
        string[]? Config,
        string[] Expected
    )
    {
        public override string ToString() => Name;
    }

    private static SkipPathsRow[] SkipPathsRows()
    {
        return
        [
            new("the CLI wins over the config", ["/cli/"], ["/cfg/"], ["/cli/"]),
            new("the config applies when the CLI gives none", null, ["/cfg/"], ["/cfg/"]),
            new("none from either gives an empty list", null, null, []),
            new("a comma separated CLI value is split", ["/a/, /b/"], null, ["/a/", "/b/"]),
            new("a repeated CLI option adds up", ["/a/", "/b/"], null, ["/a/", "/b/"]),
        ];
    }

    [Fact]
    public void ResolveSkipPaths_TakesTheCliFirst_ThenTheConfig() =>
        Cases.Each(
            (SkipPathsRow row) =>
            {
                CatalystConfig? config = ConfigOrNone(row.Config);

                OpenApiCommand.ResolveSkipPaths(row.Cli, config).ShouldBe(row.Expected);
            },
            SkipPathsRows()
        );

    public sealed record OutputPathRow(
        string Name,
        string Output,
        string? ClassName,
        string Expected
    )
    {
        public override string ToString() => Name;
    }

    private static OutputPathRow[] OutputPathRows()
    {
        char separator = Path.DirectorySeparatorChar;
        return
        [
            new(
                "a trailing separator makes it a folder named after the class",
                $"src{separator}external-apis{separator}",
                "CommunicationApi",
                Path.Combine($"src{separator}external-apis", "CommunicationApi.ts")
            ),
            new(
                "a folder without a class name gets api.ts",
                $"src{separator}external-apis{separator}",
                null,
                Path.Combine($"src{separator}external-apis", "api.ts")
            ),
            new(
                "a plain file path passes through",
                "src\\external-apis\\api.ts",
                "CommunicationApi",
                "src\\external-apis\\api.ts"
            ),
            new(
                "characters invalid in a file name are replaced",
                $"out{separator}",
                "My/Api",
                Path.Combine("out", "My_Api.ts")
            ),
            new("an empty output stays empty", "", null, string.Empty),
            new("a blank output stays empty", "   ", null, string.Empty),
            new(
                "a path without an extension is a folder",
                Path.Combine("src", "clients"),
                "Api",
                Path.Combine("src", "clients", "Api.ts")
            ),
        ];
    }

    [Fact]
    public void ResolveOutputPath_NamesTheFileTheClientIsWrittenTo() =>
        Cases.Each(
            (OutputPathRow row) =>
            {
                OpenApiCommand.ResolveOutputPath(row.Output, row.ClassName).ShouldBe(row.Expected);
            },
            OutputPathRows()
        );

    public sealed record SettingsRow(
        string Name,
        bool IsValid,
        string? ExpectedLanguage,
        string Source = "",
        string? Language = null,
        string? Output = null,
        string? ClassName = null,
        string? SkipPath = null,
        bool Insecure = false
    )
    {
        public override string ToString() => Name;

        internal OpenApiCommand.Settings ToSettings() =>
            new()
            {
                Source = Source,
                Language = Language,
                Output = Output,
                ClassName = ClassName,
                SkipPaths = SkipPath == null ? null : [SkipPath],
                Insecure = Insecure,
            };
    }

    private static SettingsRow[] SettingsRows()
    {
        return
        [
            new("no source is fine for configured generation", true, null),
            new(
                "a language and an output are single client options",
                false,
                "typescript",
                Language: "typescript",
                Output: "api.ts"
            ),
            new("a class name needs a source", false, null, ClassName: "Api"),
            new("skip paths need a source", false, null, SkipPath: "/x/"),
            new("insecure needs a source", false, null, Insecure: true),
            new(
                "a language with a source needs an output",
                false,
                "typescript",
                Source: "spec.json",
                Language: "typescript"
            ),
            new(
                "a language with a source and an output is valid",
                true,
                "typescript",
                Source: "spec.json",
                Language: "typescript",
                Output: "api.ts"
            ),
            new(
                "an output alone means typescript",
                true,
                "typescript",
                Source: "spec.json",
                Output: "api.ts"
            ),
            new("a source alone has no language", true, null, Source: "spec.json"),
        ];
    }

    [Fact]
    public void Settings_AcceptOnlyCombinationsThatMakeSense_AndPickTheLanguage() =>
        Cases.Each(
            (SettingsRow row) =>
            {
                row.ToSettings().Validate().Successful.ShouldBe(row.IsValid);
                row.ToSettings().EffectiveLanguage.ShouldBe(row.ExpectedLanguage);
            },
            SettingsRows()
        );

    [Fact]
    public void ResolveOutputPath_TreatsExistingDirectoryAsDirectory()
    {
        string dir = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string result = OpenApiCommand.ResolveOutputPath(dir, "CommunicationApi");

            result.ShouldBe(Path.Combine(dir, "CommunicationApi.ts"));
        }
        finally
        {
            Directory.Delete(dir);
        }
    }

    [Fact]
    public void Run()
    {
        string source = Path.Combine(Path.GetTempPath(), "catalyst-missing", "api[1].json");

        CommandRun run = RunCommand("--source", source);

        run.ExitCode.ShouldBe(1);
        run.Error.ShouldContain("File not found", Case.Sensitive);
        run.Error.ShouldContain("api[1].json", Case.Sensitive);
        run.Output.ShouldNotContain("File not found", Case.Sensitive);

        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "broken.json");
            File.WriteAllText(spec, "{ \"openapi\": \"3.0.1\", \"info\": ");

            CommandRun run2 = RunCommand("--source", spec);

            run2.ExitCode.ShouldBe(1);
            run2.Error.ShouldContain("Failed to parse OpenAPI document", Case.Sensitive);
            run2.Error.ShouldNotContain("empty result", Case.Sensitive);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = CreateTempDirectory();
        try
        {
            string spec2 = Path.Combine(dir2, "spec.json");
            string output = Path.Combine(dir2, "out", "api.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec2);

            CommandRun first = RunCommand("--source", spec2, "--output", output);

            first.ExitCode.ShouldBe(0);
            first.Output.ShouldContain("TypeScript generated", Case.Sensitive);
            File.Exists(output).ShouldBeTrue();

            DateTime old = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(output, old);

            CommandRun second = RunCommand("--source", spec2, "--output", output);

            second.ExitCode.ShouldBe(0);
            second.Output.ShouldContain("Unchanged since the last generation", Case.Sensitive);
            File.GetLastWriteTimeUtc(output).ShouldBe(old);
        }
        finally
        {
            Directory.Delete(dir2, recursive: true);
        }
    }

    [Fact]
    public void Run_OutputLines()
    {
        Regex workbench = new(
            @"^[ \t]*TypeScript generated:[ \t]*(?<path>.+?)[ \t]*$",
            RegexOptions.Multiline
        );
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string nested = NestedDirectoryPast(dir, 200);
            string output = Path.GetFullPath($"{dir}/{nested}{Path.DirectorySeparatorChar}api.ts");
            output.Length.ShouldBeInRange(201, 259);
            File.Copy(TestPaths.SpecPath("minimal"), spec);

            string written = RunCommand(
                80,
                "--source",
                spec,
                "--output",
                $"{dir}/{nested}{Path.DirectorySeparatorChar}api.ts"
            ).Output;
            string unchanged = RunCommand(
                80,
                "--source",
                spec,
                "--output",
                $"{dir}/{nested}{Path.DirectorySeparatorChar}api.ts"
            ).Output;

            written.ShouldNotContain("Unchanged since", Case.Sensitive);
            unchanged.ShouldContain("Unchanged since", Case.Sensitive);
            AssertWorkbenchLine(workbench, written, output);
            AssertWorkbenchLine(workbench, unchanged, output);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = CreateTempDirectory();
        try
        {
            string spec2 = Path.Combine(dir2, "spec.json");
            File.Copy(TestPaths.SpecPath("edge-cases"), spec2);

            CommandRun run = RunCommand(
                "--source",
                spec2,
                "--output",
                Path.Combine(dir2, "api.ts")
            );

            run.ExitCode.ShouldBe(0);
            run.Output.ShouldContain("TypeScript generated", Case.Sensitive);
            run.Output.ShouldNotContain("Warning:", Case.Sensitive);
            run.Error.ShouldContain("Warning:", Case.Sensitive);
        }
        finally
        {
            Directory.Delete(dir2, recursive: true);
        }
    }

    /// <summary>
    /// On GitHub Actions Spectre reports ANSI support even though the output is redirected. The lines that tools parse
    /// must stay free of escape codes then, or "TypeScript generated:" and the other labels would no longer match.
    /// </summary>
    [Fact]
    public void Run_KeepsEscapeCodesOutOfTheParsedLines_EvenWhenTheConsoleReportsAnsi()
    {
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "api.ts");
            File.Copy(TestPaths.SpecPath("edge-cases"), spec);

            CommandRun generated = CommandHarness.Run(
                1000,
                ansi: true,
                ["gen", "openapi", "--source", spec, "--output", output]
            );
            File.WriteAllText(output, "// old");
            CommandRun stale = CommandHarness.Run(
                1000,
                ansi: true,
                ["gen", "openapi", "--source", spec, "--output", output, "--check"]
            );
            CommandRun failed = CommandHarness.Run(
                1000,
                ansi: true,
                ["gen", "openapi", "--source", Path.Combine(dir, "missing.json")]
            );

            generated.Output.ShouldContain("TypeScript generated: " + output, Case.Sensitive);
            generated.Error.ShouldContain("Warning: ", Case.Sensitive);
            stale.Output.ShouldContain("Out of date: " + output, Case.Sensitive);
            failed.Error.ShouldContain("Error: File not found", Case.Sensitive);
            new[] { generated.Output, generated.Error, stale.Output, failed.Error }
                .SelectMany(text => text.Split('\n'))
                .Where(line =>
                    line.Contains("TypeScript generated:", StringComparison.Ordinal)
                    || line.Contains("Out of date:", StringComparison.Ordinal)
                    || line.Contains("Warning:", StringComparison.Ordinal)
                    || line.Contains("Error:", StringComparison.Ordinal)
                )
                .ShouldAllBe(line => !line.Contains('\u001b', StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task RunAsync_ReportsCancelled_WithExitCode130_NotATimeout()
    {
        using CancellationTokenSource cancellation = new();
        await cancellation.CancelAsync();

        (int exitCode, string error) = await CapturingErrorAsync(() =>
            OpenApiCommand.RunAsync(
                new OpenApiCommand.Settings { Source = "http://127.0.0.1:1/openapi.json" },
                cancellation.Token
            )
        );

        exitCode.ShouldBe(130);
        error.ShouldContain("Cancelled.", Case.Sensitive);
        error.ShouldNotContain("timed out", Case.Sensitive);
    }

    [Fact]
    public void Check_Works()
    {
        new OpenApiCommand.Settings { Source = "spec.json", Check = true }
            .Validate()
            .Successful.ShouldBeFalse();
        new OpenApiCommand.Settings
        {
            Source = "spec.json",
            Check = true,
            Output = "api.ts",
        }
            .Validate()
            .Successful.ShouldBeTrue();
        new OpenApiCommand.Settings { Check = true }
            .Validate()
            .Successful.ShouldBeTrue();

        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "api.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec);
            RunCommand("--source", spec, "--output", output);

            CommandRun run = RunCommand("--source", spec, "--output", output, "--check");

            run.ExitCode.ShouldBe(0);
            run.Output.ShouldContain("Up to date: " + output, Case.Sensitive);
            run.Output.ShouldContain("1 client(s) up to date.", Case.Sensitive);
            run.Error.ShouldBe(string.Empty);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = CreateTempDirectory();
        try
        {
            string spec2 = Path.Combine(dir2, "spec.json");
            string output2 = Path.Combine(dir2, "api.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec2);
            File.WriteAllText(output2, "// hand edited");
            DateTime old = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(output2, old);

            CommandRun run2 = RunCommand("--source", spec2, "--output", output2, "--check");

            run2.ExitCode.ShouldBe(1);
            run2.Output.ShouldContain("Out of date: " + output2, Case.Sensitive);
            File.ReadAllText(output2).ShouldBe("// hand edited");
            File.GetLastWriteTimeUtc(output2).ShouldBe(old);
        }
        finally
        {
            Directory.Delete(dir2, recursive: true);
        }
    }

    [Fact]
    public void Check_ExitsOne_AndCreatesNothing_WhenTheFileIsMissing()
    {
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "not-yet", "api.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec);

            CommandRun run = RunCommand("--source", spec, "--output", output, "--check");

            run.ExitCode.ShouldBe(1);
            run.Output.ShouldContain("Missing: " + output, Case.Sensitive);
            Directory.Exists(Path.Combine(dir, "not-yet")).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Json_Works()
    {
        CommandRun run = RunCommand("--source", TestPaths.SpecPath("minimal"), "--json");

        JsonReport report = ParseReport(run);

        run.ExitCode.ShouldBe(0);
        report.SchemaVersion.ShouldBe(1);
        report.Command.ShouldBe("gen openapi");
        report.Mode.ShouldBe("validate");
        report.Success.ShouldBeTrue();
        report.ExitCode.ShouldBe(0);
        report.Results.ShouldBeEmpty();
        report.Error.ShouldBeNull();
        report.Spec.ShouldNotBeNull().Title.ShouldBe("Minimal API");
        report.Spec.Version.ShouldBe("1.0.0");
        report.Spec.Openapi.ShouldBe("3.0");
        report.Spec.PathCount.ShouldBe(10);
        report.Spec.SchemaCount.ShouldBe(1);
        report.Spec.Operations.ShouldContain(o =>
            o.Method == "GET"
            && o.Path == "/widgets"
            && o.Summary == "List widgets"
            && o.OperationId == null
        );
        (report.Diagnostics.ShouldNotBeNull()).ShouldBeEmpty();

        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "out", "api.ts");
            File.Copy(TestPaths.SpecPath("edge-cases"), spec);
            string messy = dir + "/out/../out/api.ts";

            JsonReport first = ParseReport(
                RunCommand("--source", spec, "--output", messy, "--json")
            );
            JsonReport second = ParseReport(
                RunCommand("--source", spec, "--output", messy, "--json")
            );

            first.Mode.ShouldBe("generate");
            first.Success.ShouldBeTrue();
            JsonResult result = first.Results.ShouldHaveSingleItem();
            result.Name.ShouldBeNull();
            result.Source.ShouldBe(spec);
            result.OutputPath.ShouldBe(output);
            result.Status.ShouldBe("written");
            result.Warnings.ShouldContain(w => w.Code == "PATH_PARAMETER_MISMATCH");
            result.Error.ShouldBeNull();
            second.Results.ShouldHaveSingleItem().Status.ShouldBe("unchanged");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string source = Path.Combine(Path.GetTempPath(), "catalyst-missing", "api[1].json");

        CommandRun run2 = RunCommand("--source", source, "--json");
        JsonReport report2 = ParseReport(run2);

        run2.ExitCode.ShouldBe(1);
        report2.Success.ShouldBeFalse();
        report2.Error.ShouldNotBeNull().Code.ShouldBe("SOURCE_NOT_FOUND");
        report2.Error.Message.ShouldContain("api[1].json", Case.Sensitive);
    }

    [Fact]
    public void Json_ReportsStaleFailedAndUsageErrors()
    {
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "api.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec);
            File.WriteAllText(output, "// old");

            CommandRun run = RunCommand("--source", spec, "--output", output, "--check", "--json");
            JsonReport report = ParseReport(run);

            run.ExitCode.ShouldBe(1);
            report.Mode.ShouldBe("check");
            report.Success.ShouldBeFalse();
            report.ExitCode.ShouldBe(1);
            report.Results.ShouldHaveSingleItem().Status.ShouldBe("stale");
            report.Error.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = CreateTempDirectory();
        string previous = Directory.GetCurrentDirectory();
        try
        {
            File.Copy(TestPaths.SpecPath("minimal"), Path.Combine(dir2, "spec.json"));
            File.WriteAllText(
                Path.Combine(dir2, "catalyst.config.json"),
                """
                { "gen": { "openapi": { "clients": [
                  { "name": "Works", "source": "spec.json", "output": "out" },
                  { "name": "NoSource", "output": "out" },
                  { "name": "Missing", "source": "gone.json", "output": "out" }
                ] } } }
                """
            );
            Directory.SetCurrentDirectory(dir2);

            CommandRun run2 = RunCommand("--json");
            JsonReport report2 = ParseReport(run2);

            run2.ExitCode.ShouldBe(1);
            report2.Mode.ShouldBe("generate");
            report2.Success.ShouldBeFalse();
            report2.Results.Select(r => r.Status).ShouldBe(["written", "failed", "failed"]);
            report2.Results[0].OutputPath.ShouldBe(Path.Combine(dir2, "out", "Works.ts"));
            report2.Results[1].Error.ShouldNotBeNull().Code.ShouldBe("CLIENT_INVALID");
            report2.Results[2].Error.ShouldNotBeNull().Code.ShouldBe("SOURCE_NOT_FOUND");
            report2.Error.ShouldBeNull();
        }
        finally
        {
            Directory.SetCurrentDirectory(previous);
            Directory.Delete(dir2, recursive: true);
        }

        CommandRun run3 = RunCommand("--output", "api.ts", "--json");
        JsonReport report3 = ParseReport(run3);

        run3.ExitCode.ShouldBe(2);
        report3.Error.ShouldNotBeNull().Code.ShouldBe("USAGE");
        report3.ExitCode.ShouldBe(2);
        report3.Success.ShouldBeFalse();
    }

    /// <summary>Spectre's parser rejects this before the command runs; --json still gets its document.</summary>
    [Fact]
    public void Json_ReportsAMistypedOption_AsAUsageError()
    {
        CommandRun run = RunCommand(
            "--source",
            TestPaths.SpecPath("minimal"),
            "--outptu",
            "x.ts",
            "--json"
        );
        JsonReport report = ParseReport(run);

        run.ExitCode.ShouldBe(2);
        report.Error.ShouldNotBeNull().Code.ShouldBe("USAGE");
        report.Error.Message.ShouldContain("outptu", Case.Sensitive);
    }

    [Fact]
    public void UsageErrors_ExitWithTwo_AndWriteNothing()
    {
        string dir = CreateTempDirectory();
        try
        {
            string spec = Path.Combine(dir, "spec.json");
            string output = Path.Combine(dir, "x.ts");
            File.Copy(TestPaths.SpecPath("minimal"), spec);

            CommandRun typo = RunCommand("--source", spec, "--outptu", output);
            CommandRun stray = RunCommand("--source", spec, "--output", output, "stray-argument");
            CommandRun incompatible = RunCommand("--output", output);
            CommandRun missingValue = RunCommand("--source");

            AssertUsageError(typo);
            AssertUsageError(stray);
            AssertUsageError(incompatible);
            AssertUsageError(missingValue);

            typo.Error.ShouldContain("outptu", Case.Sensitive);
            stray.Error.ShouldContain("stray-argument", Case.Sensitive);
            File.Exists(output).ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    private static void AssertUsageError(CommandRun run)
    {
        run.ExitCode.ShouldBe(2);
        run.Error.ShouldNotBe(string.Empty);
        run.Output.ShouldBe(string.Empty);
    }

    private static readonly JsonSerializerOptions ReportOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    private static JsonReport ParseReport(CommandRun run)
    {
        run.Error.ShouldBe(string.Empty);

        return JsonSerializer.Deserialize<JsonReport>(run.Output, ReportOptions).ShouldNotBeNull();
    }

    /// <summary>The documented JSON shape (see the README), spelled out independently of the production types.</summary>
    private sealed record JsonIssue(string Code, string Message);

    private sealed record JsonResult(
        string? Name,
        string Source,
        string? OutputPath,
        string Status,
        List<JsonIssue> Warnings,
        JsonIssue? Error
    );

    private sealed record JsonOperation(
        string Method,
        string Path,
        string? OperationId,
        string? Summary
    );

    private sealed record JsonSpec(
        string Title,
        string Version,
        string Openapi,
        int PathCount,
        int SchemaCount,
        List<JsonOperation> Operations
    );

    private sealed record JsonDiagnostic(string Severity, string? Pointer, string Message);

    private sealed record JsonReport(
        int SchemaVersion,
        string Command,
        string Mode,
        bool Success,
        int ExitCode,
        List<JsonResult> Results,
        JsonSpec? Spec,
        List<JsonDiagnostic>? Diagnostics,
        JsonIssue? Error
    );

    private static void AssertWorkbenchLine(Regex workbench, string stdout, string expectedPath)
    {
        Match match = workbench.Match(stdout.Replace("\r\n", "\n", StringComparison.Ordinal));
        match.Success.ShouldBeTrue(stdout);
        match.Groups["path"].Value.ShouldBe(expectedPath);
    }

    private static string NestedDirectoryPast(string dir, int length)
    {
        const string segment = "nested-directory-segment";
        int segments = 1;
        while (
            Path.GetFullPath(
                $"{dir}/{string.Join('/', Enumerable.Repeat(segment, segments))}{Path.DirectorySeparatorChar}api.ts"
            ).Length <= length
        )
        {
            segments++;
        }

        return string.Join('/', Enumerable.Repeat(segment, segments));
    }

    private static string CreateTempDirectory()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-command-tests",
            Guid.NewGuid().ToString("N")
        );
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static async Task<(int ExitCode, string Error)> CapturingErrorAsync(
        Func<Task<int>> action
    )
    {
        StringWriter error = new();
        IAnsiConsole previous = Terminal.Error;
        Terminal.Error = CommandHarness.CreateConsole(error);
        try
        {
            int exitCode = await action();
            return (exitCode, error.ToString());
        }
        finally
        {
            Terminal.Error = previous;
        }
    }

    private static CommandRun RunCommand(params string[] arguments) => RunCommand(1000, arguments);

    private static CommandRun RunCommand(int width, params string[] arguments)
    {
        return CommandHarness.Run(width, ["gen", "openapi", .. arguments]);
    }
}
