using System.ComponentModel;
using System.Diagnostics;
using Shouldly;

namespace Catalyst.Tests.TypeScript;

/// <summary>
/// Proves the snapshots are real TypeScript: every snapshot must compile with tsc --strict, and the
/// compiled clients are exercised against a stubbed fetch (runtime/*.test.mjs, run by node:test).
/// The files in types/ are code written against a client: the compiler must accept it, and reject the lines marked @ts-expect-error.
/// Needs node on PATH and the pinned TypeScript compiler (see TypeScriptToolchain); nothing is installed or written inside the repo.
/// </summary>
[Collection("TypeScript")]
public class GeneratedTypeScriptTests
{
    private readonly TypeScriptToolchain _toolchain;

    public GeneratedTypeScriptTests(TypeScriptToolchain toolchain)
    {
        _toolchain = toolchain;
    }

    [Fact]
    public async Task GeneratedClients_PassTheNodeRuntimeTests()
    {
        ToolResult compile = _toolchain.Compile;
        compile.ExitCode.ShouldBe(
            0,
            "tsc must compile the snapshots with strict settings before the runtime tests can run:"
                + Environment.NewLine
                + compile.Output
        );

        ToolResult result = await TypeScriptToolchain.RunAsync(
            "node",
            ["--test", "runtime/*.test.mjs"],
            _toolchain.ProjectDirectory
        );

        result.ExitCode.ShouldBe(0, "node --test failed:" + Environment.NewLine + result.Output);
    }
}

/// <summary>Every test class that needs the TypeScript toolchain shares one instance, so the snapshots are compiled once.</summary>
[CollectionDefinition("TypeScript")]
public sealed class TypeScriptCollection : ICollectionFixture<TypeScriptToolchain> { }

/// <summary>
/// Copies the TypeScript project and the snapshots into a temp folder, compiles them there and removes the folder afterwards,
/// so no test writes into the repo tree. The compiler is never installed here: it comes from CATALYST_TSC or from
/// Catalyst.Tests/TypeScript/node_modules (run npm ci there once); a missing compiler fails the tests with that instruction.
/// </summary>
public sealed class TypeScriptToolchain : IAsyncLifetime
{
    private const string CompilerPathVariable = "CATALYST_TSC";

    private static readonly TimeSpan ToolTimeout = TimeSpan.FromMinutes(5);

    private string? _workDirectory;

    public ToolResult? CompileResult { get; private set; }

    public ToolResult Compile =>
        CompileResult ?? throw new InvalidOperationException("The toolchain is not initialized.");

    /// <summary>The copy of Catalyst.Tests/TypeScript the compiler and the runtime tests run in.</summary>
    public string ProjectDirectory =>
        Path.Combine(
            _workDirectory
                ?? throw new InvalidOperationException("The toolchain is not initialized."),
            "TypeScript"
        );

    public async ValueTask InitializeAsync()
    {
        string compiler = FindCompiler();
        _workDirectory = Path.Combine(
            Path.GetTempPath(),
            "catalyst-typescript-" + Guid.NewGuid().ToString("N")
        );
        CopyProject(TestPaths.TypeScriptDirectory, ProjectDirectory);
        CopySnapshots(Path.Combine(_workDirectory, "Snapshots"));

        CompileResult = await RunAsync("node", [compiler, "-p", "tsconfig.json"], ProjectDirectory);
    }

    public ValueTask DisposeAsync()
    {
        if (_workDirectory != null)
        {
            Directory.Delete(_workDirectory, recursive: true);
        }

        return ValueTask.CompletedTask;
    }

    private static string FindCompiler()
    {
        string? fromEnvironment = Environment.GetEnvironmentVariable(CompilerPathVariable);
        string compiler = string.IsNullOrWhiteSpace(fromEnvironment)
            ? Path.Combine(
                TestPaths.TypeScriptDirectory,
                "node_modules",
                "typescript",
                "bin",
                "tsc"
            )
            : fromEnvironment;

        if (!File.Exists(compiler))
        {
            throw new InvalidOperationException(
                $"The TypeScript compiler was not found at '{compiler}'. Run 'npm ci' in "
                    + $"{TestPaths.TypeScriptDirectory} once, or set {CompilerPathVariable} to the path of tsc "
                    + "(typescript/bin/tsc). The tests never install it themselves."
            );
        }

        return compiler;
    }

    private static void CopyProject(string source, string target)
    {
        Directory.CreateDirectory(target);
        foreach (string file in new[] { "package.json", "tsconfig.json" })
        {
            File.Copy(Path.Combine(source, file), Path.Combine(target, file));
        }

        foreach (string folder in new[] { "runtime", "types" })
        {
            Directory.CreateDirectory(Path.Combine(target, folder));
            foreach (string file in Directory.GetFiles(Path.Combine(source, folder)))
            {
                File.Copy(file, Path.Combine(target, folder, Path.GetFileName(file)));
            }
        }
    }

    private static void CopySnapshots(string target)
    {
        Directory.CreateDirectory(target);
        foreach (string name in TestPaths.SnapshotSpecs)
        {
            File.Copy(TestPaths.SnapshotPath(name), Path.Combine(target, name + ".ts"));
        }
    }

    /// <summary>
    /// Runs a command and captures its output.
    /// Reading to the end after the process exits drains whatever is left in the pipes.
    /// </summary>
    public static async Task<ToolResult> RunAsync(
        string tool,
        IReadOnlyList<string> arguments,
        string workingDirectory
    )
    {
        ProcessStartInfo startInfo = new()
        {
            FileName = tool,
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };

        foreach (string argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process process;
        try
        {
            process = Process.Start(startInfo).ShouldNotBeNull();
        }
        catch (Win32Exception ex)
        {
            throw new InvalidOperationException(
                $"Could not start '{tool}'. These tests need node on PATH (Node 22 or newer). {ex.Message}",
                ex
            );
        }

        using (process)
        {
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(
                TestContext.Current.CancellationToken
            );
            timeout.CancelAfter(ToolTimeout);
            Task<string> output = process.StandardOutput.ReadToEndAsync(timeout.Token);
            Task<string> error = process.StandardError.ReadToEndAsync(timeout.Token);

            try
            {
                await process.WaitForExitAsync(timeout.Token);
            }
            catch (OperationCanceledException)
                when (!TestContext.Current.CancellationToken.IsCancellationRequested)
            {
                process.Kill(entireProcessTree: true);
                throw new TimeoutException(
                    $"'{tool} {string.Join(' ', arguments)}' did not finish within {ToolTimeout.TotalMinutes} minutes.",
                    new OperationCanceledException(timeout.Token)
                );
            }

            return new ToolResult(process.ExitCode, await output + await error);
        }
    }
}

public sealed record ToolResult(int ExitCode, string Output);
