using Catalyst.Commands.Api;
using Shouldly;

namespace Catalyst.Tests.Api;

/// <summary>Selector resolution, suggestions and the type closure, against the real fixtures.</summary>
public class ApiLookupTests
{
    private static ClientModel ModelOf(string spec)
    {
        TypeScriptGenerator generator = SpecLoader.CreateGenerator(SpecLoader.Load(spec));
        generator.Generate();
        return generator.Model;
    }

    [Fact]
    public void FindOperation()
    {
        Cases.Each(
            (string selector, string expectedCall) =>
            {
                OperationMatch match = ApiLookup.FindOperation(ModelOf("edge-cases"), selector);

                (match.Operation?.Call).ShouldBe(expectedCall);
            },
            [
                ("GET /items/{id}", "client.get.itemsId"),
                ("get /items/{whatever}", "client.get.itemsId"),
                ("PUT /items/{id}", "client.put.itemsId"),
                ("getSearch", "client.get.search"),
                ("GETSEARCH", "client.get.search"),
                ("get.search", "client.get.search"),
                ("client.get.search", "client.get.search"),
                ("PostcodeLookup", "client.post.postcodeLookup"),
                ("post.PostcodeLookup", "client.post.postcodeLookup"),
            ]
        );

        Cases.Each(
            (string selector, string expectedCall) =>
            {
                OperationMatch match = ApiLookup.FindOperation(ModelOf("spotify"), selector);

                (match.Operation?.Call).ShouldBe(expectedCall);
            },
            [
                ("GET /albums/{id}", "client.get.anAlbum"),
                ("get-an-album", "client.get.anAlbum"),
                ("get.anAlbum", "client.get.anAlbum"),
            ]
        );

        ApiOperation First(string path) =>
            new(
                "GET",
                path,
                "same",
                null,
                null,
                [],
                false,
                "get",
                "same",
                "same()",
                [],
                null,
                new ApiResponse("void", null),
                []
            );
        ClientModel model = new([First("/a/{x}"), First("/b/{y}")], []);

        OperationMatch byId = ApiLookup.FindOperation(model, "same");
        OperationMatch byShape = ApiLookup.FindOperation(
            new ClientModel([First("/a/{x}"), First("/a/{y}")], []),
            "GET /a/{z}"
        );

        byId.ErrorCode.ShouldBe("OPERATION_AMBIGUOUS");
        byId.Suggestions.Count.ShouldBe(2);
        byShape.ErrorCode.ShouldBe("OPERATION_AMBIGUOUS");

        OperationMatch typo = ApiLookup.FindOperation(ModelOf("edge-cases"), "get.serch");
        OperationMatch spotify = ApiLookup.FindOperation(ModelOf("spotify"), "album");

        typo.ErrorCode.ShouldBe("OPERATION_NOT_FOUND");
        typo.Suggestions[0].ShouldContain("client.get.search", Case.Sensitive);
        spotify.ErrorCode.ShouldBe("OPERATION_NOT_FOUND");
        spotify.Suggestions.Count.ShouldBeInRange(1, 5);
        spotify.Suggestions.ShouldAllBe(s =>
            s.Contains("lbum", StringComparison.OrdinalIgnoreCase)
        );
    }

    [Fact]
    public void FindType_AcceptsTheGeneratedNameOrTheComponentName()
    {
        ClientModel model = ModelOf("edge-cases");

        (ApiLookup.FindType(model, "Item_Dto")?.Name).ShouldBe("Item_Dto");
        (ApiLookup.FindType(model, "Item.Dto")?.Name).ShouldBe("Item_Dto");
        (ApiLookup.FindType(model, "item.dto")?.Name).ShouldBe("Item_Dto");
        ApiLookup.FindType(model, "Nope").ShouldBeNull();
    }

    [Fact]
    public void TypeClosure()
    {
        ClientModel model = ModelOf("spotify");

        ApiLookup
            .TypeClosure(model, ["AlbumObject"], depth: 0)
            .Select(t => t.Name)
            .ShouldBe(["AlbumObject"]);
        ApiLookup
            .TypeClosure(model, ["AlbumObject"], depth: 1)
            .Select(t => t.Name)
            .ShouldBe(["AlbumBase", "ArtistObject", "PagingSimplifiedTrackObject", "AlbumObject"]);

        ClientModel model2 = ModelOf("spotify");
        ApiOperation operation = ApiLookup
            .FindOperation(model2, "GET /albums/{id}")
            .Operation.ShouldNotBeNull();

        List<TypeDeclaration> closure = ApiLookup.TypeClosure(model2, operation.ReferencedTypes);

        closure
            .Select(t => t.Name)
            .ShouldBe([
                "CopyrightObject",
                "ExternalIdObject",
                "ExternalUrlObject",
                "ImageObject",
                "AlbumRestrictionObject",
                "AlbumBase",
                "FollowersObject",
                "ArtistObject",
                "PagingObject",
                "SimplifiedArtistObject",
                "LinkedTrackObject",
                "TrackRestrictionObject",
                "SimplifiedTrackObject",
                "PagingSimplifiedTrackObject",
                "AlbumObject",
                "ErrorObject",
                "UnauthorizedError",
                "ForbiddenError",
                "TooManyRequestsError",
            ]);

        closure
            .SelectMany(
                (type, index) =>
                    type
                        .DependsOn.Where(dependency =>
                            dependency != type.Name
                            && closure.FindIndex(t => t.Name == dependency) >= index
                        )
                        .Select(dependency =>
                            $"{type.Name} is printed before its dependency {dependency}"
                        )
            )
            .ShouldBeEmpty();
    }
}
