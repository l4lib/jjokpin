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
    }

    /// <summary>같은 꾸밈이 이어지는 글자 구간. 꾸밈이 없는 구간은 만들지 않는다.</summary>
    public struct MdRun
    {
        public int Start, Length;
        public MdStyle Style;
        /// <summary>1~3 이면 # 제목 줄, 0 이면 아님.</summary>
        public int Heading;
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
                Mark(styles, at, line.Length, MdStyle.Marker | MdStyle.Code);
                return;
            }
            if (inFence) { Mark(styles, at, line.Length, MdStyle.Code); return; }

            var start = 0;
            var h = HeadingRe.Match(line);
            if (h.Success)
            {
                Mark(styles, at, h.Length, MdStyle.Marker);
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
                    Mark(styles, at, q.Length, MdStyle.Marker);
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
                        Mark(styles, at + start, box.Length, MdStyle.Box | MdStyle.Bold);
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

        static void Inline(string line, int from, int at, MdStyle[] styles)
        {
            if (from >= line.Length) return;
            // 코드는 안쪽을 다른 기호가 해석하지 않는다. 같은 길이의 자리표시 글자로 바꿔 뒤 규칙에서 숨긴다.
            var work = line.ToCharArray();
            foreach (Match m in CodeRe.Matches(line.Substring(from)))
            {
                var tick = m.Groups[1].Length;
                var s = from + m.Index;
                Mark(styles, at + s, tick, MdStyle.Marker | MdStyle.Code);
                Mark(styles, at + s + tick, m.Length - 2 * tick, MdStyle.Code);
                Mark(styles, at + s + m.Length - tick, tick, MdStyle.Marker | MdStyle.Code);
                for (var i = s; i < s + m.Length; i++) work[i] = '\u0001';
            }
            // ***둘 다***: 굵게와 기울임을 한 번에 처리하고, 가려서 아래 규칙이 다시 읽지 않게 한다
            var both = new string(work);
            Pair(BoldItalicRe, both, from, at, styles, MdStyle.Bold | MdStyle.Italic);
            foreach (Match m in BoldItalicRe.Matches(both.Substring(from)))
                for (var i = from + m.Index; i < from + m.Index + m.Length; i++) work[i] = '\u0001';
            var masked = new string(work);
            Pair(BoldRe, masked, from, at, styles, MdStyle.Bold);
            Pair(StrikeRe, masked, from, at, styles, MdStyle.Strike);
            Pair(ItalicStarRe, masked, from, at, styles, MdStyle.Italic);
            Pair(ItalicBarRe, masked, from, at, styles, MdStyle.Italic);
        }

        static void Pair(Regex re, string line, int from, int at, MdStyle[] styles, MdStyle style)
        {
            foreach (Match m in re.Matches(line.Substring(from)))
            {
                var mark = m.Groups[1].Length;
                var s = from + m.Index;
                Mark(styles, at + s, mark, MdStyle.Marker);
                Mark(styles, at + s + mark, m.Length - 2 * mark, style);
                Mark(styles, at + s + m.Length - mark, mark, MdStyle.Marker);
            }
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

        /// <summary>index 위치의 글자가 체크 칸([ ] 또는 [x])이면 그 칸이 시작하는 위치, 아니면 -1.</summary>
        public static int CheckboxAt(string text, int index)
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
            if (!box.Success) return -1;
            var start = lineStart + q + l.Length;
            return index >= start && index < start + box.Length ? start : -1;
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
