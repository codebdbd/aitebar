namespace AiteBar.Tests;

public sealed class SettingsListTextFormatTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IptvRoundTripPreservesMultilineEscapingAndColumns(bool markdown)
    {
        string[] values = ["Канал | ТВ", "https://example.org/playlist.m3u", "Url", "True"];
        string exported = SettingsListTextFormat.Write(SettingsListKind.Iptv, [values], markdown);
        var row = Assert.Single(SettingsListTextFormat.Read(SettingsListKind.Iptv, exported));
        Assert.Equal(values, row.Values);
        Assert.Equal(markdown ? 3 : 2, row.Line);
    }

    [Fact]
    public void ReadsWindowsPathsWithoutReinterpretingBackslashes()
    {
        var row = Assert.Single(SettingsListTextFormat.Read(SettingsListKind.Iptv,
            "Name\tURL or path\tType\nLocal\tC:\\test\\news.m3u\tLocalFile"));
        Assert.Equal(@"C:\test\news.m3u", row.Values[1]);
    }

    [Theory]
    [InlineData("Заголовок,Ссылка\n", 2)]
    [InlineData("", 1)]
    public void ReadsIptvTitleAndUrlSeparatedByComma(string header, int expectedFirstLine)
    {
        var rows = SettingsListTextFormat.Read(SettingsListKind.Iptv,
            header + "Тестовая подборка,https://example.org/playlist.m3u?items=1,2\nДругой источник,https://example.org/watch");

        Assert.Equal(2, rows.Count);
        Assert.Equal(expectedFirstLine, rows[0].Line);
        Assert.Equal("Тестовая подборка", rows[0].Values[0]);
        Assert.Equal("https://example.org/playlist.m3u?items=1,2", rows[0].Values[1]);
        Assert.Equal("https://example.org/watch", rows[1].Values[1]);
    }

    [Fact]
    public void CloningSettingsPreservesAiOrder()
    {
        var settings = new AppSettings
        {
            AiConnectionDisplayOrder = ["second", "first"]
        };
        AppSettings clone = AppSettingsService.CloneAppSettings(settings);
        Assert.Equal(["second", "first"], clone.AiConnectionDisplayOrder);
    }
}
