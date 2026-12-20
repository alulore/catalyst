using Catalyst.Commands.Api;
using Shouldly;

namespace Catalyst.Tests.Api;

/// <summary>
/// The comparison of two client models over generated models: a model never differs from itself, and swapping the
/// arguments turns every addition into a removal and every "became optional" into "became required".
/// </summary>
public class ApiDiffPropertyTests
{
    private const int Seed = 20261218;
    private const int Cases = 1500;

    private static readonly string[] Methods = ["GET", "POST", "PUT", "DELETE", "PATCH"];
    private static readonly string[] Templates = ["/a", "/a/{p}", "/a/{p}/b", "/c/{p}", "/d"];
    private static readonly string[] ParameterNames = ["id", "name", "page", "q", "limit"];
    private static readonly string[] ParameterPlaces = ["path", "query", "header"];
    private static readonly string[] ValueTypes =
    [
        "string",
        "number",
        "boolean",
        "string | null",
        "\"a\" | \"b\"",
        "\"a\" | \"b\" | \"c\"",
        "\"a\"",
        "T0",
        "T1[]",
        "Array<T2 | T0>",
    ];
    private static readonly string[] AliasTypes =
    [
        "string",
        "number",
        "T0 | T1",
        "T0 | T1 | T2",
        "\"x\" | \"y\"",
        "\"x\" | \"y\" | \"z\"",
        "Record<string, T1>",
    ];
    private static readonly string[] MediaTypes = ["application/json", "multipart/form-data"];
    private static readonly string[] EnumValues = ["red", "green", "blue", "amber"];

    private static ApiOperation RandomOperation(
        Random random,
        string method,
        string template,
        int id
    )
    {
        List<ApiParameter> parameters = [];
        foreach (string name in ParameterNames.Where(_ => random.Next(3) == 0))
        {
            string place = Property.Pick(random, ParameterPlaces);
            if (parameters.Any(p => p.In == place && p.WireName == name))
            {
                continue;
            }

            parameters.Add(
                new ApiParameter(
                    name,
                    name,
                    place,
                    place == "path" || random.Next(2) == 0,
                    Property.Pick(random, ValueTypes),
                    null
                )
            );
        }

        ApiBody? body =
            random.Next(3) == 0
                ? new ApiBody(
                    Property.Pick(random, ValueTypes),
                    Property.Pick(random, MediaTypes),
                    true
                )
                : null;
        string? operationId = random.Next(5) == 0 ? null : "op" + id;
        string name2 = "m" + id;
        return new ApiOperation(
            method,
            ExactPath(template, id),
            operationId,
            null,
            null,
            [],
            false,
            method.ToLowerInvariant(),
            name2,
            "signature" + random.Next(3),
            parameters,
            body,
            new ApiResponse(Property.Pick(random, ValueTypes), "application/json"),
            []
        );
    }

    private static TypeDeclaration RandomType(Random random, string name)
    {
        switch (random.Next(3))
        {
            case 0:
                List<TypeMember> members = ParameterNames
                    .Where(_ => random.Next(2) == 0)
                    .Select(n => new TypeMember(
                        n,
                        Property.Pick(random, ValueTypes),
                        random.Next(2) == 0
                    ))
                    .ToList();
                return new TypeDeclaration(name, "interface", name, string.Empty, [])
                {
                    Members = members,
                };
            case 1:
                return new TypeDeclaration(name, "enum", name, string.Empty, [])
                {
                    Values = EnumValues.Where(_ => random.Next(2) == 0).ToList(),
                };
            default:
                return new TypeDeclaration(name, "type", name, string.Empty, [])
                {
                    AliasType = Property.Pick(random, AliasTypes),
                };
        }
    }

    /// <summary>Operations are unique by method and exact path; templates that differ only in a parameter name may both occur.</summary>
    private static ClientModel RandomModel(Random random)
    {
        List<ApiOperation> operations = [];
        HashSet<string> keys = [];
        int count = random.Next(0, 7);
        for (int i = 0; i < count; i++)
        {
            string method = Property.Pick(random, Methods);
            string template = Property.Pick(random, Templates);
            if (keys.Add(method + " " + ExactPath(template, i)))
            {
                operations.Add(RandomOperation(random, method, template, i));
            }
        }

        List<TypeDeclaration> types = [];
        int typeCount = random.Next(0, 6);
        for (int i = 0; i < typeCount; i++)
        {
            types.Add(RandomType(random, "T" + i));
        }

        return new ClientModel(operations, types);
    }

    /// <summary>Two operations with one template get different parameter names, so some paths collide only after collapsing.</summary>
    private static string ExactPath(string template, int id) =>
        template.Replace(
            "{p}",
            "{" + ParameterNames[id % ParameterNames.Length] + "}",
            StringComparison.Ordinal
        );

