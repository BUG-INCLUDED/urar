namespace Urar.Desktop.Services;

public interface IShell
{
    void OpenFolder(string path);
    void OpenUrl(string url);
}
