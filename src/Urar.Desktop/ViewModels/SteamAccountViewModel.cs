using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Urar.Application.Steam;
using Urar.Desktop.Services;

namespace Urar.Desktop.ViewModels;

/// <summary>The optional Steam connection in Settings: sign in and save the personal key. Used for achievements only.</summary>
public sealed partial class SteamAccountViewModel : ViewModelBase
{
    private readonly ISteamAccountStore _store;
    private readonly ISteamLogin _login;
    private readonly IShell _shell;
    private readonly SteamAchievementService _achievements;
    private CancellationTokenSource? _cancel;

    public SteamAccountViewModel(ISteamAccountStore store, ISteamLogin login, IShell shell, SteamAchievementService achievements)
    {
        _achievements = achievements;
        _store = store;
        _login = login;
        _shell = shell;
        var data = store.Load();
        _steamId = data.SteamId ?? string.Empty;
        _apiKey = data.ApiKey ?? string.Empty;
        _status = Describe(data);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedIn), nameof(SignedInText))]
    private string _steamId;

    [ObservableProperty]
    private string _apiKey;

    [ObservableProperty]
    private string _status;

    [ObservableProperty]
    private bool _isError;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    [NotifyCanExecuteChangedFor(nameof(SignInCommand), nameof(SaveKeyCommand), nameof(DisconnectCommand))]
    private bool _isBusy;

    public bool IsNotBusy => !IsBusy;
    public bool IsSignedIn => !string.IsNullOrWhiteSpace(SteamId);
    public string SignedInText => IsSignedIn ? $"Signed in as Steam ID {SteamId}" : "Not signed in";

    private static string Describe(SteamAccountData data) => data switch
    {
        { IsConnected: true } => "Connected. Used for achievements, and to keep games you own out of Discover.",
        { SteamId.Length: > 0 } => "Signed in. Add your Steam Web API key to finish.",
        _ => "Not connected. Steam stays optional: nothing here is needed to use URAR.",
    };

    [RelayCommand]
    private void Dismiss()
    {
        Status = string.Empty;
        IsError = false;
    }

    [RelayCommand]
    private void OpenKeyPage() => _shell.OpenUrl("https://steamcommunity.com/dev/apikey");

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private async Task SignInAsync()
    {
        IsBusy = true;
        IsError = false;
        Status = "Waiting for you to sign in on Steam in your browser…";
        _cancel = new CancellationTokenSource();
        try
        {
            var id = await _login.SignInAsync(_shell.OpenUrl, _cancel.Token);
            SteamId = id;
            _achievements.Forget();
            _store.Save(new SteamAccountData(id, string.IsNullOrWhiteSpace(ApiKey) ? null : ApiKey.Trim()));
            Status = Describe(_store.Load());
        }
        catch (SteamApiException ex)
        {
            IsError = true;
            Status = ex.Message;
        }
        catch (OperationCanceledException)
        {
            Status = "Sign-in cancelled.";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void SaveKey()
    {
        _store.Save(new SteamAccountData(string.IsNullOrWhiteSpace(SteamId) ? null : SteamId, string.IsNullOrWhiteSpace(ApiKey) ? null : ApiKey.Trim()));
        IsError = false;
        Status = Describe(_store.Load());
    }

    [RelayCommand(CanExecute = nameof(IsNotBusy))]
    private void Disconnect()
    {
        _store.Save(new SteamAccountData());
        _achievements.Forget();
        SteamId = string.Empty;
        ApiKey = string.Empty;
        IsError = false;
        Status = "Disconnected.";
    }
}