    private static ClientModel Copy(ClientModel model)
    {
        return new ClientModel(
            model
                .Operations.Select(o =>
                    o with
                    {
                        Parameters = o.Parameters.Select(p => p with { }).ToList(),
                        Body = o.Body == null ? null : o.Body with { },
                    }
                )
                .ToList(),
            model
                .Types.Select(t =>
                    t with
                    {
                        Members = t.Members.Select(m => m with { }).ToList(),
                        Values = [.. t.Values],
                    }
                )
                .ToList()
        );
    }

    /// <summary>A model next to a changed copy of itself, so that most pairs differ in a few places only.</summary>
    private static (ClientModel Before, ClientModel After) RandomPair(Random random)
    {
        ClientModel before = RandomModel(random);
        if (random.Next(5) == 0)
        {
            return (before, RandomModel(random));
        }

        ClientModel after = Copy(before);
        int edits = random.Next(1, 5);
        for (int i = 0; i < edits; i++)
        {
            Edit(random, after);
        }

        return (before, after);
    }

    private static void Edit(Random random, ClientModel model)
    {
        switch (random.Next(10))
        {
            case 0 when model.Operations.Count > 0:
                model.Operations.RemoveAt(random.Next(model.Operations.Count));
                break;
            case 1:
                string method = Property.Pick(random, Methods);
                string template = Property.Pick(random, Templates);
                int newId = 100 + random.Next(100);
                if (
                    !model.Operations.Any(o =>
                        o.Method == method && o.Path == ExactPath(template, newId)
                    )
                )
                {
                    model.Operations.Add(RandomOperation(random, method, template, newId));
                }

                break;
            case 2 when model.Operations.Count > 0:
                int moved = random.Next(model.Operations.Count);
                string newTemplate = "/moved/" + random.Next(5);
                model.Operations[moved] = model.Operations[moved] with { Path = newTemplate };
                break;
            case 3 when model.Operations.Count > 0:
                int renamed = random.Next(model.Operations.Count);
                model.Operations[renamed] = model.Operations[renamed] with
                {
                    MethodName = "renamed" + random.Next(3),
                };
                break;
            case 4 when model.Operations.Count > 0:
                EditParameters(random, model);
                break;
            case 5 when model.Operations.Count > 0:
                int touched = random.Next(model.Operations.Count);
                ApiOperation operation = model.Operations[touched];
                model.Operations[touched] = operation with
                {
                    Body =
                        operation.Body == null || random.Next(3) == 0
                            ? (
                                random.Next(2) == 0
                                    ? null
                                    : new ApiBody(
                                        Property.Pick(random, ValueTypes),
                                        Property.Pick(random, MediaTypes),
                                        true
                                    )
                            )
                            : operation.Body with
                            {
                                Type =
                                    random.Next(2) == 0
                                        ? Property.Pick(random, ValueTypes)
                                        : operation.Body.Type,
                                MediaType = Property.Pick(random, MediaTypes),
                            },
                    Response = new ApiResponse(
                        Property.Pick(random, ValueTypes),
                        "application/json"
                    ),
                };
                break;
            case 6 when model.Types.Count > 0:
                model.Types.RemoveAt(random.Next(model.Types.Count));
                break;
            case 7:
                string typeName = "T" + random.Next(8);
                if (model.Types.All(t => t.Name != typeName))
                {
                    model.Types.Add(RandomType(random, typeName));
                }

                break;
            case 8 when model.Types.Count > 0:
                int replaced = random.Next(model.Types.Count);
                model.Types[replaced] = RandomType(random, model.Types[replaced].Name);
                break;
            case 9 when model.Types.Count > 0:
                int edited = random.Next(model.Types.Count);
                TypeDeclaration type = model.Types[edited];
                if (type.Members.Count > 0)
                {
                    int member = random.Next(type.Members.Count);
                    type.Members[member] =
                        random.Next(2) == 0
                            ? type.Members[member] with
                            {
                                Required = !type.Members[member].Required,
                            }
                            : type.Members[member] with
                            {
                                Type = Property.Pick(random, ValueTypes),
                            };
                }

                break;
        }
    }

    private static void EditParameters(Random random, ClientModel model)
    {
        int index = random.Next(model.Operations.Count);
        ApiOperation operation = model.Operations[index];
        List<ApiParameter> parameters = [.. operation.Parameters];
        switch (random.Next(4))
        {
            case 0 when parameters.Count > 0:
                parameters.RemoveAt(random.Next(parameters.Count));
                break;
            case 1:
                string place = Property.Pick(random, ParameterPlaces);
                string name = Property.Pick(random, ParameterNames);
                if (!parameters.Any(p => p.In == place && p.WireName == name))
                {
                    parameters.Add(
                        new ApiParameter(
                            name,
                            name,
                            place,
                            place == "path" || random.Next(2) == 0,
                            Property.Pick(random, ValueTypes),
                            null
                        )
                    );
                }

                break;
            case 2 when parameters.Count > 0:
                int flipped = random.Next(parameters.Count);
                parameters[flipped] = parameters[flipped] with
                {
                    Required = !parameters[flipped].Required,
                };
                break;
            case 3 when parameters.Count > 0:
                int retyped = random.Next(parameters.Count);
                parameters[retyped] = parameters[retyped] with
                {
                    Type = Property.Pick(random, ValueTypes),
                };
                break;
        }

        model.Operations[index] = operation with { Parameters = parameters };
    }

