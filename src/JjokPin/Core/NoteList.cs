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
            return lines.Length == 0 ? NewName : Cut(Markdown.Plain(lines[0]), 80);
        }

        public static string Preview(string text) => Cut(string.Join(" · ", Markdown.PlainBelowTitle(text).Take(3).Select(l => l.TrimStart('•', ' '))), 120);

        public static bool Matches(string text, string query) =>
            string.IsNullOrWhiteSpace(query) || text.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;

        public const string NewName = "새 메모", LockedName = "잠긴 메모", UnfinishedName = "아직 잠그지 못한 메모", UnfinishedNotice = "이 메모 파일은 아직 암호화되지 않았습니다.";

        static bool Hide(Note note, Reveal reveal) => reveal == Reveal.None || note.Encrypted && (note.Sealed || reveal != Reveal.All);

        public static string Cover(Note note) => note.Meta.Alias ?? (note.Encrypted ? LockedName : UnfinishedName);

        // 따로 정한 제목이 있으면 그것, 없으면 첫 줄
        static string Name(Note note) => note.Title ?? Title(note.Text);

        public static string Title(Note note, Reveal reveal) => Hide(note, reveal) ? Cover(note) : Name(note);

        /// <summary>메모 창 위쪽 바에 보일 제목. shut 은 글을 가린 메모.</summary>
        public static string Heading(Note note, bool shut) => shut || note.Sealed ? Cover(note) : Name(note);

        public static string Preview(Note note, Reveal reveal) => !Hide(note, reveal) ? Preview(note.Text)
            : note.Sealed ? "글은 암호로 잠겨 있어요."
            : note.Encrypted ? "잠금을 풀어 둔 메모예요." : UnfinishedNotice + " 암호를 넣으면 이어서 잠급니다.";

        public static bool Matches(Note note, string query, Reveal reveal) => Hide(note, reveal) ? Matches(Title(note, reveal), query) : Matches(note.Text, query) || note.Title != null && Matches(note.Title, query);

        /// <summary>창 이름. 작업 표시줄과 다른 프로그램에도 보이므로 잠금 메모는 풀려 있어도 글을 넣지 않는다.</summary>
        public static string WindowTitle(Note note, Reveal reveal) => note.Encrypted || reveal == Reveal.None ? Cover(note) : Name(note);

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
