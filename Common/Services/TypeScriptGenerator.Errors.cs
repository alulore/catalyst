using System.Globalization;
using Auxil.CodeGeneration.Common.Builders;
using Auxil.CodeGeneration.Common.Builders.Scopes;
using Auxil.CodeGeneration.Common.Languages;
using Auxil.CodeGeneration.Common.Model;
using Catalyst.Common.Models;
using Microsoft.OpenApi;

namespace Catalyst.Common.Services;

internal sealed partial class TypeScriptGenerator
{
    private const string DefaultStatus = "default";

    private const string DescribesStatus =
        "init?.errorStatuses?.some((s) => s === String(response.status) || s === `${Math.floor(response.status / 100)}XX` || s === \"default\")";

    /// <summary>The types of shared responses (components/responses), so operations that refer to the same one share its type.</summary>
    private readonly Dictionary<string, ErrorType> _sharedErrorTypes = [];

    /// <summary>Name of the generated helper type; null when no operation describes an error body.</summary>
    private string? _operationErrorName;

    /// <summary>
    /// The error responses with a JSON body. A "default" response that already describes the success payload
    /// (see <see cref="FindSuccessResponse"/>) is not an error.
    /// </summary>
    private static List<ErrorSelection> SelectErrors(OpenApiOperation operation)
    {
        IOpenApiResponse? success = FindSuccessResponse(operation);
        List<ErrorSelection> errors = [];

        foreach (KeyValuePair<string, IOpenApiResponse> entry in operation.Responses ?? [])
        {
            if (
                ReferenceEquals(entry.Value, success)
                || NormalizeErrorStatus(entry.Key) is not { } status
                || entry.Value.Content is not { Count: > 0 } content
            )
            {
                continue;
            }

            KeyValuePair<string, IOpenApiMediaType> best = content
                .OrderBy(media => MediaTypeRank(media.Key))
                .First();

            if (MediaTypeRank(best.Key) == 0 && best.Value.Schema is { } schema)
            {
                errors.Add(
                    new ErrorSelection(
                        status,
                        schema,
                        best.Key,
                        (entry.Value as OpenApiResponseReference)?.Reference.Id
                    )
                );
            }
        }

        return errors.DistinctBy(e => e.Status).ToList();
    }

    /// <summary>"default", an exact status or a range from 3XX to 5XX in upper case; null for anything that is no error.</summary>
    private static string? NormalizeErrorStatus(string key)
    {
        string status = key.ToUpperInvariant();

        if (status == "DEFAULT")
        {
            return DefaultStatus;
        }

        bool isError = status.Length == 3 && status[0] is >= '3' and <= '5';
        return isError && (status.EndsWith("XX", StringComparison.Ordinal) || IsExactStatus(status))
            ? status
            : null;
    }

    private static bool IsExactStatus(string status) =>
        int.TryParse(status, NumberStyles.None, CultureInfo.InvariantCulture, out _);

    /// <summary>
    /// Declares the inline error bodies and the helper type. Runs after every request and response type is named, so
    /// describing an error never renames an existing type.
    /// </summary>
    private void BuildErrorTypes(FileScope<TypeScript> file, List<OperationInfo> operations)
    {
        foreach (OperationInfo operation in operations)
        {
            foreach (ErrorSelection selection in operation.ErrorSelections)
            {
                ErrorType error = ResolveErrorType(file, operation, selection);
                if (error.Type == "any")
                {
                    continue;
                }

                operation.Errors.Add(
                    new ApiErrorResponse(selection.Status, error.Type, selection.MediaType)
                );
                operation.ErrorRefs.AddRange(error.References);
            }
        }

        if (!operations.Any(o => o.Errors.Count > 0))
        {
            return;
        }

        _operationErrorName = AllocateTypeName("OperationError");
        file.TypeAlias(
                _operationErrorName + "<TBodies extends object, TOther = undefined>",
                "(ProblemDetail & { body?: TOther }) | { [S in keyof TBodies]: ProblemDetail & { status: S; body: TBodies[S] } }[keyof TBodies]"
            )
            .Export()
            .Doc(
                "An error of an operation that describes its error bodies per HTTP status.\nCheck status, then body: body is undefined when the server answered with something the API does not describe."
            )
            .EndTypeAlias();

        foreach (OperationInfo operation in operations.Where(o => o.Errors.Count > 0))
        {
            operation.ErrorType = DescribeErrorType(_operationErrorName, operation.Errors);
        }
    }

