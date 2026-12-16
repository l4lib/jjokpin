namespace JjokPin.Core
{
    /// <summary>화면 색(0xRRGGBB). 시험에서 글자 대비를 확인할 수 있게 화면 코드와 떼어 둔다.</summary>
    public sealed class Palette
    {
        public static readonly string[] ColorNames = { "노랑", "분홍", "하늘", "연두", "보라", "하양" };
        public static readonly int[] NoteBody = { 0xFFF2B6, 0xF9DDE0, 0xDCEBFF, 0xDDF0E4, 0xECE4FF, 0xFFFFFF };
        public static readonly int[] NoteBar = { 0xF5E28D, 0xF1C5CB, 0xBCD5F1, 0xC6E2D0, 0xDBCEF6, 0xE9ECEF };

        public int Surface, SurfaceHover, Border, Line, Text, Muted, BarText, Accent, AccentText, Button;
        public int DarkBody, DarkBar;

        public static readonly Palette Light = new Palette
        {
            Surface = 0xFFFFFF, SurfaceHover = 0xEDF4FB, Border = 0xE4E8EB, Line = 0xE4E8EB, Text = 0x26313D, Muted = 0x4A5563, BarText = 0x525A64,
            Accent = 0x6E93B4, AccentText = 0x202A34, Button = 0xE8EDF1,
        };

        public static readonly Palette Dark = new Palette
        {
            Surface = 0x252E39, SurfaceHover = 0x34404E, Border = 0x536171, Line = 0x3B4857, Text = 0xE7ECF0, Muted = 0xB5C0CB, BarText = 0xB5C0CB,
            Accent = 0x8FB3D4, AccentText = 0x1E2732, Button = 0x3B4857,
            DarkBody = 0x303A47, DarkBar = 0x3B4857,
        };

        /// <summary>WCAG 대비(1~21). 보통 크기 글자는 4.5 이상이어야 한다.</summary>
        public static double Contrast(int a, int b)
        {
            double x = Luminance(a), y = Luminance(b);
            return x > y ? (x + 0.05) / (y + 0.05) : (y + 0.05) / (x + 0.05);
        }

        static double Luminance(int rgb) =>
            0.2126 * Channel(rgb >> 16) + 0.7152 * Channel(rgb >> 8) + 0.0722 * Channel(rgb);

        static double Channel(int value)
        {
            var c = (value & 0xFF) / 255.0;
            return c <= 0.04045 ? c / 12.92 : System.Math.Pow((c + 0.055) / 1.055, 2.4);
        }
    }
}
