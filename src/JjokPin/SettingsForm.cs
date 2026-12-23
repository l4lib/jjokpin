using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>설정 창. 좌표는 흰 카드(535x441) 기준 픽셀.</summary>
    sealed class SettingsForm : Form
    {
        readonly TextBox hotkey = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, AccessibleName = "새 메모 단축키" };
        readonly RoundCheck startup = new RoundCheck { Text = "윈도우를 켤 때 쪽핀 실행" };
        readonly Font title = new Font("Malgun Gothic", 16.5f, FontStyle.Bold);
        readonly Font strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        readonly Font body = new Font("Malgun Gothic", 9f);
        readonly Font large = new Font("Malgun Gothic", 12.75f);
        readonly float scale;

        public string Hotkey => hotkey.Text.Replace(" ", "");
        public bool RunAtStartup => startup.Checked;

        int Px(int v) => (int)Math.Round(v * scale);

        public SettingsForm(string currentHotkey, bool runAtStartup, string lockState, Func<Form, string> openLock)
        {
            var p = Theme.P;
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            Text = "쪽핀 설정";
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None;
            FormBorderStyle = FormBorderStyle.None; // 둥근 카드. 닫기는 취소 단추나 Esc
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(Px(535), Px(441));
            Font = body;
            BackColor = Theme.Rgb(p.Surface);
            ForeColor = Theme.Rgb(p.Text);
            DoubleBuffered = true;

            hotkey.Text = currentHotkey.Replace("+", " + "); // 띄어 보여 준다
            startup.Checked = runAtStartup;
            hotkey.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Tab) return;
                e.SuppressKeyPress = true;
                var combo = new HotkeyCombo { Key = (int)e.KeyCode };
                if (e.Control) combo.Modifiers |= HotkeyCombo.Ctrl;
                if (e.Alt) combo.Modifiers |= HotkeyCombo.Alt;
                if (e.Shift) combo.Modifiers |= HotkeyCombo.Shift;
                HotkeyCombo parsed;
                if (HotkeyCombo.TryParse(combo.ToString(), out parsed) && parsed.Key == combo.Key)
                    hotkey.Text = parsed.ToString().Replace("+", " + ");
            };

            var heading = new Label { Text = "기본 설정", Font = title, AutoSize = true, Location = new Point(Px(31), Px(28)) };
            var label = new Label { Text = "새 메모 단축키", Font = strong, ForeColor = Theme.Rgb(p.Muted), AutoSize = true, Location = new Point(Px(32), Px(88)) };
            hotkey.Font = large;
            hotkey.BackColor = Theme.Rgb(p.Surface);
            hotkey.ForeColor = Theme.Rgb(p.Text);
            hotkey.Width = Px(198);
            hotkey.Location = new Point(Px(48), Px(120) + (Px(48) - hotkey.PreferredHeight) / 2);
            var hint = new Label { Text = "칸을 누르고 원하는 키 조합을 입력하세요.", ForeColor = Theme.Rgb(p.Muted), AutoSize = true, Location = new Point(Px(32), Px(184)) };
            startup.Location = new Point(Px(33), Px(230));
            startup.Size = new Size(Px(260), Px(20));
            var lockLabel = new Label { Text = "메모 잠금", Font = strong, ForeColor = Theme.Rgb(p.Muted), AutoSize = true, Location = new Point(Px(32), Px(284)) };
            var lockNow = new Label { Text = lockState, AutoSize = true, Location = new Point(Px(126), Px(286)) };
            var lockChange = MakeButton("바꾸기…", DialogResult.None, 416, p.Button, p.Text);
            lockChange.Top = Px(274);
            lockChange.AccessibleName = "메모 잠금 바꾸기";
            lockChange.Click += (s, e) => lockNow.Text = openLock(this);
            var cancel = MakeButton("취소", DialogResult.Cancel, 326, p.Button, p.Text);
            var ok = MakeButton("확인", DialogResult.OK, 416, p.Accent, p.AccentText);
            Controls.AddRange(new Control[] { heading, label, hotkey, hint, startup, lockLabel, lockNow, lockChange, cancel, ok });
            AcceptButton = ok;
            CancelButton = cancel;
            ResumeLayout(false);
            PerformLayout();
            ActiveControl = startup; // 열자마자 단축키 칸이 선택되지 않게
        }

        RoundButton MakeButton(string text, DialogResult result, int x, int fill, int ink) => new RoundButton
        {
            Text = text, DialogResult = result, Location = new Point(Px(x), Px(376)), Size = new Size(Px(82), Px(38)),
            Fill = fill, Ink = ink, Radius = Px(5),
        };

        // 단축키 칸의 둥근 테두리
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = Shapes.Rounded(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), Px(12)))
            using (var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(Theme.P.Border)))
                e.Graphics.DrawPath(pen, path);
            using (var path = Shapes.Rounded(new RectangleF(Px(32), Px(120), Px(230), Px(48)), Px(5)))
            using (var pen = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : Theme.Rgb(Theme.Dark ? Theme.P.Border : 0xC9D0D6)))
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
            if (disposing) { title.Dispose(); strong.Dispose(); body.Dispose(); large.Dispose(); }
        }
    }
}
