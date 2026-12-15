using System.Text.RegularExpressions;

namespace Urar.Tests;

/// <summary>Keeps the look consistent: five font sizes, two weights, and spacing on a 4 and 8 point grid.</summary>
public sealed partial class TypeScaleTests
{
    private static readonly HashSet<double> Spacing = [0, 4, 8, 12, 16, 20, 24, 32, 40, 48, 64, 88];

    private static IEnumerable<string> Screens()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(System.IO.Path.Combine(dir.FullName, "Urar.slnx")))
        {
            dir = dir.Parent;
        }

        // Not running from a checkout (for example a packaged test run): nothing to check.
        return dir is null ? [] : Directory.EnumerateFiles(System.IO.Path.Combine(dir.FullName, "src"), "*.axaml", SearchOption.AllDirectories);
    }

    [GeneratedRegex(@"FontSize=""([^""]*)""|<Setter Property=""FontSize"" Value=""([^""]*)""")]
    private static partial Regex FontSizes();

    [GeneratedRegex(@"FontWeight=""([^""]*)""|<Setter Property=""FontWeight"" Value=""([^""]*)""")]
    private static partial Regex FontWeights();

    [GeneratedRegex(@"(?:\b(?:Margin|Padding|Spacing|RowSpacing|ColumnSpacing)=""|<Setter Property=""(?:Margin|Padding|Spacing)"" Value="")([0-9.,\s]+)""")]
    private static partial Regex Spaces();

    [Fact]
    public void Font_sizes_come_from_the_scale()
    {
        var bad = Screens()
            .SelectMany(f => FontSizes().Matches(File.ReadAllText(f)).Select(m => (f, v: m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)))
            .Where(x => !x.v.StartsWith("{DynamicResource FontSize", StringComparison.Ordinal))
            .Select(x => $"{System.IO.Path.GetFileName(x.f)}: FontSize {x.v}")
            .ToList();

        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void Only_normal_and_bold_weights_are_used()
    {
        var bad = Screens()
            .SelectMany(f => FontWeights().Matches(File.ReadAllText(f)).Select(m => (f, v: m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value)))
            .Where(x => x.v is not ("Normal" or "Bold"))
            .Select(x => $"{System.IO.Path.GetFileName(x.f)}: FontWeight {x.v}")
            .ToList();

        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }

    [Fact]
    public void Spacing_sits_on_the_grid()
    {
        var bad = Screens()
            .SelectMany(f => Spaces().Matches(File.ReadAllText(f)).Select(m => (f, v: m.Groups[1].Value)))
            .SelectMany(x => x.v.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(n => (x.f, n)))
            .Where(x => !Spacing.Contains(double.Parse(x.n, System.Globalization.CultureInfo.InvariantCulture)))
            .Select(x => $"{System.IO.Path.GetFileName(x.f)}: spacing {x.n}")
            .ToList();

        Assert.True(bad.Count == 0, string.Join("\n", bad));
    }
}
