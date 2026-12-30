using System.IO;
using System.Text;
using JjokPin.Core;
using Xunit;

public class ReleaseTests
{
    static Release Read(string json) => Release.Parse(new MemoryStream(Encoding.UTF8.GetBytes(json)));

    [Theory]
    [InlineData("v1.2.1", "1.2.0", true)]
    [InlineData("v1.10.0", "1.9.9", true)]
    [InlineData("v2.0.0", "1.99.99", true)]
    [InlineData("v1.2.0", "1.2.0", false)]
    [InlineData("v1.1.0", "1.2.0", false)]
    [InlineData("v1.2.0", "1.2.0-rc.1", true)]
    [InlineData("v1.2.0-rc.1", "1.2.0", false)]
    [InlineData("nonsense", "1.2.0", false)]
    public void Newer(string there, string here, bool newer) => Assert.Equal(newer, Release.Newer(there, here));

    [Fact]
    public void Parse_readsTheTag_andBuildsTheAddressItself()
    {
        var r = Read("{\"url\":\"x\",\"html_url\":\"https://example.com/\",\"tag_name\":\"v1.3.0\",\"assets\":[{\"id\":1}]}");
        Assert.Equal("1.3.0", r.Version);
        Assert.Equal("https://github.com/l4lib/jjokpin/releases/tag/v1.3.0", r.Page);
        Assert.Equal("https://github.com/l4lib/jjokpin/blob/v1.3.0/CHANGELOG.md", r.Changes);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html></html>")]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{\"tag_name\":null}")]
    [InlineData("{\"tag_name\":\"v1.3.0/../../../evil\"}")]
    [InlineData("{\"tag_name\":\"v1.3.0\\n\"}")]
    [InlineData("{\"tag_name\":\"v99999999999.0.0\"}")]
    [InlineData("{\"tag_name\":\"v1.3")]
    [InlineData("{\"tag_name\":\"v９.0.0\"}")]
    [InlineData("{\"tag_name\":\"v1.3.0\",],\"id\":1}")] // IndexOutOfRangeException
    [InlineData("\0\"tag_name\":\"v1.3.0\"}")] // XmlException
    public void Parse_refusesWhatItCannotRead(string json) => Assert.Null(Read(json));

    [Theory]
    [InlineData(407, "프록시")]
    [InlineData(403, "회사 네트워크")]
    [InlineData(500, "500")]
    public void Refused_saysWhoStoppedIt(int status, string word) => Assert.Contains(word, Release.Refused(status));

    [Fact]
    public void Status_text()
    {
        Assert.Equal("쪽핀 1.2.0 · 메모 5개", Release.Status("1.2.0", 5, 0, false));
        Assert.Equal("쪽핀 1.2.0 · 메모 5개 (숨김 2)", Release.Status("1.2.0", 5, 2, false));
        Assert.Equal("쪽핀 · 잠김", Release.Status("1.2.0", 5, 2, true));
        Assert.Equal(63, Release.Status(new string('9', 80), 5, 2, false).Length);
    }
}
