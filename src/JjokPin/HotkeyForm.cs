using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>단축키를 정하고 지우는 창. 맞지 않는 것이 있으면 닫지 않고 이유를 보여 준다.</summary>
    sealed class HotkeyForm : CardForm
    {
        const string None = "없음";
        const int Top0 = 96, Step = 46;

        [DllImport("user32.dll")] static extern short GetKeyState(int key);

        readonly string[] before;
        readonly TextBox[] boxes;
        readonly Label error;
        readonly Font heading = new Font("Malgun Gothic", 16.5f, FontStyle.Bold), strong = new Font("Malgun Gothic", 9.75f, FontStyle.Bold), large = new Font("Malgun Gothic", 11.25f);

        /// <summary>Settings.HotkeyNames 와 같은 순서. 없으면 빈 글.</summary>
        public string[] Hotkeys => boxes.Select(b => (string)b.Tag).ToArray();

        /// <param name="free">다른 프로그램이나 윈도우가 쓰고 있지 않은 조합인지.</param>
        public HotkeyForm(string[] hotkeys, Func<HotkeyCombo, bool> free) : base("쪽핀 단축키", 535, 440)
        {
            before = hotkeys;
            ShowInTaskbar = false;
            boxes = hotkeys.Select((h, i) =>
            {
                var name = Settings.HotkeyNames[i];
                var y = Top0 + i * Step;
                Controls.Add(new Label { Text = name, Font = strong, ForeColor = Muted, AutoSize = true, Location = new Point(Px(32), Px(y + 10)) });
                var box = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, Font = large, BackColor = BackColor, Width = Px(232), AccessibleName = name + " 단축키" };
                box.Location = new Point(Px(154), Px(y) + (Px(38) - box.PreferredHeight) / 2);
                box.KeyDown += (s, e) => Press(box, e);
                box.KeyUp += (s, e) => Released(e);
                box.Enter += (s, e) => { error.Text = ""; Invalidate(); };
                box.Leave += (s, e) => Invalidate();
                Set(box, h);
                Controls.Add(box);
                var clear = MakeButton("지우기", DialogResult.None, Px(427), Px(y), 76, Theme.P.Button, Theme.P.Text);
                clear.AccessibleName = name + " 단축키 지우기";
                clear.Click += (s, e) => { Set(box, ""); error.Text = ""; };
                return box;
            }).ToArray();
            error = new Label { ForeColor = SystemInformation.HighContrast ? Ink : Theme.Rgb(Theme.Dark ? 0xFFB4AB : 0xB3261E), Location = new Point(Px(30), Px(Top0 + 5 * Step)), Size = new Size(ClientSize.Width - Px(60), Px(40)), AccessibleRole = AccessibleRole.Alert };
            Controls.Add(error);
            var ok = MakeButton("확인", DialogResult.None, ClientSize.Width - Px(119), ClientSize.Height - Px(58), 82, Theme.P.Accent, Theme.P.AccentText);
            var cancel = MakeButton("취소", DialogResult.Cancel, ClientSize.Width - Px(209), ClientSize.Height - Px(58), 82, Theme.P.Button, Theme.P.Text);
            ok.Click += (s, e) => { if (Fits(free)) DialogResult = DialogResult.OK; };
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = ok; // 열자마자 칸이 선택되어 키가 바뀌지 않게
        }

        void Set(TextBox box, string combo)
        {
            box.Tag = combo;
            box.Text = combo.Length == 0 ? None : combo.Replace("+", " + "); // 띄어 보여 준다
            box.ForeColor = combo.Length == 0 ? Muted : Ink;
        }

        bool waiting; // Ctrl, Alt, Shift 만 눌리고 글자나 F1~F11 은 아직 안 왔다

        // 다른 프로그램이 등록한 조합은 윈도우가 그쪽으로 보내서 글자 키가 이 칸까지 오지 않는다. 말없이 넘어가지 않게 알린다
        void Released(KeyEventArgs e)
        {
            if (!waiting || e.Modifiers != Keys.None) return;
            waiting = false;
            error.Text = "키 조합을 받지 못했습니다. 다른 프로그램이나 윈도우가 이미 쓰는 조합이면 여기까지 오지 않습니다. 다른 조합을 눌러 주세요.";
        }

        void Press(TextBox box, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Tab) return;
            e.SuppressKeyPress = true;
            if (e.KeyCode == Keys.ControlKey || e.KeyCode == Keys.Menu || e.KeyCode == Keys.ShiftKey || e.KeyCode == Keys.LWin || e.KeyCode == Keys.RWin) { waiting = true; return; }
            waiting = false;
            if (e.Modifiers == Keys.None && (e.KeyCode == Keys.Delete || e.KeyCode == Keys.Back)) { Set(box, ""); error.Text = ""; return; }
            var combo = new HotkeyCombo { Key = (int)e.KeyCode };
            if (e.Control) combo.Modifiers |= HotkeyCombo.Ctrl;
            if (e.Alt) combo.Modifiers |= HotkeyCombo.Alt;
            if (e.Shift) combo.Modifiers |= HotkeyCombo.Shift;
            if (GetKeyState(0x5B) < 0 || GetKeyState(0x5C) < 0) combo.Modifiers |= HotkeyCombo.Win;
            error.Text = HotkeyCombo.Refuse(combo) ?? "";
            if (error.Text.Length == 0) Set(box, combo.ToString());
        }

        bool Fits(Func<HotkeyCombo, bool> free)
        {
            var now = Hotkeys;
            for (var i = 0; i < now.Length; i++)
            {
                HotkeyCombo combo;
                if (now[i].Length == 0 || !HotkeyCombo.TryParse(now[i], out combo)) continue;
                for (var j = 0; j < i; j++)
                {
                    HotkeyCombo other;
                    if (HotkeyCombo.TryParse(now[j], out other) && other.Equals(combo))
                        return Fail(now[i] == before[i] ? j : i, "‘" + Settings.HotkeyNames[j] + "’, ‘" + Settings.HotkeyNames[i] + "’ 단축키가 " + combo + " 로 같습니다. 하나를 바꾸거나 지워 주세요.");
                }
                // 전부터 쓰던 조합은 막지 않는다. 그사이 다른 프로그램이 가져갔으면 닫은 뒤에 알린다
                if (now[i] != before[i] && !free(combo))
                    return Fail(i, "다른 프로그램이나 윈도우가 이미 쓰고 있는 조합입니다(" + now[i] + "). 다른 조합을 골라 주세요.");
            }
            return true;
        }

        bool Fail(int index, string reason)
        {
            boxes[index].Focus();
            error.Text = reason;
            return false;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawAt(e.Graphics, "단축키", heading, 32, 48, Ink);
            DrawAt(e.Graphics, "칸을 누르고 원하는 키 조합을 입력하세요. 다른 창을 쓰는 동안에도 됩니다.", Font, 32, 76, Muted);
            for (var i = 0; i < boxes.Length; i++)
                DrawBox(e.Graphics, new Rectangle(Px(140), Px(Top0 + i * Step), Px(277), Px(38)), boxes[i].Focused ? Theme.Rgb(Theme.P.Accent) : Edge, 5);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { heading.Dispose(); strong.Dispose(); large.Dispose(); }
        }
    }
}
