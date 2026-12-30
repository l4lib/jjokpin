using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Linq;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>지금 테마의 색과, 그 색으로 그리는 도구.</summary>
    static class Theme
    {
        public static bool Dark;
        public static Palette P => SystemInformation.HighContrast ? HighContrast() : Dark ? Palette.Dark : Palette.Light;

        // 윈도우 고대비 모드에서는 사용자가 고른 시스템 색만 쓴다
        static Palette HighContrast() => new Palette
        {
            Surface = SystemColors.Window.ToArgb(), SurfaceHover = SystemColors.Highlight.ToArgb(),
            Border = SystemColors.WindowText.ToArgb(), Line = SystemColors.WindowText.ToArgb(), Text = SystemColors.WindowText.ToArgb(),
            Muted = SystemColors.WindowText.ToArgb(), BarText = SystemColors.ControlText.ToArgb(),
            Accent = SystemColors.WindowText.ToArgb(), AccentText = SystemColors.Window.ToArgb(), Button = SystemColors.Control.ToArgb(),
        };

        public static Color Rgb(int rgb) => Color.FromArgb(unchecked((int)0xFF000000) | rgb);

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);

        /// <summary>윈도우 11 의 둥근 모서리. 그 전 버전에서는 아무 일도 하지 않는다.</summary>
        public static void RoundCorners(IntPtr hwnd)
        {
            var round = 2;
            DwmSetWindowAttribute(hwnd, 33, ref round, 4);
        }

        public static void ScrollBars(Control c) => SetWindowTheme(c.Handle, Dark ? "DarkMode_Explorer" : "Explorer", null);

        /// <summary>메뉴의 색 견본, 선택 동그라미, 체크 표시.</summary>
        public static Bitmap Swatch(int width, int height, int rgb, bool selected)
        {
            var image = new Bitmap(width, height);
            using (var g = Graphics.FromImage(image))
            using (var fill = new SolidBrush(Rgb(rgb)))
            using (var edge = new Pen(Rgb(selected ? P.Text : 0xD4D9DD), selected ? 2 : 1))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var path = Shapes.Rounded(new RectangleF(1, 1, width - 3, height - 3), height / 5f))
                {
                    g.FillPath(fill, path);
                    g.DrawPath(edge, path);
                }
                // 견본은 늘 밝은 색이라 어두운 표시가 보인다
                if (selected) Tick(g, new Rectangle((width - height) / 2, 0, height, height), Palette.Light.Text);
            }
            return image;
        }

        public static Bitmap Radio(int size, bool selected)
        {
            var image = new Bitmap(size, size);
            using (var g = Graphics.FromImage(image))
            using (var pen = new Pen(Rgb(selected ? P.Accent : 0x8C9AAA), Math.Max(1f, size / 12f)))
            using (var fill = new SolidBrush(Rgb(P.Accent)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.DrawEllipse(pen, size * 0.08f, size * 0.08f, size * 0.84f, size * 0.84f);
                if (selected) g.FillEllipse(fill, size * 0.28f, size * 0.28f, size * 0.44f, size * 0.44f);
            }
            return image;
        }

        /// <summary>트레이 메뉴의 작은 그림(16 x 16 좌표).</summary>
        public static Bitmap Sign(MenuSign sign)
        {
            var size = Menus.S(16);
            var image = new Bitmap(size, size);
            using (var g = Graphics.FromImage(image))
            using (var pen = new Pen(Rgb(P.Text), 1.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var fill = new SolidBrush(Rgb(P.Text)))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.ScaleTransform(size / 16f, size / 16f);
                switch (sign)
                {
                    case MenuSign.New:
                        g.DrawLine(pen, 8, 3, 8, 13);
                        g.DrawLine(pen, 3, 8, 13, 8);
                        break;
                    case MenuSign.List:
                        for (var y = 4; y <= 12; y += 4) { g.FillEllipse(fill, 2, y - 1, 2, 2); g.DrawLine(pen, 6.5f, y, 13.5f, y); }
                        break;
                    case MenuSign.Lock:
                        using (var body = Shapes.Rounded(new RectangleF(3, 7, 10, 7), 1.5f)) g.DrawPath(pen, body);
                        g.DrawArc(pen, 5, 2, 6, 7, 180, 180);
                        g.DrawLine(pen, 5, 5.5f, 5, 7);
                        g.DrawLine(pen, 11, 5.5f, 11, 7);
                        break;
                    case MenuSign.Settings:
                        foreach (var (y, x) in new[] { (4f, 10f), (8f, 5f), (12f, 9f) })
                        {
                            g.DrawLine(pen, 2, y, x - 1.8f, y);
                            g.DrawLine(pen, x + 1.8f, y, 14, y);
                            g.DrawEllipse(pen, x - 1.8f, y - 1.8f, 3.6f, 3.6f);
                        }
                        break;
                }
            }
            return image;
        }

        static void Tick(Graphics g, Rectangle r, int rgb)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Rgb(rgb), Math.Max(1.6f, r.Width / 7f)))
                g.DrawLines(pen, new[]
                {
                    new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f),
                    new PointF(r.X + r.Width * 0.43f, r.Y + r.Height * 0.72f),
                    new PointF(r.X + r.Width * 0.78f, r.Y + r.Height * 0.3f),
                });
        }
    }

    enum MenuSign { New, List, Lock, Settings }

    /// <summary>메뉴 안의 가로 자리(메뉴 왼쪽 끝에서, 배율 100% 기준 픽셀). 글자 자리를 윈폼에 맡기지 않고 여기서 정한다.</summary>
    sealed class MenuLayout
    {
        public int Text, Heading, Image, Mark, Value; // Value 가 음수면 메뉴 오른쪽 끝에서 잰다
        /// <summary>위아래 여백, 강조 칸·구분선의 좌우 여백, 구분선 칸 높이.</summary>
        public int Pad = 8, Highlight = 15, Line = 13, Separator = 7;
    }

    /// <summary>메뉴 항목 오른쪽에 흐리게 보여 주는 지금 값.</summary>
    sealed class MenuValue
    {
        public string Text = "";
        public override string ToString() => Text;
    }

    /// <summary>메뉴 맨 윗줄의 상태 점.</summary>
    sealed class StatusDot { public bool Locked; }

    sealed class ThemeRenderer : ToolStripProfessionalRenderer
    {
        static void Fill(Graphics g, int rgb, Rectangle r)
        {
            using (var b = new SolidBrush(Theme.Rgb(rgb))) g.FillRectangle(b, r);
        }

        static bool OnHighlight(ToolStripItem item) => SystemInformation.HighContrast && item.Selected && item.Enabled;

        // 제목 항목은 윈폼이 두는 자리가 메뉴마다 달라 바탕을 칠할 때 정해진 자리에 직접 쓴다
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            Fill(e.Graphics, Theme.P.Surface, e.AffectedBounds);
            var layout = e.ToolStrip.Tag as MenuLayout;
            if (layout == null) return;
            foreach (ToolStripItem item in e.ToolStrip.Items)
                if (item is ToolStripLabel && item.Available)
                {
                    Draw(e.Graphics, item.Text, item.Font, new Rectangle(Menus.S(layout.Heading), item.Bounds.Y, e.ToolStrip.Width, item.Height), Theme.Rgb(Theme.P.Text));
                    if (!(item.Tag is StatusDot dot)) continue;
                    e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                    var side = Menus.S(8);
                    using (var fill = new SolidBrush(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(dot.Locked ? 0x8B9BAA : 0x4C9A6A)))
                        e.Graphics.FillEllipse(fill, Menus.S(layout.Image) + (Menus.S(16) - side) / 2f, item.Bounds.Y + (item.Height - side) / 2f, side, side);
                }
        }

        static void Draw(Graphics g, string text, Font font, Rectangle r, Color color) =>
            TextRenderer.DrawText(g, text, font, r, color,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(Theme.Rgb(Theme.P.Border)))
            using (var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, e.ToolStrip.Width - 1.5f, e.ToolStrip.Height - 1.5f), Menus.S(Menus.Radius)))
                e.Graphics.DrawPath(pen, path);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var on = "checked".Equals(e.Item.Tag) || (e.Item.Selected && e.Item.Enabled);
            Fill(e.Graphics, Theme.P.Surface, new Rectangle(Point.Empty, e.Item.Size));
            if (!on) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            var inset = (e.ToolStrip.Tag as MenuLayout)?.Highlight ?? 15;
            var left = Menus.S(inset) - e.Item.Bounds.X;
            using (var b = new SolidBrush(Theme.Rgb(Theme.P.SurfaceHover)))
            using (var path = Shapes.Rounded(new RectangleF(left, 0, e.ToolStrip.Width - Menus.S(inset) * 2, e.Item.Height), Menus.S(4)))
                e.Graphics.FillPath(b, path);
        }

        static MenuLayout Layout(ToolStripItem item) => item.Owner?.Tag as MenuLayout;

        // 색 견본과 선택 동그라미를 정해진 자리에 그린다
        protected override void OnRenderItemImage(ToolStripItemImageRenderEventArgs e)
        {
            var layout = Layout(e.Item);
            if (e.Image != null && layout != null)
                e.Graphics.DrawImage(e.Image, Menus.S(layout.Image) - e.Item.Bounds.X, (e.Item.Height - e.Image.Height) / 2, e.Image.Width, e.Image.Height);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            var edge = (e.ToolStrip.Tag as MenuLayout)?.Line ?? 13;
            var inset = Menus.S(edge) - e.Item.Bounds.X;
            using (var pen = new Pen(Theme.Rgb(Theme.P.Line)))
                e.Graphics.DrawLine(pen, inset, e.Item.Height / 2, e.ToolStrip.Width - Menus.S(edge) - e.Item.Bounds.X, e.Item.Height / 2);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            var color = OnHighlight(e.Item) ? SystemColors.HighlightText
                : Theme.Rgb(e.Item is ToolStripLabel || e.Item.Enabled ? Theme.P.Text : Theme.P.Muted);
            if (e.Item is ToolStripLabel && e.ToolStrip.Tag is MenuLayout) return;
            var layout = Layout(e.Item);
            if (layout == null) { e.TextColor = color; base.OnRenderItemText(e); return; }
            // 윈폼은 글자와 ✓ 를 따로 한 번씩 그리게 한다
            var mark = e.Text != e.Item.Text;
            var x = Menus.S(layout.Text) - e.Item.Bounds.X;
            // ✓ 와 현재 값은 잰 너비에 기대지 않고 정해진 칸에 맞춰 쓴다
            const TextFormatFlags fixedCell = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
            if (mark) // ✓ 는 화살표와 같은 세로줄에 가운데를 맞춘다
            {
                var cell = new Rectangle(Menus.S(layout.Mark) - e.Item.Bounds.X - Menus.S(12), 0, Menus.S(24), e.Item.Height);
                TextRenderer.DrawText(e.Graphics, e.Text, e.TextFont, cell, color, fixedCell | TextFormatFlags.HorizontalCenter);
                return;
            }
            if (e.Item.Tag is MenuValue value)
            {
                var soft = OnHighlight(e.Item) ? color : Theme.Dark || SystemInformation.HighContrast ? Theme.Rgb(Theme.P.Muted) : Theme.Rgb(0x87919C);
                var cell = new Rectangle(0, 0, (layout.Value < 0 ? e.ToolStrip.Width : 0) + Menus.S(layout.Value) - e.Item.Bounds.X, e.Item.Height);
                TextRenderer.DrawText(e.Graphics, value.Text, Menus.Small, cell, soft, fixedCell | TextFormatFlags.Right);
            }
            Draw(e.Graphics, e.Text, e.TextFont, new Rectangle(x, 0, Math.Max(1, e.Item.Width - x), e.Item.Height), color);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            var layout = Layout(e.Item);
            if (layout == null) { base.OnRenderArrow(e); return; }
            var x = Menus.S(layout.Mark) - e.Item.Bounds.X - Menus.S(2);
            var y = e.Item.Height / 2f;
            var w = Menus.S(4);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var pen = new Pen(OnHighlight(e.Item) ? SystemColors.HighlightText : Theme.Rgb(Theme.P.Muted), Menus.Scale * 1.3f))
                e.Graphics.DrawLines(pen, new[] { new PointF(x, y - w), new PointF(x + w, y), new PointF(x, y + w) });
        }
    }

    /// <summary>하위 메뉴가 뜰 자리를 정할 수 있는 항목. 화면을 벗어나면 윈도우가 정한 자리를 쓴다.</summary>
    sealed class PlacedMenuItem : ToolStripMenuItem
    {
        readonly Func<Point> at;

        public PlacedMenuItem(string text, Func<Point> at) : base(text)
        {
            this.at = at;
            Font = Menus.Regular;
        }

        protected override Point DropDownLocation
        {
            get
            {
                var wanted = new Rectangle(at(), DropDown.Size);
                return Screen.FromPoint(wanted.Location).WorkingArea.Contains(wanted) ? wanted.Location : base.DropDownLocation;
            }
        }
    }

    /// <summary>쪽핀 모양의 메뉴: 둥근 흰 상자, 넉넉한 여백.</summary>
    static class Menus
    {
        public const int Radius = 8;
        public static Font Regular => Normal;
        public static readonly float Scale = SystemScale();
        public static int S(int value) => (int)Math.Round(value * Scale);

        static float SystemScale()
        {
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) return g.DpiX / 96f;
        }

        static readonly Font Normal = new Font("Malgun Gothic", 10.5f);
        public static readonly Font Small = new Font("Malgun Gothic", 9.75f);
        public static readonly Font Bold = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);

        public static ToolStripMenuItem Item(string text, EventHandler click = null, bool bold = false) =>
            new ToolStripMenuItem(text, null, click) { Font = bold ? Bold : Normal, Padding = new Padding(8, 5, 8, 5) };

        public static ToolStripLabel Heading(string text) =>
            new ToolStripLabel(text) { Font = Bold, Padding = new Padding(8, 4, 8, 6), TextAlign = ContentAlignment.MiddleLeft };

        // 메뉴 크기를 정해진 값으로 고정한다. 다만 글꼴이 커서 넘치면 그만큼 넓고 높게 만든다
        static void Fit(ToolStripDropDownMenu menu, int width, int row)
        {
            var layout = (MenuLayout)menu.Tag;
            foreach (ToolStripItem item in menu.Items)
            {
                if (item is ToolStripSeparator || !item.Available) continue;
                var text = TextRenderer.MeasureText(item.Text, item.Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
                var value = layout.Value < 0 && item.Tag is MenuValue v && v.Text.Length > 0 ? TextRenderer.MeasureText(v.Text, Small, Size.Empty, TextFormatFlags.NoPadding).Width + S(24) : 0;
                width = Math.Max(width, S(item is ToolStripLabel ? layout.Heading : layout.Text) + text.Width + value + S(24));
                row = Math.Max(row, text.Height + S(2));
            }
            // 윈폼은 위아래 여백을 지키지 않아 첫 항목과 끝 항목의 바깥 여백으로 준다
            var height = 0;
            var shown = menu.Items.Cast<ToolStripItem>().Where(i => i.Available).ToList();
            for (var i = 0; i < menu.Items.Count; i++)
            {
                var item = menu.Items[i];
                // 메뉴가 스스로 위에 3px 를 더 두므로 그만큼 아래로 옮긴다
                item.Margin = new Padding(0, item == shown[0] ? S(layout.Pad - 3) : 0, 0, item == shown[shown.Count - 1] ? S(layout.Pad + 3) : 0);
                item.AutoSize = false;
                item.Size = new Size(width - 4,
                    item is ToolStripSeparator ? S(layout.Separator) : item is ToolStripLabel ? row * 6 / 5 : row);
                if (item.Available) height += item.Height + item.Margin.Vertical;
            }
            menu.AutoSize = false;
            menu.MinimumSize = new Size(width, height);
            menu.Size = new Size(width, height);
        }

        static readonly System.Collections.Generic.Dictionary<ToolStripDropDownMenu, Action> refit = new System.Collections.Generic.Dictionary<ToolStripDropDownMenu, Action>();

        /// <summary>보이는 항목을 바꾼 뒤 부른다. 열리기 전에 크기를 맞춰 두어야 화면 끝에서 자리가 어긋나지 않는다.</summary>
        public static void Refit(ToolStripDropDownMenu menu) => refit[menu]();

        public static void Style(ToolStripDropDownMenu menu, int width, int row, bool images, MenuLayout layout)
        {
            menu.Tag = layout;
            menu.ShowImageMargin = images;
            menu.ShowCheckMargin = false;
            menu.Font = Normal;
            menu.Padding = new Padding(2, 0, 2, 0);
            menu.MinimumSize = new Size(width, 0);
            menu.DropShadowEnabled = true;
            refit[menu] = () => Fit(menu, width, row);
            menu.Disposed += (s, e) => refit.Remove(menu);
            menu.Opening += (s, e) => Fit(menu, width, row);
            menu.Opened += (s, e) => Shapes.Round(menu, S(Radius));
        }
    }
}
