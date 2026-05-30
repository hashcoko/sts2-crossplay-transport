using System;
using System.IO;
using System.Xml.Linq;
using Xunit;

namespace Sts2Crossplay.Tests;

public sealed class EchoTestProjectTests
{
    [Fact]
    public void EchoTestCopiesBundledSts2SteamworksRuntime()
    {
        var project = XDocument.Load(Path.Combine(FindRepoRoot(), "src", "EchoTest.csproj"));
        var projectText = project.ToString(SaveOptions.DisableFormatting);

        Assert.Contains("$(Sts2DataDir)/Steamworks.NET.dll", projectText);
        Assert.Contains("$(Sts2DataDir)/libsteam_api.dylib", projectText);
        Assert.Contains("<Link>Steamworks.NET.dll</Link>", projectText);
        Assert.Contains("<Link>libsteam_api.dylib</Link>", projectText);
        Assert.Contains("<CopyToOutputDirectory>PreserveNewest</CopyToOutputDirectory>", projectText);
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "src", "EchoTest.csproj")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate repository root.");
    }
}
