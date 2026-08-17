using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;
using Xunit;

namespace MeowSSH.App.Tests;

public sealed class TerminalTabSearchTests
{
    [Fact]
    public void SearchCommands_FindNavigateWrapAndClose()
    {
        var tab = CreateTab();
        tab.Buffer.Write("\r\ncat one\r\nCAT two\r\ncat three");
        tab.SearchQuery = "cat";

        tab.OpenSearchCommand.Execute(null);

        Assert.True(tab.IsSearchOpen);
        Assert.Equal(3, tab.SearchMatches.Count);
        Assert.Equal(0, tab.ActiveSearchIndex);
        Assert.Equal("1 / 3", tab.SearchSummary);

        tab.NextSearchMatchCommand.Execute(null);
        Assert.Equal(1, tab.ActiveSearchIndex);

        tab.PreviousSearchMatchCommand.Execute(null);
        Assert.Equal(0, tab.ActiveSearchIndex);

        tab.PreviousSearchMatchCommand.Execute(null);
        Assert.Equal(2, tab.ActiveSearchIndex);

        tab.CloseSearchCommand.Execute(null);
        Assert.False(tab.IsSearchOpen);
        Assert.Empty(tab.SearchMatches);
        Assert.Null(tab.ActiveSearchMatch);
    }

    [Fact]
    public void CaseSensitiveSearchAndNewOutputRefreshOnNavigation()
    {
        var tab = CreateTab();
        tab.Buffer.Write("\r\ncat\r\nCAT");
        tab.SearchQuery = "cat";
        tab.SearchCaseSensitive = true;
        tab.OpenSearchCommand.Execute(null);

        Assert.Single(tab.SearchMatches);

        tab.Buffer.Write("\r\ncat again");
        tab.NextSearchMatchCommand.Execute(null);

        Assert.Equal(2, tab.SearchMatches.Count);
        Assert.Equal(1, tab.ActiveSearchIndex);
        Assert.Equal("2 / 2", tab.SearchSummary);
    }

    private static TerminalTabViewModel CreateTab() => new(
        new ConnectionProfile
        {
            Name = "search-test",
            Host = "example.invalid",
            Username = "meow",
        },
        scrollbackLines: 1_000);
}
