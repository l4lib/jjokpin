using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace JjokPin
{
    /// <summary>제목 줄 없는 둥근 카드 창. 빈 곳을 끌어 옮기고, 좌표는 배율 100% 기준.</summary>
    class CardForm : Form
    {
        protected static int Px(int v) => Menus.S(v);
        internal static Color Ink => Theme.Rgb(Theme.P.Text);
        internal static Color Muted => Theme.Rgb(Theme.P.Muted);
        internal static Color Edge => SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(Theme.Dark ? Theme.P.Border : 0xC9D0D6);

        static readonly Font Body = new Font("Malgun Gothic", 9f);

        /// <summary>안내 글을 이 폭에 쓸 때의 높이. 글꼴과 제목 길이에 따라 줄이 늘어난다. 폭과 높이는 배율 100% 로 센다.</summary>
        protected static int TextHeight(string text, int width) =>
            (int)Math.Ceiling(TextRenderer.MeasureText(text, Body, new Size(Px(width), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height / Menus.Scale);

        protected CardForm(string title, int width, int height)
        {
            Text = title;
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterScreen;
            // 배율이 커서 화면보다 커지면 화면에 맞춘다
            var area = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(Px(width), area.Width), Math.Min(Px(height), area.Height));
            Font = Body;
            BackColor = Theme.Rgb(Theme.P.Surface);
            ForeColor = Ink;
            DoubleBuffered = true;
            KeyPreview = true;
        }

        /// <summary>글자 왼쪽과 기준선 좌표에 맞춰 쓴다. 글꼴마다 다른 윗부분 높이를 빼서 자리를 잡는다.</summary>
        internal static void DrawAt(Graphics g, string text, Font font, int x, int baseline, Color color)
        {
            var family = font.FontFamily;
            var ascent = font.SizeInPoints * g.DpiY / 72f * family.GetCellAscent(font.Style) / family.GetEmHeight(font.Style);
            TextRenderer.DrawText(g, text, font, new Point(Px(x), Px(baseline) - (int)Math.Round(ascent)), color,
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
        }

        protected RoundButton MakeButton(string text, DialogResult result, int x, int y, int width, int fill, int ink)
        {
            var button = new RoundButton
            {
                Text = text, DialogResult = result, Location = new Point(x, y), Size = new Size(Px(width), Px(38)), Fill = fill, Ink = ink, Radius = Px(5),
            };
            Controls.Add(button);
            return button;
        }

        internal static void DrawBox(Graphics g, Rectangle r, Color color, int radius)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Shapes.Rounded(new RectangleF(r.X + 0.5f, r.Y + 0.5f, r.Width - 1.5f, r.Height - 1.5f), Px(radius)))
            using (var pen = new Pen(color))
                g.DrawPath(pen, path);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawBox(e.Graphics, ClientRectangle, SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(Theme.P.Border), 12);
        }

        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ClassStyle |= 0x20000; return p; } // 그림자
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Shapes.Round(this, Px(12));
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && (int)m.Result == 1) m.Result = (IntPtr)2;
        }
    }
}
