using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>메모에 쓸 글꼴. 저장한 글꼴이 이 PC 에 없으면 기본 글꼴로 보여 주고 설정은 그대로 둔다.</summary>
    static class Fonts
    {
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr obj);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int GetGlyphIndices(IntPtr dc, string text, int count, ushort[] glyphs, int flags);

        public static Font Make(string family, float size, bool bold)
        {
            try
            {
                var f = new FontFamily(family); // Font 가 계속 쓰므로 해제하지 않는다
                var style = bold ? FontStyle.Bold : FontStyle.Regular;
                return new Font(f, size, f.IsStyleAvailable(style) ? style : FontStyle.Regular);
            }
            catch (ArgumentException)
            {
                return new Font(Settings.DefaultFontFamily, size, bold ? FontStyle.Bold : FontStyle.Regular);
            }
        }

        // 한글이 없는 글꼴은 메모에서 네모로 보이므로 목록에서 뺀다
        static bool HasHangul(FontFamily family)
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero))
            using (var font = new Font(family, 10f))
            {
                var handle = font.ToHfont();
                var dc = g.GetHdc();
                try
                {
                    var old = SelectObject(dc, handle);
                    var glyphs = new ushort[1];
                    var ok = GetGlyphIndices(dc, "가", 1, glyphs, 1) == 1 && glyphs[0] != 0xFFFF;
                    SelectObject(dc, old);
                    return ok;
                }
                finally { g.ReleaseHdc(dc); DeleteObject(handle); }
            }
        }

        /// <summary>목록에 보일 이름. 기본 글꼴은 영어 윈도우에서도 한글 이름으로 쓴다.</summary>
        public static string Shown(string name) => name == Settings.DefaultFontFamily ? "맑은 고딕" : name;

        /// <summary>고를 수 있는 글꼴: 화면에 보일 이름과 저장할 영어 이름.</summary>
        public static List<KeyValuePair<string, string>> Choices()
        {
            using (var installed = new InstalledFontCollection())
                return installed.Families
                    .Where(f => !f.Name.StartsWith("@") && f.IsStyleAvailable(FontStyle.Regular) && HasHangul(f))
                    .Select(f => new KeyValuePair<string, string>(Shown(f.GetName(1042)), f.GetName(1033)))
                    .ToList();
        }
    }
}
