using Urar.Data;

namespace Urar.Tests;

public class GameFolderDetectorTests
{
    [Fact]
    public void Finds_a_game_folder_and_cleans_its_name()
    {
        using var dir = new TempDir();
        var exe = dir.Exe(@"AshenRoad\ashen.exe");

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: false));

        Assert.Equal("Ashen Road", found.Name);
        Assert.Equal(exe, found.Executable);
    }

    [Fact]
    public void Ignores_installers_and_uninstallers()
    {
        using var dir = new TempDir();
        dir.Exe(@"Game\setup.exe", 5000);
        var real = dir.Exe(@"Game\game.exe", 10);
        dir.Exe(@"OnlyUninstall\unins000.exe");

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: false));

        Assert.Equal(real, found.Executable);
    }

    [Fact]
    public void Prefers_the_executable_named_like_the_folder_over_a_bigger_one()
    {
        using var dir = new TempDir();
        var match = dir.Exe(@"Iron Tide\IronTide.exe", 10);
        dir.Exe(@"Iron Tide\other.exe", 500);

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: false));

        Assert.Equal(match, found.Executable);
    }

    [Fact]
    public void Looks_inside_usual_binaries_folders()
    {
        using var dir = new TempDir();
        var exe = dir.Exe(@"Big Game\bin\biggame.exe");

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: false));

        Assert.Equal(exe, found.Executable);
    }

    [Fact]
    public void Container_folders_are_searched_only_when_subfolders_are_included()
    {
        using var dir = new TempDir();
        dir.Exe(@"Publisher\Cool Game\cool.exe");

        Assert.Empty(GameFolderDetector.Detect(dir.Path, includeSubfolders: false));

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: true));
        Assert.Equal("Cool Game", found.Name);
    }

    [Fact]
    public void Finds_Unreal_style_executables_two_folders_deep()
    {
        using var dir = new TempDir();
        var exe = dir.Exe(@"Ghost Game\Binaries\Win64\ghost-Win64-Shipping.exe");

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: true));

        Assert.Equal("Ghost Game", found.Name);
        Assert.Equal(exe, found.Executable);
    }

    [Fact]
    public void Finds_Xbox_style_games_whose_executable_sits_in_Content()
    {
        using var dir = new TempDir();
        var exe = dir.Exe(@"Inscryption\Content\Inscryption.exe");

        var found = Assert.Single(GameFolderDetector.Detect(dir.Path, includeSubfolders: true));

        Assert.Equal("Inscryption", found.Name);
        Assert.Equal(exe, found.Executable);
    }

    [Fact]
    public void Support_folders_are_never_games_even_inside_containers()
    {
        using var dir = new TempDir();
        dir.Exe(@"Some Container\Redist\tool.exe");
        dir.Exe(@"Some Container\Windows\helper.exe");

        Assert.Empty(GameFolderDetector.Detect(dir.Path, includeSubfolders: true));
    }

    [Theory]
    [InlineData("AshenRoad", "Ashen Road")]
    [InlineData("Red_Dust", "Red Dust")]
    [InlineData("half.life", "half life")]
    [InlineData("Moss and Stone", "Moss and Stone")]
    public void CleanName_makes_folder_names_readable(string folder, string expected) =>
        Assert.Equal(expected, GameFolderDetector.CleanName(folder));
}
