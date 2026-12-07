namespace Urar.Domain.Library;

public class ScanLocation
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Path { get; set; } = string.Empty;
    public bool IncludeSubfolders { get; set; } = true;
    public bool IsEnabled { get; set; } = true;
}
