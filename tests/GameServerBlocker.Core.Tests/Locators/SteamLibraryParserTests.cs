using GameServerBlocker.Infrastructure.Locators;
using Xunit;

namespace GameServerBlocker.Core.Tests.Locators;

public class SteamLibraryParserTests
{
    [Fact]
    public void ParseLibraryPaths_ModernFormat_ExtractsAllPaths()
    {
        var vdf = """
        "libraryfolders"
        {
            "0"
            {
                "path" "C:\\Program Files (x86)\\Steam"
                "label" ""
                "contentid" "12345"
            }
            "1"
            {
                "path" "D:\\SteamLibrary"
                "label" "Fast SSD"
            }
            "2"
            {
                "path" "E:\\Games\\Steam"
                "label" ""
            }
        }
        """;

        var paths = SteamLibraryParser.ParseLibraryPaths(vdf);

        Assert.Equal(3, paths.Count);
        Assert.Contains(@"C:\Program Files (x86)\Steam", paths);
        Assert.Contains(@"D:\SteamLibrary", paths);
        Assert.Contains(@"E:\Games\Steam", paths);
    }

    [Fact]
    public void ParseLibraryPaths_OldFormat_ExtractsPaths()
    {
        var vdf = """
        "LibraryFolders"
        {
            "TimeNextStatsReport" "12345678"
            "ContentStatsID" "-123456"
            "1" "D:\\SteamLibrary"
            "2" "F:\\Games\\SteamLibrary"
        }
        """;

        var paths = SteamLibraryParser.ParseLibraryPaths(vdf);

        Assert.Equal(2, paths.Count);
        Assert.Contains(@"D:\SteamLibrary", paths);
        Assert.Contains(@"F:\Games\SteamLibrary", paths);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("just random junk")]
    [InlineData("\"key\" \"value\"")]
    public void ParseLibraryPaths_InvalidOrEmpty_ReturnsEmptyList(string? vdf)
    {
        var paths = SteamLibraryParser.ParseLibraryPaths(vdf!);
        Assert.Empty(paths);
    }

    [Fact]
    public void ParseLibraryPaths_DuplicatePaths_ReturnsDistinctList()
    {
        var vdf = """
        "libraryfolders"
        {
            "0" { "path" "D:\\SteamLibrary" }
            "1" { "path" "D:\\SteamLibrary" }
        }
        """;

        var paths = SteamLibraryParser.ParseLibraryPaths(vdf);
        Assert.Single(paths);
    }

    [Theory]
    [InlineData("c:/program files (x86)/steam")]
    [InlineData("c:\\program files (x86)\\steam")]
    public void SanitizePath_ValveRegistryLowercase_MapsToCanonicalProgramFilesX86(string input)
    {
        var expected = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            "Steam");

        var result = SteamAppScanner.SanitizePath(input);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void SanitizePath_OtherDrives_EnsuresUppercaseDriveAndBackslashes()
    {
        var input = "d:/steamlibrary";
        var result = SteamAppScanner.SanitizePath(input);

        Assert.Equal(@"D:\steamlibrary", result);
    }
}
