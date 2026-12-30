using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>설정 창. 좌표는 흰 카드(535x372) 기준 픽셀.</summary>
    sealed class SettingsForm : Form
    {
        readonly RoundCheck startup = new RoundCheck { Text = "윈도우를 켤 때 쪽핀 실행" };
        readonly Font title = new Font("Malgun Gothic", 16.5f, FontStyle.Bold);
        readonly Font strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        readonly Font body = new Font("Malgun Gothic", 9f);
        readonly float scale;

        public bool RunAtStartup => startup.Checked;

        int Px(int v) => (int)Math.Round(v * scale);

        public SettingsForm(bool runAtStartup, string hotkeys, Func<Form, string> openHotkeys, string lockState, Func<Form, string> openLock)
        {
            var p = Theme.P;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Text = "쪽핀 설정";
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; // 둥근 카드. 닫기는 취소 단추나 Esc
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(535), Px(372));
            Font = body;
            BackColor = Theme.Rgb(p.Surface);
            ForeColor = Theme.Rgb(p.Text);
            DoubleBuffered = true;

            startup.Checked = runAtStartup;

            var heading = new Label { Text = "기본 설정", Font = title, AutoSize = true, Location = new Point(Px(31), Px(28)) };
            startup.Location = new Point(Px(33), Px(88));
            startup.Size = new Size(Px(260), Px(20));
            // 이름, 지금 값, 바꾸기 단추
            void Row(string name, string value, int y, Func<Form, string> open)
            {
                var state = new Label { Text = value, AutoEllipsis = true, Location = new Point(Px(126), Px(y + 2)), Size = new Size(Px(280), Px(20)) };
                var change = MakeButton("바꾸기…", DialogResult.None, 416, p.Button, p.Text);
                change.Top = Px(y - 10);
                change.AccessibleName = name + " 바꾸기";
                change.Click += (s, e) => state.Text = open(this);
                Controls.AddRange(new Control[] { new Label { Text = name, Font = strong, ForeColor = Theme.Rgb(p.Muted), AutoSize = true, Location = new Point(Px(32), Px(y)) }, state, change });
            }
            Row("단축키", hotkeys, 150, openHotkeys);
            Row("메모 잠금", lockState, 212, openLock);
            var cancel = MakeButton("취소", DialogResult.Cancel, 326, p.Button, p.Text);
            var ok = MakeButton("확인", DialogResult.OK, 416, p.Accent, p.AccentText);
            Controls.AddRange(new Control[] { heading, startup, cancel, ok });
            AcceptButton = ok;
            CancelButton = cancel;
            ResumeLayout(false);
            PerformLayout();
            ActiveControl = startup;
        }

        RoundButton MakeButton(string text, DialogResult result, int x, int fill, int ink) => new RoundButton
        {
            Text = text, DialogResult = result, Location = new Point(Px(x), Px(307)), Size = new Size(Px(82), Px(38)),
            Fill = fill, Ink = ink, Radius = Px(5),
        };

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Px(12)))
            using (var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(Theme.P.Border)))
                e.Graphics.DrawPath(pen, path);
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

        // 제목 줄이 없으므로 빈 곳을 끌어 옮긴다
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x84 && (int)m.Result == 1) m.Result = (IntPtr)2;
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { title.Dispose(); strong.Dispose(); body.Dispose(); }
        }
    }
}