    private ErrorType ResolveErrorType(
        FileScope<TypeScript> file,
        OperationInfo operation,
        ErrorSelection selection
    )
    {
        if (
            selection.SharedId is { } id
            && _sharedErrorTypes.TryGetValue(id, out ErrorType? shared)
        )
        {
            return shared;
        }

        string suggestedName = selection.SharedId is { } sharedId
            ? sharedId + (sharedId.EndsWith("Error", StringComparison.Ordinal) ? "" : "Error")
            : operation.Name + "Error" + selection.Status;

        string type = string.Empty;
        List<string> references = CaptureReferences(() =>
            type = ResolveType(file, suggestedName, selection.Schema)
        );
        ErrorType resolved = new(type, references);

        if (selection.SharedId != null)
        {
            _sharedErrorTypes[selection.SharedId] = resolved;
        }

        return resolved;
    }

    /// <summary>Only an exact status can narrow the union; ranges and "default" describe the body of every other status.</summary>
    private static string DescribeErrorType(string helperName, List<ApiErrorResponse> errors)
    {
        ILookup<bool, ApiErrorResponse> byExactness = errors.ToLookup(e => IsExactStatus(e.Status));
        List<string> exact = byExactness[true].Select(e => $"{e.Status}: {e.Type}").ToList();
        List<string> other = byExactness[false].Select(e => e.Type).Distinct().ToList();

        string bodies = exact.Count == 0 ? "{}" : "{ " + string.Join("; ", exact) + " }";
        return other.Count == 0
            ? $"{helperName}<{bodies}>"
            : $"{helperName}<{bodies}, {string.Join(" | ", other)}>";
    }

    /// <summary>
    /// The status is always the one of the HTTP response, never the one a body claims, because it decides the type of
    /// the body.
    /// </summary>
    private void EmitErrorResponse(BodyBuilder<TypeScript> err)
    {
        bool hasTypedErrors = _operationErrorName != null;

        err.Const("errorText", (CodeType?)null, "await response.text().catch(() => \"\")");
        err.Var(
            "problemDetail",
            hasTypedErrors ? "ProblemDetail & { body?: unknown }" : "ProblemDetail",
            "{ status: response.status, title: response.statusText }"
        );
        err.Try(t =>
            {
                t.Const("parsed", (CodeType?)null, "JSON.parse(errorText)");
                t.If("parsed && typeof parsed === \"object\"", parsed =>
                {
                    parsed.Line(
                        "const { type, title, status: _, detail, instance, ...rest } = parsed;"
                    );
                    parsed.Line("problemDetail = {");
                    parsed.Line("    type,");
                    parsed.Line("    title: title || response.statusText,");
                    parsed.Line("    status: response.status,");
                    parsed.Line("    detail: detail || errorText,");
                    parsed.Line("    instance,");
                    parsed.Line("    extensions: Object.keys(rest).length > 0 ? rest : undefined,");
                    parsed.Line("};");
                });

                if (hasTypedErrors)
                {
                    t.If(DescribesStatus, described =>
                        described.Line("problemDetail.body = parsed;")
                    );
                }
            })
            .Catch(null, c =>
            {
                c.Line(
                    "problemDetail = { status: response.status, title: response.statusText, detail: errorText || `HTTP ${response.status}` };"
                );
            });
        err.Return("{ data: null, error: problemDetail as E }");
    }

    private sealed record ErrorSelection(
        string Status,
        IOpenApiSchema Schema,
        string MediaType,
        string? SharedId
    );

    private sealed record ErrorType(string Type, List<string> References);
}
