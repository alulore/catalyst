using Shouldly;

namespace Catalyst.Tests.Services;

public class TypeScriptNamingTests
{
    [Fact]
    public void SanitizeIdentifier()
    {
        Cases.Each(
            (string input, string expected) =>
            {
                TypeScriptNaming.SanitizeIdentifier(input).ShouldBe(expected);
            },
            [
                ("userId", "userId"),
                ("user-id", "user_id"),
                ("123abc", "_123abc"),
                ("class", "\"class\""),
                ("interface", "\"interface\""),
                ("with space", "with_space"),
                ("", "_"),
                ("_", "param"),
            ]
        );

        Cases.Each(
            (string input, string expected) =>
            {
                TypeScriptNaming.SanitizeIdentifier(input, asParameter: true).ShouldBe(expected);
            },
            [("class", "_class"), ("1st", "_1st"), ("a-b", "a_b")]
        );
    }

    [Fact]
    public void ToPascalCase_HandlesCases() =>
        Cases.Each(
            (string input, string expected) =>
            {
                TypeScriptNaming.ToPascalCase(input).ShouldBe(expected);
            },
            [
                ("getUser", "GetUser"),
                ("user-permissions-list", "UserPermissionsList"),
                ("", "Unknown"),
                ("API", "Api"),
                ("getHTTPStatus", "GetHttpStatus"),
                ("getAUser", "GetAUser"),
                ("catalog.items.list", "CatalogItemsList"),
            ]
        );

    [Fact]
    public void QuoteKey_QuotesOnlyWhatIsNotAnIdentifier() =>
        Cases.Each(
            (string key, string expected) =>
            {
                TypeScriptNaming.QuoteKey(key).ShouldBe(expected);
            },
            [
                ("name", "name"),
                ("page-size", "\"page-size\""),
                ("@odata.type", "\"@odata.type\""),
                ("1st", "\"1st\""),
                ("class", "class"),
                ("say \"hi\"", "\"say \\\"hi\\\"\""),
            ]
        );

    [Fact]
    public void BuildComponentNames()
    {
        Cases.Each(
            (string key, string expected) =>
            {
                Dictionary<string, string> names = TypeScriptNaming.BuildComponentNames([key]);

                names[key].ShouldBe(expected);
            },
            [
                ("Pet", "Pet"),
                ("Item.Dto", "Item_Dto"),
                ("Links-Self", "Links_Self"),
                ("A..B", "A_B"),
                ("Foo[]", "Foo"),
                ("1Thing", "_1Thing"),
                ("class", "_class"),
                ("Record", "Record_2"),
                ("string", "string_2"),
                ("***", "Schema"),
            ]
        );

        Dictionary<string, string> names2 = TypeScriptNaming.BuildComponentNames([
            "Item.Dto",
            "Item_Dto",
            "Item-Dto",
        ]);

        names2["Item_Dto"].ShouldBe("Item_Dto");
        names2["Item.Dto"].ShouldBe("Item_Dto_2");
        names2["Item-Dto"].ShouldBe("Item_Dto_3");
        names2.Values.Distinct().Count().ShouldBe(3);

        Dictionary<string, string> names3 = TypeScriptNaming.BuildComponentNames(
            ["ApiResult", "Get", "PetClient"],
            reserved: ["PetClient"]
        );

        names3["ApiResult"].ShouldBe("ApiResult_2");
        names3["Get"].ShouldBe("Get_2");
        names3["PetClient"].ShouldBe("PetClient_2");
    }

    [Fact]
    public void StripHttpVerbPrefix_ReturnsACamelCaseName_AndOnlyStripsAtAWordBoundary() =>
        Cases.Each(
            (string name, string verb, bool pathDerived, string expected) =>
            {
                TypeScriptNaming.StripHttpVerbPrefix(name, verb, pathDerived).ShouldBe(expected);
            },
            [
                ("GetUser", "get", false, "user"),
                ("PostcodeLookup", "post", false, "postcodeLookup"),
                ("Getaway", "get", false, "getaway"),
                ("getMedia", "get", true, "media"),
                ("getlowercase", "get", true, "lowercase"),
                ("get1abc", "get", true, "get1abc"),
                ("Get", "get", false, "get"),
                ("ListItems", "get", false, "listItems"),
                ("FindPetsByStatus", "get", false, "findPetsByStatus"),
                ("UpdatePet", "put", false, "updatePet"),
                ("BatchGetItems", "post", false, "batchGetItems"),
            ]
        );

    [Fact]
    public void IsReservedTypeName_IsTrueForAGeneratedTypeNameOrAKeyword() =>
        Cases.Each(
            (string name, bool expected) =>
            {
                TypeScriptNaming.IsReservedTypeName(name).ShouldBe(expected);
            },
            [("ApiResult", true), ("class", true), ("Pet", false)]
        );
}
