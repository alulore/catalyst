using System.Text.Json;
using Catalyst.Common.Configuration;
using Shouldly;

namespace Catalyst.Tests.Services;

public class ConfigLoaderTests
{
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private static string WriteConfig(string directory, string fileName, CatalystConfig config)
    {
        Directory.CreateDirectory(directory);
        string path = Path.Combine(directory, fileName);
        File.WriteAllText(path, JsonSerializer.Serialize(config, IndentedJson));
        return path;
    }

    [Fact]
    public void Load()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        Directory.CreateDirectory(dir);

        try
        {
            ConfigLoader.Load(dir).ShouldBeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        WriteConfig(
            dir2,
            "catalyst.config.json",
            new CatalystConfig
            {
                Gen = new GenConfig
                {
                    OpenApi = new OpenApiGenConfig { SkipPaths = ["/api/auth/", "/internal/"] },
                },
            }
        );

        try
        {
            CatalystConfig? loaded = ConfigLoader.Load(dir2);

            loaded.ShouldNotBeNull();
            loaded.Gen.OpenApi.SkipPaths.ShouldBe(["/api/auth/", "/internal/"]);
        }
        finally
        {
            Directory.Delete(dir2, recursive: true);
        }

        CatalystConfig? loaded2 = ConfigLoader.Load(
            Path.Combine(AppContext.BaseDirectory, "Fixtures")
        );

        loaded2.ShouldNotBeNull().Gen.OpenApi.SkipPaths.ShouldBe(["/api/auth/", "/internal/"]);
    }

    [Fact]
    public void Load_FindsHiddenAndParentConfigs()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        WriteConfig(
            dir,
            ".catalyst.config.json",
            new CatalystConfig
            {
                Gen = new GenConfig { OpenApi = new OpenApiGenConfig { SkipPaths = ["/x/"] } },
            }
        );

        try
        {
            CatalystConfig? loaded = ConfigLoader.Load(dir);

            loaded.ShouldNotBeNull();
            loaded.ShouldNotBeNull().Gen.OpenApi.SkipPaths.ShouldContain("/x/");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string parent = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        string child = Path.Combine(parent, "sub", "deep");
        WriteConfig(
            parent,
            "catalyst.config.json",
            new CatalystConfig
            {
                Gen = new GenConfig
                {
                    OpenApi = new OpenApiGenConfig { SkipPaths = ["/parent-only/"] },
                },
            }
        );

        try
        {
            CatalystConfig? loaded2 = ConfigLoader.Load(child);

            loaded2.ShouldNotBeNull();
            loaded2.ShouldNotBeNull().Gen.OpenApi.SkipPaths.ShouldContain("/parent-only/");
        }
        finally
        {
            Directory.Delete(parent, recursive: true);
        }
    }

    [Fact]
    public void Load_ReadsClientDefinitions()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        WriteConfig(
            dir,
            "catalyst.config.json",
            new CatalystConfig
            {
                Gen = new GenConfig
                {
                    OpenApi = new OpenApiGenConfig
                    {
                        SkipPaths = ["/project/"],
                        Clients =
                        [
                            new OpenApiClientConfig
                            {
                                Name = "CommunicationApi",
                                Source = "https://localhost:7036/openapi/v1.json",
                                Output = "src/external-apis",
                                Insecure = true,
                                SkipPaths = ["/client/"],
                            },
                        ],
                    },
                },
            }
        );

        try
        {
            CatalystConfig? loaded = ConfigLoader.Load(dir);

            loaded.ShouldNotBeNull();
            OpenApiClientConfig client = loaded
                .ShouldNotBeNull()
                .Gen.OpenApi.Clients.ShouldHaveSingleItem();
            client.Name.ShouldBe("CommunicationApi");
            client.Source.ShouldBe("https://localhost:7036/openapi/v1.json");
            client.Output.ShouldBe("src/external-apis");
            client.Insecure.ShouldBeTrue();
            client.SkipPaths.ShouldBe(["/client/"]);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void LoadDetailed()
    {
        string dir = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        string path = WriteConfig(dir, "catalyst.config.json", new CatalystConfig());

        try
        {
            ConfigLoadResult result = ConfigLoader.LoadDetailed(dir);

            result.Config.ShouldNotBeNull();
            result.Path.ShouldBe(path);
            result.Error.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }

        string dir2 = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        Directory.CreateDirectory(dir2);

        try
        {
            ConfigLoadResult result2 = ConfigLoader.LoadDetailed(dir2);

            result2.Config.ShouldBeNull();
            result2.Path.ShouldBeNull();
            result2.Error.ShouldBeNull();
        }
        finally
        {
            Directory.Delete(dir2, recursive: true);
        }

        string dir3 = Path.Combine(
            Path.GetTempPath(),
            "catalyst-config-tests",
            Guid.NewGuid().ToString()
        );
        Directory.CreateDirectory(dir3);
        string path2 = Path.Combine(dir3, "catalyst.config.json");
        File.WriteAllText(path2, "{ not json");

        try
        {
            ConfigLoadResult result3 = ConfigLoader.LoadDetailed(dir3);

            result3.Config.ShouldBeNull();
            result3.Path.ShouldBe(path2);
            result3.Error.ShouldNotBeNull();
        }
        finally
        {
            Directory.Delete(dir3, recursive: true);
        }
    }
}