    private static string Show(ClientModel model)
    {
        string operations = string.Join(
            "; ",
            model.Operations.Select(o =>
                $"{o.Method} {o.Path} id={o.OperationId} call={o.Call} sig={o.Signature} params=[{string.Join(", ", o.Parameters.Select(p => $"{p.In}:{p.WireName}:{(p.Required ? "req" : "opt")}:{p.Type}"))}] body={o.Body?.Type}/{o.Body?.MediaType} response={o.Response.Type}"
            )
        );
        string types = string.Join(
            "; ",
            model.Types.Select(t =>
                $"{t.Name}:{t.Kind}:[{string.Join(", ", t.Members.Select(m => $"{m.Name}:{m.Type}:{m.Required}"))}][{string.Join(", ", t.Values)}]{t.AliasType}"
            )
        );
        return $"operations {{{operations}}} types {{{types}}}";
    }

    /// <summary>Each change as an add or remove of a family (direction 1 or -1), or a fixed change (direction 0).</summary>
    private static readonly Dictionary<string, (string Family, int Direction)> Directions = new()
    {
        [ChangeKind.OperationAdded] = ("operation", 1),
        [ChangeKind.OperationRemoved] = ("operation", -1),
        [ChangeKind.ParameterAddedRequired] = ("parameter", 1),
        [ChangeKind.ParameterAddedOptional] = ("parameter", 1),
        [ChangeKind.ParameterRemoved] = ("parameter", -1),
        [ChangeKind.ParameterBecameRequired] = ("parameter requiredness", 1),
        [ChangeKind.ParameterBecameOptional] = ("parameter requiredness", -1),
        [ChangeKind.BodyAdded] = ("body", 1),
        [ChangeKind.BodyRemoved] = ("body", -1),
        [ChangeKind.TypeAdded] = ("type", 1),
        [ChangeKind.TypeRemoved] = ("type", -1),
        [ChangeKind.TypePropertyAddedRequired] = ("type property", 1),
        [ChangeKind.TypePropertyAddedOptional] = ("type property", 1),
        [ChangeKind.TypePropertyRemoved] = ("type property", -1),
        [ChangeKind.TypePropertyBecameRequired] = ("type property requiredness", 1),
        [ChangeKind.TypePropertyBecameOptional] = ("type property requiredness", -1),
        [ChangeKind.TypeMemberAdded] = ("type member", 1),
        [ChangeKind.TypeMemberRemoved] = ("type member", -1),
    };

    private static List<string> Signatures(List<ApiChange> changes, int flip)
    {
        return changes
            .Select(change =>
            {
                (string family, int direction) = Directions.GetValueOrDefault(
                    change.Kind,
                    (change.Kind, 0)
                );
                string operation =
                    family == "operation"
                        ? $"{change.Operation?.Method} {change.Operation?.Path} {change.Operation?.Call}"
                        : string.Empty;
                return $"{family}|{direction * flip}|{change.Type}|{change.Member}|{operation}";
            })
            .OrderBy(signature => signature, StringComparer.Ordinal)
            .ToList();
    }

    [Fact]
    public void Compare_FindsNothing_WhenAModelIsComparedWithACopyOfItself()
    {
        Property.ForAll(
            Seed,
            Cases,
            RandomModel,
            model =>
            {
                List<ApiChange> changes = ApiDiff.Compare(model, Copy(model));
                return changes.Count == 0
                    ? null
                    : "found " + string.Join(", ", changes.Select(c => c.Kind + " " + c.Message));
            },
            Show
        );
    }

    [Fact]
    public void Compare_TurnsEveryAdditionIntoARemoval_WhenTheArgumentsAreSwapped()
    {
        int differing = 0;
        Property.ForAll(
            Seed,
            Cases,
            RandomPair,
            pair =>
            {
                List<ApiChange> forward = ApiDiff.Compare(pair.Before, pair.After);
                List<ApiChange> backward = ApiDiff.Compare(pair.After, pair.Before);
                if (forward.Count > 0)
                {
                    differing++;
                }

                List<string> expected = Signatures(forward, flip: -1);
                List<string> actual = Signatures(backward, flip: 1);
                return expected.SequenceEqual(actual)
                    ? null
                    : $"forward {string.Join(" ; ", Signatures(forward, 1))} but swapped {string.Join(" ; ", actual)}";
            },
            pair => $"before {Show(pair.Before)} after {Show(pair.After)}"
        );

        differing.ShouldBeGreaterThan(Cases / 2);
    }
}
