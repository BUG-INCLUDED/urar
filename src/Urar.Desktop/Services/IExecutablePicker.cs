namespace Urar.Desktop.Services;

public interface IExecutablePicker
{
    /// <summary>Lets the user pick the program that starts a game. Returns null when they cancel.</summary>
    Task<string?> PickAsync(string? startFolder);
}
