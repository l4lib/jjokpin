using System;
using System.Linq;

namespace JjokPin.Core
{
    /// <summary>노트 목록에 보여 줄 제목·미리보기·시각과 검색.</summary>
    public static class NoteList
    {
        static string[] Lines(string text) =>
            text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim()).Where(l => l.Length > 0).ToArray();

        static string Cut(string s, int max) => s.Length > max ? s.Substring(0, max) + "…" : s;

        public static string Title(string text)
        {
            var lines = Lines(text);
            return lines.Length == 0 ? "빈 메모" : Cut(lines[0], 80);
        }

        public static string Preview(string text) => Cut(string.Join(" · ", Lines(text).Skip(1).Take(3).Select(l => l.TrimStart('•', ' '))), 120);

        public static bool Matches(string text, string query) =>
            string.IsNullOrWhiteSpace(query) || text.IndexOf(query.Trim(), StringComparison.CurrentCultureIgnoreCase) >= 0;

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
