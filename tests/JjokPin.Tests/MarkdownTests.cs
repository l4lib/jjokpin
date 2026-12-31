using System;
using System.Linq;
using JjokPin.Core;
using Xunit;

public sealed class MarkdownTests
{
    // 꾸밈이 붙은 글자만 모아 "글자:꾸밈" 목록으로 본다(마크다운이 없는 첫 줄의 Title 은 뺀다)
    static string[] Look(string text) =>
        Markdown.Parse(text).Where(r => (r.Style & ~MdStyle.Title) != MdStyle.None || r.Heading > 0)
            .Select(r => text.Substring(r.Start, r.Length) + ":" + (r.Style & ~(MdStyle.Title | MdStyle.Veil)) + (r.Heading > 0 ? "/H" + r.Heading : "")).ToArray();

    [Fact]
    public void PlainText_hasNoRunsBesideTitle()
    {
        var runs = Markdown.Parse("제목\n그냥 글입니다. 2 * 3 = 6, snake_case_name, a_b");
        Assert.Single(runs);
        Assert.Equal(MdStyle.Title, runs[0].Style);
        Assert.Equal(2, runs[0].Length);
    }

    // ── 바뀐 줄만 다시 꾸미기 ──

    static string Range(string was, string now, int head = int.MaxValue, int tail = int.MaxValue)
    {
        int from, to;
        return Markdown.Changed(was, Markdown.Parse(was), now, Markdown.Parse(now), head, tail, out from, out to) ? now.Substring(from, to - from) : null;
    }

    [Theory]
    [InlineData("제목\n하나\n둘\n셋", "제목\n하나\n둘x\n셋", "둘x\n")]
    [InlineData("제목\n하나\n둘", "제목\n하나\n둘", null)]
    [InlineData("제목\n하나\n둘\n셋", "제목\n하나둘\n셋", "하나둘\n")] // 줄을 합쳤다
    [InlineData("제목\n가\n나\n다\n라", "제목\n가\n```\n나\n다\n라", "```\n나\n다\n라")] // 코드 블록을 열면 그 아래가 모두 바뀐다
    [InlineData("제목\n가\n```\n나\n```\n라", "제목\n가\n```\n나\n``\n라", "``\n라")]
    [InlineData("제목\n둘", "\n제목\n둘", "\n제목\n")] // 첫 줄이던 제목이 보통 줄이 된다
    public void Changed_coversOnlyAffectedLines(string was, string now, string expected) => Assert.Equal(expected, Range(was, now));

    [Fact]
    public void Changed_sameTextTypedAgain_isStillCovered() => Assert.Equal("**나**\n", Range("가\n**나**\n다", "가\n**나**\n다", 2, 2));

    // 전체 선택은 글 끝의 보이지 않는 문단 표시까지 골라서 뒤에 남은 글자 수가 -1 로 온다
    [Theory]
    [InlineData("alpha one\nbravo two\ncharlie three", "Q")]
    [InlineData("가\n나", "가\n나")]
    [InlineData("가\n나", "\n")]
    [InlineData("가", "")]
    public void Changed_afterSelectAll_staysInsideTheText(string was, string now) => Assert.Equal(now, Range(was, now, 0, -1));

