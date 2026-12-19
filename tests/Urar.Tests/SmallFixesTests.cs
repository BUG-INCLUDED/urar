using Urar.Application;
using Urar.Data;

namespace Urar.Tests;

public sealed class SmallFixesTests
{
    [Fact]
    public async Task Only_the_last_of_a_quick_burst_of_calls_goes_through()
    {
        var debouncer = new Debouncer(TimeSpan.FromMilliseconds(80));

        var first = debouncer.WaitAsync();
        var second = debouncer.WaitAsync();
        var third = debouncer.WaitAsync();

        Assert.False(await first);
        Assert.False(await second);
        Assert.True(await third);
    }

    [Fact]
    public async Task A_cancelled_call_does_not_go_through()
    {
        var debouncer = new Debouncer(TimeSpan.FromMilliseconds(80));

        var pending = debouncer.WaitAsync();
        debouncer.Cancel();

        Assert.False(await pending);
    }

    [Theory]
    [InlineData("0.1.0-alpha.1+b83ddc0", "0.1.0-alpha.1")]
    [InlineData("0.1.0-alpha.1", "0.1.0-alpha.1")]
    [InlineData("1.2.3+abc", "1.2.3")]
    public void The_version_keeps_its_pre_release_label_and_drops_the_commit(string informational, string expected)
    {
        Assert.Equal(expected, AppInfo.Clean(informational, new Version(0, 0, 0)));
    }

    [Fact]
    public void The_version_falls_back_to_the_assembly_version_when_there_is_no_label()
    {
        Assert.Equal("2.4.6", AppInfo.Clean(null, new Version(2, 4, 6, 0)));
        Assert.Equal("0.0.0", AppInfo.Clean("", null));
    }

    [Fact]
    public void The_running_version_is_never_empty()
    {
        Assert.False(string.IsNullOrWhiteSpace(AppInfo.Version));
    }
}
