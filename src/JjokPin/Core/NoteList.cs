using System;
using System.Linq;

namespace JjokPin.Core
{
    /// <summary>목록과 창 이름에 글을 보여 줄 메모. Plain: 잠그지 않은 메모. All: 풀려 있는 모든 메모. None: 없음.</summary>
    public enum Reveal { Plain, All, None }

    /// <summary>노트 목록에 보여 줄 제목·미리보기·시각과 검색.</summary>
    public static class NoteList
    {
        static string[] Lines(string text) =>
            text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();

        static string Cut(string s, int max) => s.Length > max ? s.Substring(0, max) + "…" : s;

        public static string Title(string text)
        {
            var lines = Lines(text);
            return lines.Length == 0 ? "빈 메모" : Cut(Markdown.Plain(lines[0]), 80);
        }

        public static string Preview(string text) => Cut(string.Join(" · ", Lines(text).Skip(1).Take(3).Select(l => l.TrimStart('•', ' '))), 120);

        public static bool Matches(string text, string query) =>
            string.IsNullOrWhiteSpace(query) || text.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;

        public const string LockedName = "잠긴 메모", UnfinishedName = "아직 잠그지 못한 메모", UnfinishedNotice = "이 메모 파일은 아직 암호화되지 않았습니다.";

        static bool Hide(Note note, Reveal reveal) => reveal == Reveal.None || note.Encrypted && (note.Sealed || reveal != Reveal.All);

        public static string Cover(Note note) => note.Meta.Alias ?? (note.Encrypted ? LockedName : UnfinishedName);

        public static string Title(Note note, Reveal reveal) => Hide(note, reveal) ? Cover(note) : Title(note.Text);

        public static string Preview(Note note, Reveal reveal) => !Hide(note, reveal) ? Preview(note.Text)
            : note.Encrypted ? "글은 암호로 잠겨 있어요." : UnfinishedNotice + " 암호를 넣으면 이어서 잠급니다.";

        public static bool Matches(Note note, string query, Reveal reveal) => Hide(note, reveal) ? Matches(Title(note, reveal), query) : Matches(note.Text, query);

        /// <summary>창 이름. 작업 표시줄과 다른 프로그램에도 보이므로 잠금 메모는 풀려 있어도 글을 넣지 않는다.</summary>
        public static string WindowTitle(Note note, Reveal reveal)
        {
            if (note.Encrypted || reveal == Reveal.None) return Cover(note);
            var line = Lines(note.Text).FirstOrDefault();
            if (line != null) line = System.Text.RegularExpressions.Regex.Replace(line, @"^#{1,6}\s+", ""); // 마크다운 제목 기호는 창 이름에서 뺀다
            return string.IsNullOrEmpty(line) ? "쪽핀" : line.Length > 30 ? line.Substring(0, 30) : line;
        }

        public static string When(DateTime at, DateTime now)
        {
            var clock = at.ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture);
            if (now - at < TimeSpan.FromMinutes(5) && at - now < TimeSpan.FromMinutes(5)) return "방금 전";
            if (at.Date == now.Date) return "오늘 " + clock;
            if (at.Date == now.Date.AddDays(-1)) return "어제 " + clock;
            return at.Year == now.Year ? at.Month + "월 " + at.Day + "일" : at.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