    // 글자마다 꾸밈을 붙여 두고 아무 데나 고친다. 새로 들어온 글자의 꾸밈은 알 수 없다(-1). 다시 꾸민 뒤에는 전부 다시 꾸민 것과 같아야 한다
    [Fact]
    public void Changed_afterRandomEdits_looksLikeStylingEverything()
    {
        var pieces = new[] { "a", " ", "\n", "**", "`", "```\n", "\n```\n", "# ", "- [ ] ", "- [x] 끝", "> ", "가나", "~~", "**굵게**\n", "\n\n" };
        for (var seed = 0; seed < 300; seed++)
        {
            var random = new System.Random(seed);
            var text = string.Concat(Enumerable.Range(0, 30).Select(i => pieces[random.Next(pieces.Length)]));
            var shown = Looks(text);
            for (var round = 0; round < 12; round++)
            {
                var was = text;
                int head = int.MaxValue, tail = int.MaxValue;
                for (var edits = random.Next(1, 4); edits > 0; edits--)
                {
                    var at = random.Next(text.Length + 1);
                    var cut = random.Next(System.Math.Min(6, text.Length - at) + 1);
                    var put = random.Next(4) == 0 ? text.Substring(at, cut) : random.Next(3) == 0 ? "" : pieces[random.Next(pieces.Length)];
                    head = System.Math.Min(head, at);
                    tail = System.Math.Min(tail, text.Length - at - cut - (at + cut == text.Length ? random.Next(2) : 0)); // 끝까지 고르면 -1 일 수 있다
                    text = text.Substring(0, at) + put + text.Substring(at + cut);
                    shown = shown.Take(at).Concat(Enumerable.Repeat(-1, put.Length)).Concat(shown.Skip(at + cut)).ToArray();
                }
                int from, to;
                var full = Looks(text);
                if (Markdown.Changed(was, Markdown.Parse(was), text, Markdown.Parse(text), head, tail, out from, out to))
                {
                    Assert.True(from == 0 || text[from - 1] == '\n');
                    Assert.True(to == text.Length || text[to - 1] == '\n');
                    for (var i = from; i < to; i++) shown[i] = full[i];
                }
                Assert.Equal(full, shown);
            }
        }
    }

    static int[] Looks(string text)
    {
        var looks = new int[text.Length];
        foreach (var run in Markdown.Parse(text)) for (var i = run.Start; i < run.Start + run.Length; i++) looks[i] = (int)run.Style * 4 + run.Heading;
        return looks;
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
        Assert.Equal(new[] { "- :Bold, Marker, Check", "[ ]:Bold, Box, Check", "- :Bold, Marker, Check", "[x]:Bold, Box, Check", " 끝난 일:Done" }, Look(text));
    }

    [Fact]
    public void NumberedCheckbox_keepsItsNumber()
    {
        Assert.Equal(new[] { "1. :Bold, Marker", "[ ]:Bold, Box, Check" }, Look("t\n1. [ ] 할 일"));
    }

    [Theory]
    [InlineData("[] ", 3, "- [ ] ", 6)]
    [InlineData("[ ] ", 4, "- [ ] ", 6)]
    [InlineData("가\n[] 우유\n나", 5, "가\n- [ ] 우유\n나", 8)] // 이미 있던 글 앞에
    [InlineData("가\n[ ] ", 6, "가\n- [ ] ", 8)]
    [InlineData("```\n가\n```\n[] ", 13, "```\n가\n```\n- [ ] ", 16)] // 코드 블록이 끝난 뒤
    public void TypedBrackets_becomeACheckbox(string text, int caret, string expected, int after)
    {
        var edit = Markdown.NewCheckbox(text, caret);
        Assert.Equal(expected, text.Remove(edit.Start, edit.Length).Insert(edit.Start, edit.Text));
        Assert.Equal(after, edit.SelectStart);
        Assert.Equal(0, edit.SelectLength);
        Assert.NotEqual(-1, Markdown.CheckboxOn(expected, after));
    }

    [Theory]
    [InlineData("", 0)]
    [InlineData("[]", 2)]
    [InlineData("[ ", 2)]
    [InlineData("a[] ", 4)]
    [InlineData(" [] ", 4)]
    [InlineData("- [] ", 5)]
    [InlineData("- [ ] ", 6)]
    [InlineData("[x] ", 4)]
    [InlineData("[]  ", 4)] // 되돌린 뒤 한 번 더 띄어 써도 그대로 둔다
    [InlineData("[] 우유 ", 6)]
    [InlineData("```\n[] ", 7)] // 코드 블록 안
    [InlineData("[] ", 9)]
    public void OtherText_isLeftAlone(string text, int caret)
    {
        Assert.Null(Markdown.NewCheckbox(text, caret));
    }

