using System.Linq;
using JjokPin.Core;
using Xunit;

public sealed class MarkdownTests
{
    // 꾸밈이 붙은 글자만 모아 "글자:꾸밈" 목록으로 본다(마크다운이 없는 첫 줄의 Title 은 뺀다)
    static string[] Look(string text) =>
        Markdown.Parse(text).Where(r => (r.Style & ~MdStyle.Title) != MdStyle.None || r.Heading > 0)
            .Select(r => text.Substring(r.Start, r.Length) + ":" + (r.Style & ~MdStyle.Title) + (r.Heading > 0 ? "/H" + r.Heading : "")).ToArray();

    [Fact]
    public void PlainText_hasNoRunsBesideTitle()
    {
        var runs = Markdown.Parse("제목\n그냥 글입니다. 2 * 3 = 6, snake_case_name, a_b");
        Assert.Single(runs);
        Assert.Equal(MdStyle.Title, runs[0].Style);
        Assert.Equal(2, runs[0].Length);
    }

    [Fact]
    public void FirstLine_isTheTitle_onlyWithoutMarkdown()
    {
        Assert.Equal(MdStyle.Title, Assert.Single(Markdown.Parse("장보기 목록\n본문")).Style);
        Assert.Empty(Markdown.Parse("\n본문"));
    }

    [Theory]
    [InlineData("# 큰 제목")]
    [InlineData("### 작은 제목 **굵게**")]
    [InlineData("오늘은 **굵게** 쓴다")]
    [InlineData("*기울임* ~~취소~~ `code`")]
    [InlineData("- 하나")]
    [InlineData("1. 첫째")]
    [InlineData("- [ ] 할 일")]
    [InlineData("- [x] 끝난 일")]
    [InlineData("> 인용")]
    [InlineData("```\n**코드**\n- [ ] 코드\n```\n- 목록")]
    public void FirstLine_looksExactlyLikeAnyOtherLine(string text)
    {
        var first = Markdown.Parse(text);
        var second = Markdown.Parse("\n" + text);
        Assert.NotEmpty(first);
        Assert.Equal(second.Select(r => (r.Start - 1, r.Length, r.Style, r.Heading)), first.Select(r => (r.Start, r.Length, r.Style, r.Heading)));
        for (var i = 0; i <= text.Length; i++)
        {
            var other = Markdown.CheckboxAt("\n" + text, i + 1);
            Assert.Equal(other < 0 ? -1 : other - 1, Markdown.CheckboxAt(text, i));
            bool clear, clear2; int start, start2, length, length2;
            Assert.Equal(Markdown.ContinueList("\n" + text, i + 1, out clear2, out start2, out length2), Markdown.ContinueList(text, i, out clear, out start, out length));
            Assert.Equal((clear2, clear2 ? start2 - 1 : 0, length2), (clear, start, length));
        }
    }

    [Theory]
    [InlineData("# 장보기", "장보기")]
    [InlineData("- [ ] 우유 사기", "우유 사기")]
    [InlineData("> - [x] 끝", "끝")]
    [InlineData("**회의** 준비 `v2`", "회의 준비 v2")]
    [InlineData("1. 서론", "1. 서론")]
    [InlineData("2 * 3 = 6", "2 * 3 = 6")]
    [InlineData("- [ ]", "- [ ]")]
    [InlineData("```", "```")]
    [InlineData("#해시태그", "#해시태그")]
    public void ListTitle_dropsTheMarkers(string line, string title)
    {
        Assert.Equal(title, Markdown.Plain(line));
        Assert.Equal(title, NoteList.Title("\r\n" + line + "\r\n본문"));
    }

    [Fact]
    public void Headings_levelOneToThree_dimTheMarkerAndBoldTheText()
    {
        Assert.Equal(new[] { "# :Marker/H1", "크게:Bold/H1", "## :Marker/H2", "중간:Bold/H2", "### :Marker/H3", "작게:Bold/H3" },
            Look("t\n# 크게\n## 중간\n### 작게"));
    }

    [Fact]
    public void Heading_needsSpaceAndText_andStopsAtLevelThree()
    {
        Assert.Empty(Look("t\n#해시태그\n#\n#### 넷\n####### 일곱"));
    }

    [Fact]
    public void BoldItalicStrike_keepMarkersVisibleButDim()
    {
        Assert.Equal(new[] { "**:Marker", "굵게:Bold", "**:Marker", "*:Marker", "기울임:Italic", "*:Marker", "~~:Marker", "취소:Strike", "~~:Marker", "_:Marker", "밑줄:Italic", "_:Marker" },
            Look("t\n**굵게** *기울임* ~~취소~~ _밑줄_"));
    }

    [Fact]
    public void BoldAndItalic_canNest()
    {
        var text = "t\n***둘 다***";
        var inner = Markdown.Parse(text).Single(r => text.Substring(r.Start, r.Length) == "둘 다");
        Assert.Equal(MdStyle.Bold | MdStyle.Italic, inner.Style);
    }

    [Fact]
    public void UnclosedOrSpacedMarkers_stayPlain()
    {
        Assert.Empty(Look("t\n**안 닫힘\n별 * 사이 공백 *\n~~ 공백 ~~\n_a_b_c"));
    }

    [Fact]
    public void InlineCode_isMonospaceAndHidesOtherMarkers()
    {
        Assert.Equal(new[] { "`:Code, Marker", "a **b** c:Code", "`:Code, Marker" }, Look("t\n`a **b** c`"));
    }

    [Fact]
    public void CodeFence_marksWholeBlockAsCode()
    {
        Assert.Equal(new[] { "```:Code, Marker", "**x**:Code", "```:Code, Marker" }, Look("t\n```\n**x**\n```\n평범"));
    }

