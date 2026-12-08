namespace Urar.Desktop.Services;

public interface IDialogService
{
    /// <summary>Asks a yes or no question. Returns true when the user confirms.</summary>
    Task<bool> ConfirmAsync(string title, string message, string confirmText);
}