    [Theory]
    [InlineData("- [x] 가", 3, 1, 6)]
    [InlineData("- [ ]", 3, 1, 5)]
    [InlineData("- [x] 가", 2, 1, -1)] // [ 를 고른 것
    [InlineData("- [x] 가", 6, 1, -1)]
    [InlineData("- [x] 가", 3, 0, -1)]
    [InlineData("[x] 가", 1, 1, -1)]
    [InlineData("가", 1, 1, -1)]
    public void Undo_doesNotLeaveTheMarkSelected(string text, int start, int length, int caret)
    {
        Assert.Equal(caret, Markdown.AfterUndo(text, start, length));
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
        Assert.Contains("[x]:Bold, Box, Check", Look(text));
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

    // ── 기호 숨기기 ──

    // 숨은 글자를 뺀 글. caret 이 음수면 초점이 없는 메모
    static string Shown(string text, int caret, int length = 0)
    {
        int from = -1, to = -1;
        if (caret >= 0) Markdown.LinesAt(text, caret, caret + length, out from, out to);
        var seen = text.ToCharArray();
        foreach (var r in Markdown.Hide(Markdown.Parse(text), from, to))
            if ((r.Style & MdStyle.Hidden) != 0) for (var i = r.Start; i < r.Start + r.Length; i++) seen[i] = '\0';
        return new string(seen).Replace("\0", "");
    }

    [Fact]
    public void Hide_showsMarksOnlyOnTheCaretLine()
    {
        const string text = "# 제목\n**굵게** `코드` ~~줄~~\n- [ ] *할 일*\n1. 하나\n> 인용\n```\n**코드**\n```";
        const string bare = "제목\n굵게 코드 줄\n- [ ] 할 일\n1. 하나\n인용\n\n**코드**\n";
        Assert.Equal(bare, Shown(text, -1));
        Assert.Equal("# " + bare, Shown(text, 0));
        Assert.Equal("# " + bare, Shown(text, 4)); // 줄 끝
        Assert.Equal(bare.Replace("굵게 코드 줄", "**굵게** `코드` ~~줄~~"), Shown(text, 5)); // 다음 줄 처음
        Assert.Equal(bare.Replace("- [ ] 할 일", "- [ ] *할 일*"), Shown(text, text.IndexOf("할")));
        Assert.Equal("# " + bare.Replace("굵게 코드 줄", "**굵게** `코드` ~~줄~~"), Shown(text, 2, 6)); // 고른 줄은 모두 보인다
    }

    [Fact]
    public void LinesAt_edges()
    {
        int from, to;
        Markdown.LinesAt("", 0, 0, out from, out to); Assert.Equal((0, 0), (from, to));
        Markdown.LinesAt("a\n", 2, 2, out from, out to); Assert.Equal((2, 2), (from, to));
        Markdown.LinesAt("a\nbb\nc", 99, 120, out from, out to); Assert.Equal((5, 6), (from, to));
    }

    // ── 글 꾸미기 단축키 ──

    // [ ] 는 고른 곳, | 는 커서
    static string Press(string shown, MdStyle style)
    {
        int start = shown.IndexOf('⟦'), length = 0;
        if (start >= 0) { shown = shown.Remove(start, 1); var end = shown.IndexOf('⟧'); shown = shown.Remove(end, 1); length = end - start; }
        else { start = shown.IndexOf('|'); shown = shown.Remove(start, 1); }
        var e = Markdown.Toggle(shown, start, length, style);
        if (e == null) return null;
        var now = shown.Substring(0, e.Start) + e.Text + shown.Substring(e.Start + e.Length);
        return e.SelectLength == 0 ? now.Insert(e.SelectStart, "|") : now.Insert(e.SelectStart + e.SelectLength, "⟧").Insert(e.SelectStart, "⟦");
    }

    [Theory]
    [InlineData("가 ⟦나다⟧ 라", MdStyle.Bold, "가 **⟦나다⟧** 라")]
    [InlineData("가 ⟦나다⟧ 라", MdStyle.Italic, "가 *⟦나다⟧* 라")]
    [InlineData("가 ⟦나다⟧ 라", MdStyle.Strike, "가 ~~⟦나다⟧~~ 라")]
    [InlineData("**⟦나다⟧**", MdStyle.Italic, "***⟦나다⟧***")]
    [InlineData("⟦**나다**⟧", MdStyle.Bold, "⟦나다⟧")] // 기호까지 골랐다
    [InlineData("***⟦나다⟧***", MdStyle.Bold, "*⟦나다⟧*")]
    [InlineData("***⟦나다⟧***", MdStyle.Italic, "**⟦나다⟧**")]
    [InlineData("⟦가 **나** 다⟧", MdStyle.Bold, "**⟦가 나 다⟧**")]
    [InlineData("⟦가 **나⟧ 다**", MdStyle.Italic, "_⟦가 **나 다**⟧_")] // 한쪽 기호만 걸치면 짝 전체로
    [InlineData("가⟦ 나 ⟧다", MdStyle.Bold, "가 **⟦나⟧** 다")] // 빈칸은 감싸지 않는다
    [InlineData("- [ ] ⟦할 일⟧", MdStyle.Bold, "- [ ] **⟦할 일⟧**")]
    [InlineData("⟦- [ ] 할 일⟧", MdStyle.Bold, "- [ ] **⟦할 일⟧**")] // 목록 기호는 밖에 둔다
    [InlineData("⟦# 제목⟧", MdStyle.Italic, "# *⟦제목⟧*")]
    [InlineData("⟦가\n\n- 나\n⟧다", MdStyle.Strike, "~~⟦가~~\n\n- ~~나⟧~~\n다")]
    [InlineData("~~⟦가~~\n\n- ~~나⟧~~\n다", MdStyle.Strike, "⟦가\n\n- 나⟧\n다")]
    [InlineData("**⟦가**\n나⟧", MdStyle.Bold, "**⟦가**\n**나⟧**")] // 하나라도 안 씌워졌으면 씌운다
    [InlineData("`⟦코드⟧`", MdStyle.Bold, "**⟦`코드`⟧**")]
    [InlineData("⟦가 *나*⟧", MdStyle.Bold, "__⟦가 *나*⟧__")] // **가 *나*** 는 다르게 읽힌다
    [InlineData("가|나", MdStyle.Bold, "가**|**나")]
    [InlineData("|", MdStyle.Strike, "~~|~~")]
    [InlineData("**|**", MdStyle.Bold, "|")]
    [InlineData("**|**", MdStyle.Italic, "***|***")]
    [InlineData("***|***", MdStyle.Bold, "*|*")]
    [InlineData("***|***", MdStyle.Italic, "**|**")]
    [InlineData("*|*", MdStyle.Bold, "***|***")]
    [InlineData("**가나|** 다", MdStyle.Bold, "**가나**| 다")] // 다 쓰고 다시 누르면 밖으로
    [InlineData("**가|나** 다", MdStyle.Bold, "가|나 다")]
    [InlineData("|- 가", MdStyle.Bold, null)]
    [InlineData("```\n⟦가⟧\n```", MdStyle.Bold, null)]
    [InlineData("```\n가|\n```", MdStyle.Bold, null)]
    [InlineData("가⟦\n⟧나", MdStyle.Bold, null)]
    public void Toggle_cases(string from, MdStyle style, string expected) => Assert.Equal(expected, Press(from, style));

    // 아무 데나 골라 눌러도 기호 말고는 한 글자도 바뀌지 않고, 두 번 누르면 꾸밈이 처음처럼 없거나 있다
    [Fact]
    public void Toggle_random_neverLosesText()
    {
        var pieces = new[] { "a", "b ", " ", "\n", "**", "*", "~~", "`c`", "# ", "- [ ] ", "> ", "가나", "**굵게**", "_i_", "```\n", "***x***" };
        Func<string, string> bare = t => System.Text.RegularExpressions.Regex.Replace(t, "[*_~]", "");
        int done = 0, on = 0;
        for (var seed = 0; seed < 20000; seed++)
        {
            var random = new System.Random(seed);
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 14)).Select(i => pieces[random.Next(pieces.Length)]));
            var start = random.Next(text.Length + 1);
            var length = random.Next(4) == 0 ? 0 : random.Next(text.Length - start + 1);
            var style = new[] { MdStyle.Bold, MdStyle.Italic, MdStyle.Strike }[random.Next(3)];
            var e = Markdown.Toggle(text, start, length, style);
            if (e == null) continue;
            done++;
            var now = text.Substring(0, e.Start) + e.Text + text.Substring(e.Start + e.Length);
            Assert.Equal(bare(text), bare(now));
            Assert.InRange(e.SelectStart, 0, now.Length);
            Assert.InRange(e.SelectStart + e.SelectLength, e.SelectStart, now.Length);
            if (length > 0 && e.SelectLength > 0) on++;
        }
        Assert.True(done > 15000 && on > 8000, done + " " + on);
    }

    // 짝이 맞은 글에서는 고른 글 전체가 꾸며지거나 전체가 벗겨지고, 다시 누르면 뒤집힌다. 다른 꾸밈은 그대로다
    [Fact]
    public void Toggle_random_flipsTheWholeSelection()
    {
        var pieces = new[] { "a", "b ", "가나", " **굵게** ", " *기울임* ", " ~~줄~~ ", " `코드` ", " ***둘*** ", "\n", "\n- ", "\n# " };
        var looks = new[] { MdStyle.Bold, MdStyle.Italic, MdStyle.Strike };
        int done = 0;
        for (var seed = 0; seed < 20000; seed++)
        {
            var random = new System.Random(seed);
            var text = string.Concat(Enumerable.Range(0, random.Next(1, 9)).Select(i => pieces[random.Next(pieces.Length)]));
            var start = random.Next(text.Length);
            var length = random.Next(1, text.Length - start + 1);
            var style = looks[random.Next(3)];
            // 고른 글의 글자마다 꾸밈(기호와 빈칸은 뺀다). 제목 줄은 늘 굵으므로 굵게는 보지 않는다
            Func<string, int, int, MdStyle[]> letters = (t, s, n) =>
            {
                var by = new MdStyle[t.Length];
                foreach (var r in Markdown.Parse(t)) for (var i = r.Start; i < r.Start + r.Length; i++) by[i] = r.Heading > 0 ? r.Style & ~MdStyle.Bold : r.Style;
                return Enumerable.Range(s, n).Where(i => (by[i] & MdStyle.Marker) == 0 && char.IsLetter(t[i])).Select(i => by[i] & (MdStyle.Bold | MdStyle.Italic | MdStyle.Strike)).ToArray();
            };
            var e = Markdown.Toggle(text, start, length, style);
            if (e == null || text.Contains("# ") && style == MdStyle.Bold) continue;
            var one = text.Substring(0, e.Start) + e.Text + text.Substring(e.Start + e.Length);
            var first = letters(one, e.SelectStart, e.SelectLength);
            var again = Markdown.Toggle(one, e.SelectStart, e.SelectLength, style);
            Assert.NotNull(again);
            var two = one.Substring(0, again.Start) + again.Text + one.Substring(again.Start + again.Length);
            var second = letters(two, again.SelectStart, again.SelectLength);
            var note = seed + "\n" + text + "\n" + start + "," + length + " " + style + "\n" + one + "\n" + two;
            Assert.True(first.All(l => (l & style) != 0) || first.All(l => (l & style) == 0), note);
            Assert.True(first.Length == second.Length && first.Zip(second, (x, y) => (x ^ y) == style).All(x => x), note);
            done++;
        }
        Assert.True(done > 10000, done + "");
    }
}