    [Fact]
    public void Lists_dimTheBullet_andNumbers()
    {
        Assert.Equal(new[] { "- :Bold, Marker", "1. :Bold, Marker" },
            Look("t\n- 하나\n1. 첫째"));
    }

    [Fact]
    public void Checkbox_marksBox_andStrikesDoneText()
    {
        var text = "t\n- [ ] 할 일\n- [x] 끝난 일";
        Assert.Equal(new[] { "- :Bold, Marker", "[ ]:Bold, Box", "- :Bold, Marker", "[x]:Bold, Box", " 끝난 일:Done" }, Look(text));
    }

    [Fact]
    public void Quote_mutesTheLine()
    {
        Assert.Equal(new[] { "> :Marker, Quote", "인용:Quote" }, Look("t\n> 인용"));
    }

    [Fact]
    public void WindowsLineEndings_doNotBreakStyling()
    {
        var text = "t\r\n**a**\r\n- [x] b";
        Assert.Contains("a:Bold", Look(text));
        Assert.Contains("[x]:Bold, Box", Look(text));
    }

    [Fact]
    public void EmptyText_isFine()
    {
        Assert.Empty(Markdown.Parse(""));
    }

    [Fact]
    public void CheckboxAt_findsTheBoxOnlyInsideBrackets()
    {
        var text = "제목\n- [ ] a\n- [x] b\n[ ] 목록 아님\n본문 [ ]";
        var at = text.IndexOf("[ ] a");
        Assert.Equal(at, Markdown.CheckboxAt(text, at));
        Assert.Equal(at, Markdown.CheckboxAt(text, at + 2));
        Assert.Equal(-1, Markdown.CheckboxAt(text, at + 3));
        Assert.Equal(-1, Markdown.CheckboxAt(text, at - 1));
        Assert.Equal(-1, Markdown.CheckboxAt(text, text.IndexOf("[ ] 목록")));
        Assert.Equal(-1, Markdown.CheckboxAt(text, text.IndexOf("[ ]", text.IndexOf("본문"))));
        Assert.Equal(2, Markdown.CheckboxAt("- [ ] 첫 줄", 3));
    }

    [Fact]
    public void Toggle_flipsOnlyTheBox()
    {
        var text = "t\n- [ ] a [ ]\n- [X] b";
        var once = Markdown.Toggle(text, text.IndexOf("[ ] a"));
        Assert.Equal("t\n- [x] a [ ]\n- [X] b", once);
        Assert.Equal(text, Markdown.Toggle(once, once.IndexOf("[x] a")));
        Assert.Equal("t\n- [ ] a [ ]\n- [ ] b".Replace("[ ] a [ ]", "[ ] a [ ]"), Markdown.Toggle(text, text.IndexOf("[X]")));
    }

    static string Next(string text, out bool clear, out int start, out int length) => Markdown.ContinueList(text, text.Length, out clear, out start, out length);

    [Fact]
    public void ContinueList_repeatsBulletNumberAndCheckbox()
    {
        Assert.Equal("- ", Next("t\n- 하나", out _, out _, out _));
        Assert.Equal("  * ", Next("t\n  * 안쪽", out _, out _, out _));
        Assert.Equal("3. ", Next("t\n2. 둘", out _, out _, out _));
        Assert.Equal("- [ ] ", Next("t\n- [x] 끝", out _, out _, out _));
        Assert.Null(Next("t\n그냥 글", out _, out _, out _));
        Assert.Equal("- ", Next("- 첫 줄", out _, out _, out _));
    }

    [Fact]
    public void ContinueList_emptyItemEndsTheList()
    {
        var text = "t\n- 하나\n- ";
        var marker = Next(text, out var clear, out var start, out var length);
        Assert.True(clear);
        Assert.Equal("", marker);
        Assert.Equal("- ", text.Substring(start, length));
        Next("t\n- [ ] ", out clear, out _, out _);
        Assert.True(clear);
    }

    [Fact]
    public void ContinueList_onlyAtLineEnd()
    {
        var text = "t\n- 하나\n- 둘";
        Assert.Null(Markdown.ContinueList(text, text.IndexOf("하나"), out _, out _, out _));
    }

    [Fact]
    public void VeryLongLine_skipsInlineStyling_andStaysFast()
    {
        var text = "t\n" + "x " + string.Concat(Enumerable.Repeat("* _ ~~ ` ", 40000)); // 약 360KB 한 줄
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var runs = Markdown.Parse(text);
        watch.Stop();
        Assert.True(watch.ElapsedMilliseconds < 1000, "elapsed " + watch.ElapsedMilliseconds + " ms");
        Assert.Single(runs);
    }

    [Fact]
    public void InsideCodeBlock_checkboxAndListContinuation_areOff()
    {
        var text = "t\n```\n- [ ] a\n```";
        Assert.Equal(-1, Markdown.CheckboxAt(text, text.IndexOf("[ ]") + 1));
        bool clear; int cs, cl;
        Assert.Null(Markdown.ContinueList(text.Substring(0, text.IndexOf("a\n") + 1), text.IndexOf("a\n") + 1, out clear, out cs, out cl));
        var after = "t\n```\nx\n```\n- [ ] b";
        Assert.True(Markdown.CheckboxAt(after, after.IndexOf("[ ]") + 1) > 0);
    }

    [Fact]
    public void CheckboxInsideQuote_isClickable()
    {
        var text = "t\n> - [ ] a";
        var box = text.IndexOf("[ ]");
        Assert.Equal(box, Markdown.CheckboxAt(text, box + 1));
    }
}
