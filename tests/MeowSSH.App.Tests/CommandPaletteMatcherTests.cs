using MeowSSH.App.ViewModels;
using MeowSSH.Core.Models;
using Xunit;

namespace MeowSSH.App.Tests;

public sealed class CommandPaletteMatcherTests
{
    [Fact]
    public void Filter_PrefersExactAndPrefixTitleMatches()
    {
        var items = new[]
        {
            Item("打开设置", "settings preferences"),
            Item("设置", "appearance"),
            Item("连接设置服务器", "host"),
        };

        var results = CommandPaletteMatcher.Filter(items, "设置");

        Assert.Equal("设置", results[0].Title);
        Assert.Equal("打开设置", results[1].Title);
    }

    [Fact]
    public void Filter_MatchesChineseTitleAndProfileHost()
    {
        var profile = new ConnectionProfile
        {
            Name = "生产数据库",
            Host = "db-prod.internal",
            Username = "deploy",
        };
        var item = new CommandPaletteItem(
            CommandPaletteAction.ConnectProfile,
            "连接：生产数据库",
            "会话",
            "deploy@db-prod.internal",
            Profile: profile);

        Assert.Single(CommandPaletteMatcher.Filter(new[] { item }, "生产"));
        Assert.Single(CommandPaletteMatcher.Filter(new[] { item }, "db-prod"));
        Assert.Single(CommandPaletteMatcher.Filter(new[] { item }, "deploy internal"));
    }

    [Fact]
    public void Filter_RequiresEveryTermAndHonorsLimit()
    {
        var items = Enumerable.Range(0, 10)
            .Select(index => Item($"连接主机 {index}", index % 2 == 0 ? "生产" : "测试"))
            .ToArray();

        var results = CommandPaletteMatcher.Filter(items, "连接 生产", limit: 3);

        Assert.Equal(3, results.Count);
        Assert.All(results, result => Assert.Contains("生产", result.SearchText));
    }

    [Fact]
    public void Filter_EmptyQueryPreservesCuratedOrder()
    {
        var items = new[] { Item("第一项", null), Item("第二项", null) };

        var results = CommandPaletteMatcher.Filter(items, string.Empty);

        Assert.Equal(items, results);
    }

    private static CommandPaletteItem Item(string title, string? keywords) =>
        new(CommandPaletteAction.NewProfile, title, "操作", Keywords: keywords);
}
