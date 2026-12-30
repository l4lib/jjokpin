using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JjokPin
{
    static class Shapes
    {
        public static GraphicsPath Rounded(RectangleF r, float radius)
        {
            var d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        /// <summary>창 모서리를 둥글게. 윈도우 11 은 시스템이 매끈하게 그리고, 그 전 버전은 창을 잘라 낸다.</summary>
        public static void Round(Control window, int radius)
        {
            if (window.Width < 1 || window.Height < 1) return;
            if (Environment.OSVersion.Version.Build >= 22000) { Theme.RoundCorners(window.Handle); return; }
            var old = window.Region;
            using (var path = Rounded(new RectangleF(0, 0, window.Width, window.Height), radius))
                window.Region = new Region(path);
            old?.Dispose();
        }
    }

    /// <summary>마우스를 창으로 넘기는 판. 빈 곳을 끌어 옮기거나 가장자리에서 크기를 바꿀 수 있게 한다.</summary>
    class PassThroughPanel : Panel
    {
        public PassThroughPanel() { DoubleBuffered = true; ResizeRedraw = true; }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x84) { m.Result = (IntPtr)(-1); return; } // WM_NCHITTEST -> HTTRANSPARENT
            base.WndProc(ref m);
        }
    }

    enum Glyph { Pin, More, Close }

    /// <summary>위쪽 바의 단추. 글꼴에 따라 달라지지 않게 그림을 직접 그린다(좌표는 100% 기준 픽셀).</summary>
    sealed class GlyphButton : Button
    {
        readonly Glyph glyph;
        bool hover;
        public bool Active;
        public Color Ink, Soft;

        public GlyphButton(Glyph glyph, string name)
        {
            this.glyph = glyph;
            AccessibleName = name;
            TabStop = false;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            Margin = Padding.Empty;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var unit = Math.Min(Width, Height) / 28f;
            g.TranslateTransform(Width / 2f, Height / 2f);
            g.ScaleTransform(unit, unit);
            if (hover)
                using (var back = new SolidBrush(Color.FromArgb(30, Ink)))
                using (var path = Shapes.Rounded(new RectangleF(-13, -12, 26, 24), 5))
                    g.FillPath(back, path);
            var color = glyph == Glyph.Pin ? Ink : Soft;
            using (var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            using (var brush = new SolidBrush(color))
            {
                if (glyph == Glyph.Close)
                {
                    g.DrawLine(pen, -4.5f, -4.5f, 4.5f, 4.5f);
                    g.DrawLine(pen, -4.5f, 4.5f, 4.5f, -4.5f);
                }
                else if (glyph == Glyph.More)
                {
                    for (var x = -5; x <= 5; x += 5) g.FillEllipse(brush, x - 1.2f, -1.2f, 2.4f, 2.4f);
                }
                else
                {
                    // 📌 모양: 기울어진 압정. 고정하면 속을 채우고, 아니면 테두리만
                    g.RotateTransform(45);
                    using (var pinPath = new GraphicsPath())
                    {
                        pinPath.AddPolygon(new[]
                        {
                            new PointF(-4.5f, -8), new PointF(4.5f, -8), new PointF(4.5f, -6), new PointF(3, -5.5f),
                            new PointF(3.5f, -1), new PointF(6.5f, 1), new PointF(6.5f, 3), new PointF(-6.5f, 3),
                            new PointF(-6.5f, 1), new PointF(-3.5f, -1), new PointF(-3, -5.5f), new PointF(-4.5f, -6),
                        });
                        if (Active) g.FillPath(brush, pinPath);
                        g.DrawPath(pen, pinPath);
                    }
                    g.DrawLine(pen, 0, 3, 0, 9);
                }
            }
        }
    }

    /// <summary>설정 창의 체크 상자(18px 둥근 상자).</summary>
    sealed class RoundCheck : CheckBox
    {
        /// <summary>글자가 시작하는 자리(0 이면 네모 크기에 맞춰 정한다).</summary>
        public int TextAt;

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var high = SystemInformation.HighContrast;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var side = Height - 2f;
            using (var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, side, side), side / 6))
            using (var edge = new Pen(high ? SystemColors.WindowText : Theme.Rgb(0x8B9BAA), Focused && ShowFocusCues ? 2 : 1))
                g.DrawPath(edge, path);
            if (Checked)
                using (var tick = new Pen(high ? SystemColors.WindowText : Theme.Rgb(0x5187AE), side / 7))
                    g.DrawLines(tick, new[] { new PointF(side * .24f, side * .52f), new PointF(side * .48f, side * .76f), new PointF(side * .94f, side * .2f) });
            TextRenderer.DrawText(g, Text, Font, new Rectangle(TextAt > 0 ? TextAt : (int)(side * 1.75f), 0, Width - (TextAt > 0 ? TextAt : (int)(side * 1.75f)), Height), Enabled || high ? ForeColor : Theme.Rgb(Theme.P.Muted),
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.NoPadding);
        }
    }

    /// <summary>설정 창의 둥근 단추.</summary>
    sealed class RoundButton : Button
    {
        public int Fill, Ink, Radius;

        public RoundButton()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var high = SystemInformation.HighContrast;
            g.Clear(Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Radius))
            {
                using (var b = new SolidBrush(high ? SystemColors.Control : Theme.Rgb(Fill))) g.FillPath(b, path);
                if (high || (Focused && ShowFocusCues))
                    using (var pen = new Pen(high ? SystemColors.ControlText : Theme.Rgb(Theme.P.Text), Focused ? 2 : 1))
                        g.DrawPath(pen, path);
            }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, high ? SystemColors.ControlText : Theme.Rgb(Ink),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }
}
