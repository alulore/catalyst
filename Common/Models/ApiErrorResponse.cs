namespace Catalyst.Common.Models;

/// <summary>An error body the spec describes. Status is the response key of the spec: "404", a range such as "4XX", or "default".</summary>
internal sealed record ApiErrorResponse(string Status, string Type, string MediaType);
