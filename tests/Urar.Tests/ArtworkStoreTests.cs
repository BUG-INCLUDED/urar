using Urar.Application.Artwork;
using Urar.Data;

namespace Urar.Tests;

public sealed class ArtworkStoreTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "urar-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, recursive: true);
        }
    }

    [Fact]
    public async Task Import_copies_the_file_into_a_folder_for_the_game()
    {
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "Picture.PNG");
        await File.WriteAllBytesAsync(source, [1, 2, 3]);
        var store = new ArtworkStore(Path.Combine(_root, "artwork"));
        var id = Guid.NewGuid();

        var copy = await store.ImportAsync(id, ArtworkKind.Cover, source);

        Assert.NotEqual(source, copy);
        Assert.Contains(id.ToString("N"), copy);
        Assert.EndsWith(".png", copy);
        Assert.Equal(new byte[] { 1, 2, 3 }, await File.ReadAllBytesAsync(copy));
    }

    [Fact]
    public async Task Importing_the_same_file_twice_gives_two_separate_copies()
    {
        Directory.CreateDirectory(_root);
        var source = Path.Combine(_root, "a.jpg");
        await File.WriteAllBytesAsync(source, [9]);
        var store = new ArtworkStore(Path.Combine(_root, "artwork"));
        var id = Guid.NewGuid();

        var first = await store.ImportAsync(id, ArtworkKind.Screenshot, source);
        var second = await store.ImportAsync(id, ArtworkKind.Screenshot, source);

        Assert.NotEqual(first, second);
    }
}
