using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace JjokPin.Core
{
    [Flags]
    public enum MdStyle
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Strike = 4,
        Code = 8,
        /// <summary>**, #, - 같은 기호. 글자는 그대로 두고 흐리게만 보인다.</summary>
        Marker = 16,
        Quote = 32,
        /// <summary>체크한 항목의 글.</summary>
        Done = 64,
        /// <summary>[ ] 또는 [x] 칸.</summary>
        Box = 128,
        /// <summary>마크다운이 없는 첫 줄. 메모의 제목처럼 크고 굵게 보인다. 마크다운이 있으면 다른 줄과 똑같이 꾸민다.</summary>
        Title = 256,
        /// <summary>커서가 없는 줄에서는 보이지 않게 할 기호(#, **, ~~, `, &gt; 등). 목록 기호와 체크 칸에는 없다.</summary>
        Veil = 512,
        /// <summary>지금 보이지 않게 한 기호. Parse 는 넣지 않고 Hide 가 넣는다.</summary>
        Hidden = 1024,
        /// <summary>글자 대신 네모를 그릴 자리: 체크 칸과 그 앞의 목록 기호(-, *, +). 번호는 그대로 보이므로 없다.</summary>
        Check = 2048,
    }

    /// <summary>같은 꾸밈이 이어지는 글자 구간. 꾸밈이 없는 구간은 만들지 않는다.</summary>
    public struct MdRun
    {
        public int Start, Length;
        public MdStyle Style;
        /// <summary>1~3 이면 # 제목 줄, 0 이면 아님.</summary>
        public int Heading;
    }

    /// <summary>글 한 곳을 바꾸는 일. Start 부터 Length 글자를 Text 로 바꾸고, 그 뒤 SelectStart 부터 SelectLength 글자를 고른다.</summary>
    public sealed class MdEdit
    {
        public int Start, Length;
        public string Text;
        public int SelectStart, SelectLength;
    }

    /// <summary>
    /// 메모 글을 마크다운으로 읽어 어디를 어떻게 꾸밀지만 알려 준다. 글자는 바꾸지 않으므로 저장 형식은 그대로이고,
    /// 지원하지 않는 문법은 보통 글자로 남는다. 줄바꿈은 \n 으로 가정한다.
    /// </summary>
    public static class Markdown
    {
        static readonly Regex HeadingRe = new Regex(@"^(#{1,3})([ \t]+)(?=\S)", RegexOptions.Compiled);
        static readonly Regex QuoteRe = new Regex(@"^[ \t]{0,3}>[ \t]?", RegexOptions.Compiled);
        static readonly Regex ListRe = new Regex(@"^([ \t]*)([-*+]|\d{1,9}[.)])([ \t]+)", RegexOptions.Compiled);
        static readonly Regex BoxRe = new Regex(@"^\[([ xX])\](?=[ \t]|$)", RegexOptions.Compiled);
        static readonly Regex FenceRe = new Regex(@"^[ \t]{0,3}(```|~~~)", RegexOptions.Compiled);
        static readonly Regex CodeRe = new Regex(@"(`+)(?!`)(.+?)(?<!`)\1(?!`)", RegexOptions.Compiled);
        static readonly Regex BoldItalicRe = new Regex(@"(\*\*\*|___)(?=\S)(.+?)(?<=\S)\1", RegexOptions.Compiled);
        static readonly Regex BoldRe = new Regex(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1", RegexOptions.Compiled);
        static readonly Regex StrikeRe = new Regex(@"(~~)(?=\S)(.+?)(?<=\S)\1", RegexOptions.Compiled);
        static readonly Regex ItalicStarRe = new Regex(@"(?<![*\\])(\*)(?=[^\s*])(.+?)(?<=[^\s*])\1(?!\*)", RegexOptions.Compiled);
        static readonly Regex ItalicBarRe = new Regex(@"(?<![\w_])(_)(?=[^\s_])(.+?)(?<=[^\s_])\1(?![\w_])", RegexOptions.Compiled);

        /// <summary>꾸밀 구간 목록(앞에서부터, 겹치지 않음).</summary>
        public static List<MdRun> Parse(string text)
        {
            var styles = new MdStyle[text.Length];
            var heading = new byte[text.Length];
            var inFence = false;
            var offset = 0;
            while (offset <= text.Length)
            {
                var end = text.IndexOf('\n', offset);
                if (end < 0) end = text.Length;
                var line = text.Substring(offset, end - offset);
                if (line.EndsWith("\r")) line = line.Substring(0, line.Length - 1);
                ParseLine(line, offset, ref inFence, styles, heading);
                if (offset == 0 && Array.TrueForAll(styles, s => s == MdStyle.None)) Mark(styles, 0, line.Length, MdStyle.Title);
                offset = end + 1;
            }
            return Coalesce(styles, heading);
        }

        static void ParseLine(string line, int at, ref bool inFence, MdStyle[] styles, byte[] heading)
        {
            if (line.Length == 0) return;

            var fence = FenceRe.Match(line);
            if (fence.Success)
            {
                inFence = !inFence;
                Mark(styles, at, line.Length, MdStyle.Marker | MdStyle.Code | MdStyle.Veil);
                return;
            }
            if (inFence) { Mark(styles, at, line.Length, MdStyle.Code); return; }

            var start = 0;
            var h = HeadingRe.Match(line);
            if (h.Success)
            {
                Mark(styles, at, h.Length, MdStyle.Marker | MdStyle.Veil);
                start = h.Length;
                for (var i = 0; i < line.Length; i++) heading[at + i] = (byte)h.Groups[1].Length;
                Mark(styles, at + start, line.Length - start, MdStyle.Bold);
            }
            else
            {
                var q = QuoteRe.Match(line);
                if (q.Success)
                {
                    Mark(styles, at, line.Length, MdStyle.Quote);
                    Mark(styles, at, q.Length, MdStyle.Marker | MdStyle.Veil);
                    start = q.Length;
                }
                var l = ListRe.Match(line.Substring(start));
                if (l.Success)
                {
                    Mark(styles, at + start, l.Length, MdStyle.Marker | MdStyle.Bold);
                    start += l.Length;
                    var box = BoxRe.Match(line.Substring(start));
                    if (box.Success)
                    {
                        Mark(styles, at + start, box.Length, MdStyle.Box | MdStyle.Bold | MdStyle.Check);
                        if (l.Groups[2].Length == 1) Mark(styles, at + start - l.Length, l.Length, MdStyle.Check);
                        var rest = start + box.Length;
                        if (box.Groups[1].Value != " ") Mark(styles, at + rest, line.Length - rest, MdStyle.Done);
                        start = rest;
                    }
                }
            }
            // 아주 긴 한 줄(붙여 넣은 로그·한 줄 JSON 등)은 짝 찾기 시간이 줄 길이의 제곱으로 늘어 앱이 멈추므로 줄 안쪽 꾸밈을 건너뛴다.
            if (line.Length - start > MaxInlineLength) return;
            Inline(line, start, at, styles);
        }

        /// <summary>이 길이를 넘는 줄은 굵게·기울임 같은 줄 안쪽 꾸밈을 하지 않는다.</summary>
        public const int MaxInlineLength = 2000;

        /// <summary>lineStart 에서 시작하는 줄이 ``` 코드 블록 안쪽(여는 줄 포함 아님, 앞선 fence 가 홀수 개)인지.</summary>
        static bool InFenceAt(string text, int lineStart)
        {
            var inFence = false;
            var offset = 0;
            while (offset < lineStart)
            {
                var end = text.IndexOf('\n', offset);
                if (end < 0 || end >= lineStart) break;
                if (FenceRe.IsMatch(text.Substring(offset, end - offset))) inFence = !inFence;
                offset = end + 1;
            }
            return inFence;
        }

        /// <summary>줄 앞의 인용 기호(&gt; )를 뺀 시작 위치.</summary>
        static int AfterQuote(string line)
        {
            var q = QuoteRe.Match(line);
            return q.Success ? q.Length : 0;
        }

        // 줄 안에서 짝이 맞은 기호. Open 과 Close 는 여는 기호와 닫는 기호가 시작하는 자리, Mark 는 기호의 길이
        sealed class Pair { public int Open, Close, Mark; public MdStyle Style; public int End => Close + Mark; }

        static void Inline(string line, int from, int at, MdStyle[] styles)
        {
            foreach (var p in Pairs(line, from))
            {
                var mark = MdStyle.Marker | MdStyle.Veil | (p.Style & MdStyle.Code);
                Mark(styles, at + p.Open, p.Mark, mark);
                Mark(styles, at + p.Open + p.Mark, p.Close - p.Open - p.Mark, p.Style);
                Mark(styles, at + p.Close, p.Mark, mark);
            }
        }

        static List<Pair> Pairs(string line, int from)
        {
            var pairs = new List<Pair>();
            if (from >= line.Length) return pairs;
            // 코드는 안쪽을 다른 기호가 해석하지 않는다. 같은 길이의 자리표시 글자로 바꿔 뒤 규칙에서 숨긴다.
            var work = line.ToCharArray();
            Action<Regex, MdStyle, bool> find = (re, style, mask) =>
            {
                foreach (Match m in re.Matches(new string(work).Substring(from)))
                {
                    int mark = m.Groups[1].Length, open = from + m.Index;
                    pairs.Add(new Pair { Open = open, Close = open + m.Length - mark, Mark = mark, Style = style });
                    if (mask) for (var i = open; i < open + m.Length; i++) work[i] = '\u0001';
                }
            };
            find(CodeRe, MdStyle.Code, true);
            // ***둘 다***: 굵게와 기울임을 한 번에 처리하고, 가려서 아래 규칙이 다시 읽지 않게 한다
            find(BoldItalicRe, MdStyle.Bold | MdStyle.Italic, true);
            find(BoldRe, MdStyle.Bold, false);
            find(StrikeRe, MdStyle.Strike, false);
            find(ItalicStarRe, MdStyle.Italic, false);
            find(ItalicBarRe, MdStyle.Italic, false);
            return pairs;
        }

        static void Mark(MdStyle[] styles, int start, int length, MdStyle style)
        {
            for (var i = start; i < start + length && i < styles.Length; i++) styles[i] |= style;
        }

        static List<MdRun> Coalesce(MdStyle[] styles, byte[] heading)
        {
            var runs = new List<MdRun>();
            var i = 0;
            while (i < styles.Length)
            {
                if (styles[i] == MdStyle.None && heading[i] == 0) { i++; continue; }
                var j = i + 1;
                while (j < styles.Length && styles[j] == styles[i] && heading[j] == heading[i]) j++;
                runs.Add(new MdRun { Start = i, Length = j - i, Style = styles[i], Heading = heading[i] });
                i = j;
            }
            return runs;
        }

        // ── 커서가 없는 줄의 기호 숨기기 ──

        /// <summary>from~to 글자(커서가 있는 줄) 밖의 기호를 숨긴 꾸밈. 글자는 그대로다. from 이 음수면 모든 줄에서 숨긴다.</summary>
        public static List<MdRun> Hide(List<MdRun> runs, int from, int to)
        {
            var hidden = new List<MdRun>(runs.Count);
            foreach (var run in runs)
            {
                var r = run;
                if ((r.Style & MdStyle.Veil) != 0 && (from < 0 || r.Start < from || r.Start >= to)) r.Style |= MdStyle.Hidden;
                hidden.Add(r);
            }
            return hidden;
        }

        /// <summary>start~end 가 걸친 온전한 줄들. to 는 마지막 줄의 줄바꿈 자리(또는 글 끝).</summary>
        public static void LinesAt(string text, int start, int end, out int from, out int to)
        {
            start = Math.Max(0, Math.Min(start, text.Length));
            end = Math.Max(start, Math.Min(end, text.Length));
            from = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
            to = text.IndexOf('\n', end);
            if (to < 0) to = text.Length;
        }

        // ── 글 꾸미기 단축키 ──

        /// <summary>
        /// 고른 글에 굵게(Bold)·기울임(Italic)·취소선(Strike) 기호를 씌우거나, 이미 씌워져 있으면 벗긴다. 여러 줄이면 줄마다 한다.
        /// 고른 글이 없으면 빈 짝을 넣고 커서를 가운데 둔다. 빈 짝 가운데서는 짝을 지우고, 꾸민 글 끝에서는 닫는 기호 뒤로 나간다.
        /// 할 일이 없으면(코드 블록 안, 빈 줄뿐) null.
        /// </summary>
        public static MdEdit Toggle(string text, int start, int length, MdStyle style)
        {
            int from, to;
            LinesAt(text, start, start + length, out from, out to);
            if (length == 0)
            {
                var line = text.Substring(from, to - from);
                return FenceRe.IsMatch(line) || InFenceAt(text, from) ? null : AtCaret(line, from, start - from, style);
            }
            var spans = Spans(text, start, start + length, from, to);
            if (spans.Count == 0) return null;
            var off = true; // 고른 곳이 모두 이미 꾸며져 있으면 벗긴다
            foreach (var s in spans)
            {
                var p = Around(s, style);
                if (p == null) off = false;
                else if (s.To <= p.Open + p.Mark || s.From >= p.Close) { s.From = p.Open + p.Mark; s.To = p.Close; } // 기호만 골랐다
            }
            foreach (var s in spans)
            {
                var p = Around(s, style);
                if (off) Unwrap(s, p, style);
                else if (p == null) Wrap(s, style);
            }
            return Join(text, spans);
        }

        // 고른 곳을 줄마다 나눈다. 코드 블록과 빈 줄은 빼고, 줄 앞의 기호와 양 끝의 빈칸은 고르지 않은 것으로 본다
        static List<Span> Spans(string text, int start, int end, int from, int to)
        {
            var spans = new List<Span>();
            var inFence = InFenceAt(text, from);
            for (var at = from; at <= to;)
            {
                var stop = text.IndexOf('\n', at);
                if (stop < 0) stop = text.Length;
                var line = text.Substring(at, stop - at);
                if (FenceRe.IsMatch(line)) inFence = !inFence;
                else if (!inFence)
                {
                    var head = Prefix(line);
                    int a = Math.Max(head, start - at), b = Math.Min(line.Length, end - at);
                    while (a < b && char.IsWhiteSpace(line[a])) a++;
                    while (b > a && char.IsWhiteSpace(line[b - 1])) b--;
                    if (a < b) spans.Add(new Span { At = at, Line = line, Head = head, From = a, To = b });
                }
                at = stop + 1;
            }
            return spans;
        }

        // 바꾼 줄들을 한 번에 넣을 글로 잇는다. 그래야 실행 취소도 한 번이다
        static MdEdit Join(string text, List<Span> spans)
        {
            Span first = spans[0], last = spans[spans.Count - 1];
            var edit = new MdEdit { Start = first.At, Length = last.At + last.Line.Length - first.At, SelectStart = first.At + first.From };
            var now = new System.Text.StringBuilder();
            var copied = first.At;
            foreach (var s in spans)
            {
                now.Append(text, copied, s.At - copied);
                if (s == last) edit.SelectLength = first.At + now.Length + s.To - edit.SelectStart;
                now.Append(s.Now ?? s.Line);
                copied = s.At + s.Line.Length;
            }
            edit.Text = now.ToString();
            return Trim(text, edit);
        }

        // 줄 하나에서 꾸밀 곳. Now 는 바꾼 줄이고, 바꾼 뒤의 From~To 는 기호를 뺀 글이다
        sealed class Span { public int At, Head, From, To; public string Line, Now; }

        // 줄 앞의 #, 인용, 목록 기호, 체크 칸을 뺀 시작 위치. 이 기호까지 감싸면 목록이나 제목이 아니게 된다
        static int Prefix(string line)
        {
            var h = HeadingRe.Match(line);
            if (h.Success) return h.Length;
            var at = AfterQuote(line);
            var l = ListRe.Match(line.Substring(at));
            if (!l.Success) return at;
            at += l.Length;
            return at + BoxRe.Match(line.Substring(at)).Length;
        }

        // 고른 곳을 감싸고 있는 이 꾸밈의 짝. 없으면 null
        static Pair Around(Span s, MdStyle style) =>
            Pairs(s.Line, s.Head).Find(p => (p.Style & style) != 0 && p.Open <= s.From && s.To <= p.End);

        // 기호 하나에서 이 꾸밈만 뺀 나머지: *** 에서 굵게를 빼면 *, 기울임을 빼면 **
        static string Left(Pair p, string line, MdStyle style) =>
            p.Mark < 3 ? "" : line.Substring(p.Open, style == MdStyle.Bold ? 1 : 2);

        static void Unwrap(Span s, Pair p, MdStyle style)
        {
            var left = Left(p, s.Line, style);
            var inner = s.Line.Substring(p.Open + p.Mark, p.Close - p.Open - p.Mark);
            s.Now = s.Line.Substring(0, p.Open) + left + inner + left + s.Line.Substring(p.End);
            // 고른 글은 그대로 고르고, 기호를 골랐으면 기호가 있던 안쪽으로 당긴다
            var cut = p.Mark - left.Length;
            Func<int, int> moved = i => Math.Max(p.Open + left.Length, Math.Min(i - cut, p.Open + left.Length + inner.Length));
            s.From = moved(s.From);
            s.To = moved(s.To);
        }

        static void Wrap(Span s, MdStyle style)
        {
            var pairs = Pairs(s.Line, s.Head);
            Widen(s, pairs);
            // * 가 겹쳐 다르게 읽히면 뜻이 같은 _ 로 바꿔 보고(바깥, 안쪽 차례로), 그래도 안 되면 이 글을 감싼 짝 바깥에 씌운다
            var marks = style == MdStyle.Bold ? new[] { "**", "__" } : style == MdStyle.Italic ? new[] { "*", "_" } : new[] { "~~" };
            string plan = null;
            int from = 0, to = 0;
            for (;;)
            {
                foreach (var bar in new[] { false, true })
                foreach (var mark in marks)
                {
                    var inner = Without(s, pairs, style, bar);
                    var now = s.Line.Substring(0, s.From) + mark + inner + mark + s.Line.Substring(s.To);
                    var reads = Reads(s, now, mark.Length, inner, style);
                    if (plan == null || reads) { plan = now; from = s.From + mark.Length; to = from + inner.Length; }
                    if (!reads) continue;
                    s.Now = plan; s.From = from; s.To = to;
                    return;
                }
                var outer = pairs.Find(p => p.Open <= s.From && s.To <= p.End && p.End - p.Open > s.To - s.From);
                if (outer == null) break;
                s.From = outer.Open;
                s.To = outer.End;
                Widen(s, pairs);
            }
            s.Now = plan; s.From = from; s.To = to; // 짝이 안 맞는 기호가 섞인 줄. 처음 고른 곳에 그대로 씌운다
        }

        // 다른 꾸밈의 한쪽 기호만 걸치면 짝이 어긋나므로 그 짝 전체로 넓힌다. 코드는 안쪽에 기호를 넣어도 듣지 않는다
        static void Widen(Span s, List<Pair> pairs)
        {
            for (var again = true; again;)
            {
                again = false;
                foreach (var p in pairs)
                {
                    if (s.To <= p.Open || s.From >= p.End) continue;
                    var inside = s.From >= p.Open + p.Mark && s.To <= p.Close && (p.Style & MdStyle.Code) == 0;
                    if (inside || s.From <= p.Open && s.To >= p.End) continue;
                    s.From = Math.Min(s.From, p.Open);
                    s.To = Math.Max(s.To, p.End);
                    again = true;
                }
            }
        }

        // 고른 글에서 이미 있던 같은 꾸밈의 기호를 뺀 것. bar 면 남은 * 기호를 _ 로 바꾼다
        static string Without(Span s, List<Pair> pairs, MdStyle style, bool bar)
        {
            var inner = new System.Text.StringBuilder();
            for (var i = s.From; i < s.To; i++)
            {
                var p = pairs.Find(x => (x.Style & (style | MdStyle.Bold | MdStyle.Italic)) != 0 && x.Open >= s.From && x.End <= s.To && (i >= x.Open && i < x.Open + x.Mark || i >= x.Close && i < x.End));
                if (p == null) { inner.Append(s.Line[i]); continue; }
                var left = (p.Style & style) != 0 ? Left(p, s.Line, style) : s.Line.Substring(p.Open, p.Mark);
                inner.Append(bar ? left.Replace('*', '_') : left);
                i += p.Mark - 1;
            }
            return inner.ToString();
        }

        // 감싼 줄을 다시 읽었을 때 안쪽 글이 모두 이 꾸밈이고, 다른 꾸밈과 바깥 글은 그대로인지
        static bool Reads(Span s, string now, int mark, string inner, MdStyle style)
        {
            const MdStyle looks = MdStyle.Bold | MdStyle.Italic | MdStyle.Strike | MdStyle.Code;
            MdStyle[] was = new MdStyle[s.Line.Length], then = new MdStyle[now.Length];
            Inline(s.Line, s.Head, 0, was);
            Inline(now, s.Head, 0, then);
            // 기호를 뺀 글자의 꾸밈만 앞에서부터 견준다. 기호 말고는 글자가 같다
            int a = 0, b = 0, end = s.From + 2 * mark + inner.Length;
            for (;; a++, b++)
            {
                while (a < was.Length && (was[a] & MdStyle.Marker) != 0) a++;
                while (b < then.Length && (then[b] & MdStyle.Marker) != 0) b++;
                if (a == was.Length || b == then.Length) return a == was.Length && b == then.Length;
                var expected = was[a] & looks;
                if (b >= s.From && b < end) expected |= style;
                if (s.Line[a] != now[b] || (then[b] & looks) != expected) return false;
            }
        }

        static MdEdit AtCaret(string line, int at, int caret, MdStyle style)
        {
            if (caret < Prefix(line)) return null;
            var c = style == MdStyle.Strike ? '~' : '*';
            var size = style == MdStyle.Italic ? 1 : 2;
            // 빈 짝 가운데인지: 커서 앞뒤에 같은 기호가 같은 수만큼 있다. * 는 기울임, ** 는 굵게, *** 는 둘 다
            int before = 0, after = 0;
            while (before < caret && line[caret - 1 - before] == c) before++;
            while (caret + after < line.Length && line[caret + after] == c) after++;
            var has = before == after && before <= 3 && (style == MdStyle.Italic ? before % 2 == 1 : before >= 2);
            if (has) return new MdEdit { Start = at + caret - size, Length = 2 * size, Text = "", SelectStart = at + caret - size };
            foreach (var p in Pairs(line, Prefix(line)))
            {
                if ((p.Style & style) == 0 || caret < p.Open + p.Mark || caret > p.Close) continue;
                // 꾸민 글을 다 쓰고 다시 누르면 닫는 기호 뒤로 나간다. 글 가운데면 벗긴다
                if (caret == p.Close) return new MdEdit { Start = at + caret, Text = "", SelectStart = at + p.End };
                var s = new Span { At = at, Line = line, Head = Prefix(line), From = caret, To = caret };
                Unwrap(s, p, style);
                return Trim(line, new MdEdit { Start = 0, Length = line.Length, Text = s.Now, SelectStart = s.From }, at);
            }
            return new MdEdit { Start = at + caret, Text = new string(c, 2 * size), SelectStart = at + caret + size };
        }

        // 바뀌지 않는 앞뒤를 빼고 꼭 바뀌는 곳만 남긴다
        static MdEdit Trim(string text, MdEdit e, int shift = 0)
        {
            var was = text.Substring(e.Start, e.Length);
            int first = 0, last = 0, common = Math.Min(was.Length, e.Text.Length);
            while (first < common && was[first] == e.Text[first]) first++;
            while (last < common - first && was[was.Length - 1 - last] == e.Text[e.Text.Length - 1 - last]) last++;
            return new MdEdit
            {
                Start = shift + e.Start + first, Length = e.Length - first - last, Text = e.Text.Substring(first, e.Text.Length - first - last),
                SelectStart = shift + e.SelectStart, SelectLength = e.SelectLength,
            };
        }

        /// <summary>
        /// 지난번 꾸민 글(was, before)에서 지금 글(now, after)로 오며 다시 꾸밀 곳. 바뀐 글과 꾸밈이 달라진 글을 덮는 온전한 줄들이다.
        /// 코드 블록을 여닫으면 그 아래 줄의 꾸밈도 달라지므로 함께 들어간다. 다시 꾸밀 곳이 없으면 false.
        /// </summary>
        /// <param name="head">앞에서부터 손대지 않은 것이 확실한 글자 수. 같은 글을 지우고 다시 넣으면 비교로는 알 수 없어 따로 받는다.</param>
        /// <param name="tail">뒤에서부터 손대지 않은 것이 확실한 글자 수.</param>
        public static bool Changed(string was, List<MdRun> before, string now, List<MdRun> after, int head, int tail, out int from, out int to)
        {
            int common = Math.Min(was.Length, now.Length), first = 0, last = 0;
            while (first < common && was[first] == now[first]) first++;
            while (last < common - first && was[was.Length - 1 - last] == now[now.Length - 1 - last]) last++;
            var same = first == was.Length && first == now.Length;
            from = Math.Min(first, head);
            to = Math.Max(same ? 0 : now.Length - last, now.Length - Math.Max(0, tail)); // 전체 선택은 글 끝의 문단 표시까지 골라 tail 이 -1 이다
            same &= from > to;

            // 글은 그대로인데 꾸밈이 달라진 곳
            int[] old = Looks(was.Length, before), look = Looks(now.Length, after);
            for (var i = 0; i < now.Length; i++)
            {
                if (i >= first && i < now.Length - last) continue;
                if (look[i] == old[i < first ? i : i - now.Length + was.Length]) continue;
                from = Math.Min(from, i);
                to = Math.Max(to, i + 1);
                same = false;
            }
            if (same) return false;
            to = Math.Max(from, to);
            from = from <= 0 ? 0 : now.LastIndexOf('\n', from - 1) + 1;
            var end = now.IndexOf('\n', to);
            to = end < 0 ? now.Length : end + 1;
            return true;
        }

        static int[] Looks(int length, List<MdRun> runs)
        {
            var looks = new int[length];
            foreach (var run in runs)
                for (var i = run.Start; i < run.Start + run.Length; i++) looks[i] = (int)run.Style << 2 | run.Heading;
            return looks;
        }

        /// <summary>한 줄에서 꾸밈 기호를 뺀 글(목록에 보여 줄 제목). 번호 목록의 번호는 남긴다. 기호뿐인 줄은 그대로 돌려준다.</summary>
        public static string Plain(string line)
        {
            var plain = line.ToCharArray();
            foreach (var run in Parse(line))
                if ((run.Style & (MdStyle.Marker | MdStyle.Box)) != 0 && !char.IsDigit(line.Substring(run.Start, run.Length).TrimStart()[0]))
                    for (var i = run.Start; i < run.Start + run.Length; i++) plain[i] = '\0';
            var text = new string(plain).Replace("\0", "").Trim();
            return text.Length == 0 ? line : text;
        }

        /// <summary>비어 있지 않은 줄을 차례로, 꾸밈 기호를 빼고(목록 미리보기). 코드 블록 안의 글은 그대로 두고 ``` 줄은 뺀다. 첫 줄은 제목이라 건너뛴다.</summary>
        public static IEnumerable<string> PlainBelowTitle(string text)
        {
            bool inFence = false, title = true;
            using (var lines = new System.IO.StringReader(text))
                for (var line = lines.ReadLine(); line != null; line = lines.ReadLine())
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    var fence = FenceRe.IsMatch(line);
                    if (fence) inFence = !inFence;
                    if (!title && !fence) yield return inFence ? line.Trim() : Plain(line).Trim();
                    title = false;
                }
        }

        /// <summary>index 위치의 글자가 체크 칸([ ] 또는 [x])이면 그 칸이 시작하는 위치, 아니면 -1.</summary>
        public static int CheckboxAt(string text, int index)
        {
            var start = CheckboxOn(text, index);
            return start >= 0 && index >= start && index < start + 3 ? start : -1;
        }

        /// <summary>index 가 있는 줄이 할 일이면 그 체크 칸이 시작하는 위치, 아니면 -1.</summary>
        public static int CheckboxOn(string text, int index)
        {
            if (index < 0 || index > text.Length) return -1;
            var lineStart = index == 0 ? 0 : text.LastIndexOf('\n', index - 1) + 1;
            var lineEnd = text.IndexOf('\n', lineStart);
            if (lineEnd < 0) lineEnd = text.Length;
            if (InFenceAt(text, lineStart)) return -1;
            var line = text.Substring(lineStart, lineEnd - lineStart);
            var q = AfterQuote(line);
            var l = ListRe.Match(line.Substring(q));
            if (!l.Success) return -1;
            var box = BoxRe.Match(line.Substring(q + l.Length));
            return box.Success ? lineStart + q + l.Length : -1;
        }

        /// <summary>줄 맨 앞에 [] 나 [ ] 를 치고 막 띄어 썼으면 "- [ ] " 로 바꾸는 일. 아니거나 코드 블록 안이면 null.</summary>
        /// <param name="caret">방금 친 빈칸 바로 뒤.</param>
        public static MdEdit NewCheckbox(string text, int caret)
        {
            if (caret < 3 || caret > text.Length) return null;
            var lineStart = text.LastIndexOf('\n', caret - 1) + 1;
            var typed = text.Substring(lineStart, caret - lineStart);
            if (typed != "[] " && typed != "[ ] " || InFenceAt(text, lineStart)) return null;
            // 꼭 바뀌는 곳만 바꾼다
            return typed.Length == 3
                ? new MdEdit { Start = lineStart, Length = 1, Text = "- [ ", SelectStart = lineStart + 6 }
                : new MdEdit { Start = lineStart, Length = 0, Text = "- ", SelectStart = lineStart + 6 };
        }

        /// <summary>되돌리기가 체크 칸 안의 글자를 골라 놓았으면 커서를 둘 자리(칸 뒤), 아니면 -1. 골라진 채로 치면 칸이 깨진다.</summary>
        public static int AfterUndo(string text, int start, int length)
        {
            if (length != 1 || start >= text.Length) return -1;
            var box = CheckboxOn(text, start);
            return box < 0 || box != start - 1 ? -1 : box + (box + 3 < text.Length && text[box + 3] == ' ' ? 4 : 3);
        }

        /// <summary>boxStart 에서 시작하는 체크 칸을 뒤집은 글을 돌려준다([ ] ↔ [x]).</summary>
        public static string Toggle(string text, int boxStart)
        {
            var on = text[boxStart + 1] == ' ';
            return text.Substring(0, boxStart + 1) + (on ? "x" : " ") + text.Substring(boxStart + 2);
        }

        /// <summary>
        /// Enter 를 눌렀을 때 목록을 이어 간다. caret 이 줄 끝에 있고 그 줄이 목록 항목이면 새 줄 앞에 넣을 기호를 돌려준다
        /// ("- ", "- [ ] ", "2. "). 항목이 비어 있으면 기호를 지우고 목록을 끝낸다(clear 가 true, 지울 길이는 clearLength).
        /// 목록이 아니면 null.
        /// </summary>
        public static string ContinueList(string text, int caret, out bool clear, out int clearStart, out int clearLength)
        {
            clear = false; clearStart = 0; clearLength = 0;
            var lineStart = caret == 0 ? 0 : text.LastIndexOf('\n', caret - 1) + 1;
            var lineEnd = text.IndexOf('\n', lineStart);
            if (lineEnd < 0) lineEnd = text.Length;
            if (caret != lineEnd) return null;
            if (InFenceAt(text, lineStart)) return null;
            var line = text.Substring(lineStart, lineEnd - lineStart);
            if (line.EndsWith("\r")) return null;
            var l = ListRe.Match(line);
            if (!l.Success) return null;
            var marker = l.Groups[1].Value + l.Groups[2].Value + l.Groups[3].Value;
            var rest = line.Substring(l.Length);
            var box = BoxRe.Match(rest);
            if (box.Success) rest = rest.Substring(box.Length).TrimStart();
            if (rest.Length == 0)
            {
                clear = true; clearStart = lineStart; clearLength = lineEnd - lineStart;
                return "";
            }
            // 번호 목록은 다음 번호로
            var num = Regex.Match(l.Groups[2].Value, @"^(\d+)([.)])$");
            if (num.Success) marker = l.Groups[1].Value + (long.Parse(num.Groups[1].Value) + 1) + num.Groups[2].Value + l.Groups[3].Value;
            return marker + (box.Success ? "[ ] " : "");
        }
    }
}
