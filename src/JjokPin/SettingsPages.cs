using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>펼침 단추 자리에 테마 색과 작은 세모를 그린다.</summary>
    sealed class FlatCombo : ComboBox
    {
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x0F) return; // WM_PAINT
            using (var g = Graphics.FromHwnd(Handle))
            {
                var wide = SystemInformation.VerticalScrollBarWidth + 4;
                using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, Width - wide, 0, wide, Height);
                // 납작한 콤보가 안쪽에 그리는 밝은 테두리를 지운다(어두운 테마)
                using (var edge = new Pen(BackColor))
                    for (var i = 0; i <= 3; i++) g.DrawRectangle(edge, i, i, Width - 1 - 2 * i, Height - 1 - 2 * i);
                float s = Menus.Scale, x = Width - 22 * s, y = Height / 2f - 5 * s;
                using (var ink = new SolidBrush(Theme.Rgb(Theme.P.Muted)))
                    g.FillPolygon(ink, new[] { new PointF(x, y), new PointF(x + 8 * s, y), new PointF(x + 4 * s, y + 5 * s) });
            }
        }
    }

    /// <summary>둥근 테두리가 있는 입력 칸. 안의 칸을 쓰는 동안 테두리 색이 바뀐다.</summary>
    sealed class Frame : Panel
    {
        public Frame(Control inside)
        {
            DoubleBuffered = true;
            Controls.Add(inside);
            inside.Enter += (s, e) => Invalidate();
            inside.Leave += (s, e) => Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            CardForm.DrawBox(e.Graphics, ClientRectangle, ContainsFocus ? Theme.Rgb(Theme.P.Accent) : CardForm.Edge, 5);
        }
    }

    /// <summary>설정 창 오른쪽의 한 쪽. 화면이 작아 다 들어가지 않으면 스크롤한다. 좌표는 배율 100% 기준.</summary>
    abstract class SettingsPage : Panel
    {
        protected const int Wide = 470;
        protected static readonly Font Heading = new Font("Malgun Gothic", 15f, FontStyle.Bold), Strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold), Body = new Font("Malgun Gothic", 9f);

        protected static int Px(int v) => Menus.S(v);
        protected static Color Ink => CardForm.Ink;
        protected static Color Muted => CardForm.Muted;
        protected static Color Alarm => SystemInformation.HighContrast ? Ink : Theme.Rgb(Theme.Dark ? 0xFFB4AB : 0xB3261E);

        protected SettingsPage(string name)
        {
            AccessibleName = name;
            AutoScroll = true;
            BackColor = Theme.Rgb(Theme.P.Surface);
            ForeColor = Ink;
            Font = Body;
            Write(name, Heading, 0, 0, Ink);
            HandleCreated += (s, e) => Theme.ScrollBars(this);
        }

        protected Label Write(string text, Font font, int x, int y, Color color, int height = 0)
        {
            var label = new Label { Text = text, Font = font, ForeColor = color, UseMnemonic = false, AutoSize = height == 0, Location = new Point(Px(x), Px(y)), Margin = Padding.Empty };
            if (height > 0) label.Size = new Size(Px(Wide - x), Px(height));
            else label.MaximumSize = new Size(Px(Wide - x), 0); // 길면 다음 줄로
            Controls.Add(label);
            return label;
        }

        /// <summary>글이 정해 둔 것보다 여러 줄이 되면 그만큼 아래 것을 내린다. 글꼴 폭은 컴퓨터와 배율마다 조금씩 다르다.</summary>
        public void Spread() => Spread(this);

        static int Spread(Control parent)
        {
            // 자리를 옮기기 전에 모두 재 둔다
            var all = parent.Controls.Cast<Control>().Select(c =>
            {
                var more = c is RoundRadio radio ? radio.More : c is Label label && label.AutoSize ? Wrapped(label) : c is Panel && !(c is Frame) ? Spread(c) : 0;
                return new { Control = c, c.Top, More = more, Bottom = c.Top + (c is Label ? 1 : c.Height) };
            }).ToList();
            foreach (var c in all)
            {
                c.Control.Top += all.Where(o => o.More > 0 && o.Bottom <= c.Top).Sum(o => o.More);
                if (!(c.Control is Label)) c.Control.Height += c.More;
            }
            return all.Sum(c => c.More);
        }

        // 폭이 모자라 늘어난 높이
        static int Wrapped(Label label)
        {
            var limit = label.MaximumSize;
            var tall = label.GetPreferredSize(Size.Empty).Height;
            label.MaximumSize = Size.Empty;
            var one = label.GetPreferredSize(Size.Empty).Height;
            label.MaximumSize = limit;
            return Math.Max(0, tall - one);
        }

        protected RoundButton Push(string text, int x, int y, int width, Action click)
        {
            var button = new RoundButton { Text = text, Location = new Point(Px(x), Px(y)), Size = new Size(Px(width), Px(34)), Fill = Theme.P.Button, Ink = Theme.P.Text, Radius = Px(5) };
            button.Click += (s, e) => click();
            Controls.Add(button);
            return button;
        }

        protected RoundCheck Check(string text, int y, bool on)
        {
            var check = new RoundCheck { Text = text, Checked = on, Location = new Point(Px(1), Px(y)), Size = new Size(Px(Wide - 10), Px(18)), TextAt = Px(26), BackColor = BackColor };
            Controls.Add(check);
            return check;
        }

        protected RoundRadio Choice(Control parent, string text, string detail, int x, int y, int width, bool on)
        {
            var radio = new RoundRadio { Text = text, Detail = detail, AccessibleDescription = detail, Checked = on, Location = new Point(Px(x), Px(y)), Size = new Size(Px(width), Px(detail == null ? 22 : 42)), BackColor = BackColor, ForeColor = Ink };
            parent.Controls.Add(radio);
            return radio;
        }

        // 고르는 단추는 한 판에 든 것끼리 하나만 켜진다
        protected Panel Group(string name, int x, int y, int height)
        {
            var group = new Panel { AccessibleName = name, Location = new Point(Px(x), Px(y)), Size = new Size(Px(Wide - x), Px(height)), BackColor = BackColor };
            Controls.Add(group);
            return group;
        }

        protected LinkLabel Link(string text, int x, int y, Action open)
        {
            var link = new LinkLabel { Text = text, AutoSize = true, Location = new Point(Px(x), Px(y)), LinkColor = Ink, ActiveLinkColor = Muted, VisitedLinkColor = Ink, LinkBehavior = LinkBehavior.AlwaysUnderline };
            link.LinkClicked += (s, e) => open();
            Controls.Add(link);
            return link;
        }

        /// <summary>브라우저나 폴더를 열기 전에: 새로 뜨는 창을 설정 창이 가리지 않게 한다. 윈폼의 TopMost 로 내리면 설정 창의 주인인 메모까지 고정이 풀린다.</summary>
        protected void Outside() { if (FindForm() is Form form) Desktop.OnTop(form, false, false); }

        /// <summary>브라우저로 연다. 열지 못하면 주소를 알린다.</summary>
        protected void Browse(string address)
        {
            Outside();
            try { System.Diagnostics.Process.Start(address); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception || e is System.IO.FileNotFoundException)
            {
                Desktop.Message(FindForm(), "브라우저를 열지 못했습니다. 이 주소를 직접 열어 주세요.\n\n" + address, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }
    }

    sealed class GeneralPage : SettingsPage
    {
        readonly RoundCheck startup;
        public bool RunAtStartup => startup.Checked;

        public GeneralPage(bool runAtStartup, string folder, Action openFolder) : base("일반")
        {
            startup = Check("윈도우를 켤 때 쪽핀 실행", 50, runAtStartup);
            Write("데이터 폴더", Strong, 0, 98, Muted);
            var path = Write(folder, Body, 0, 122, Ink, 20);
            path.AutoEllipsis = true;
            Push("데이터 폴더 열기", 0, 150, 130, () => { Outside(); openFolder(); });
        }
    }

    /// <summary>글꼴은 모든 메모에, 크기는 새 메모에 쓴다.</summary>
    sealed class LookPage : SettingsPage
    {
        static readonly int[] Sizes = { 13, 15, 17, 19, 21, 24, 28 }; // 화면 px (pt = px × 0.75)
        static readonly Font Large = new Font("Malgun Gothic", 11.25f);

        readonly ComboBox family, size;
        readonly RoundRadio dark;
        readonly Panel preview;
        readonly List<KeyValuePair<string, string>> choices = Fonts.Choices();
        readonly string saved;
        readonly float savedSize;
        readonly int savedIndex, savedSizeIndex;
        Font title, body;

        // 고르지 않았으면 저장된 값을 그대로 돌려준다(이 PC 에 없는 글꼴을 지우지 않게)
        public string Family => family.SelectedIndex >= 0 && family.SelectedIndex != savedIndex ? choices[family.SelectedIndex].Value : saved;
        public float PointSize => size.SelectedIndex >= 0 && size.SelectedIndex != savedSizeIndex ? Sizes[size.SelectedIndex] * 0.75f : savedSize;
        public bool Dark => dark.Checked;

        public LookPage(string currentFamily, float currentSize, bool isDark) : base("글꼴·모양")
        {
            saved = currentFamily;
            savedSize = currentSize;
            Write("글꼴 (모든 메모)", Strong, 0, 44, Muted);
            family = Combo("글꼴", 0, 270);
            family.Items.AddRange(choices.Select(c => (object)c.Key).ToArray());
            savedIndex = choices.FindIndex(c => string.Equals(c.Value, saved, StringComparison.OrdinalIgnoreCase) || string.Equals(c.Key, saved, StringComparison.OrdinalIgnoreCase));
            if (savedIndex < 0)
            {
                // 저장한 글꼴이 이 PC 에 없어도 무엇인지 보여 준다
                savedIndex = choices.Count;
                choices.Add(new KeyValuePair<string, string>(Fonts.Shown(saved) + " (이 PC에 없음)", saved));
                family.Items.Add(choices[savedIndex].Key);
            }
            family.SelectedIndex = savedIndex;
            Write("글자 크기 (새 메모)", Strong, 286, 44, Muted);
            size = Combo("새 메모 기본 글자 크기", 286, 180);
            size.Items.AddRange(Sizes.Select(s => (object)(s + " px")).ToArray());
            savedSizeIndex = Array.FindIndex(Sizes, s => Math.Abs(s * 0.75f - currentSize) < 0.4f);
            size.SelectedIndex = savedSizeIndex;
            Write("테마", Strong, 0, 128, Muted);
            var theme = Group("테마", 70, 127, 24);
            Choice(theme, "밝게", null, 0, 0, 80, !isDark);
            dark = Choice(theme, "어둡게", null, 90, 0, 90, isDark);
            Write("미리보기", Strong, 0, 172, Muted);
            preview = new Buffered { Location = new Point(0, Px(196)), Size = new Size(Px(Wide - 4), Px(150)), AccessibleName = "미리보기" };
            preview.Paint += (s, e) => Draw(e.Graphics);
            Controls.Add(preview);
            family.SelectedIndexChanged += (s, e) => Preview();
            size.SelectedIndexChanged += (s, e) => Preview();
            dark.CheckedChanged += (s, e) => preview.Invalidate();
            Preview();
        }

        sealed class Buffered : Panel { public Buffered() { DoubleBuffered = true; } }

        ComboBox Combo(string name, int x, int width)
        {
            var combo = new FlatCombo
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed,
                Font = Large, BackColor = BackColor, ForeColor = Ink, AccessibleName = name, ItemHeight = Px(30),
                Location = new Point(Px(2), Px(2)), Width = Px(width - 4), MaxDropDownItems = 8,
            };
            combo.DrawItem += (s, e) =>
            {
                using (var back = new SolidBrush((e.State & DrawItemState.ComboBoxEdit) == 0 && (e.State & DrawItemState.Selected) != 0
                           ? Theme.Rgb(Theme.P.SurfaceHover) : BackColor))
                    e.Graphics.FillRectangle(back, e.Bounds);
                if (e.Index >= 0)
                    TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), Large, Rectangle.FromLTRB(e.Bounds.Left + Px(10), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom),
                        SystemInformation.HighContrast && (e.State & DrawItemState.Selected) != 0 && (e.State & DrawItemState.ComboBoxEdit) == 0 ? SystemColors.HighlightText : Ink,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            var frame = new Frame(combo) { Location = new Point(Px(x), Px(68)), Size = new Size(Px(width), Px(42)) };
            Controls.Add(frame);
            // 콤보 자신의 네모 테두리는 잘라내고 둥근 테두리를 바탕에 그린다
            combo.HandleCreated += (s, e) => { combo.Region = new Region(new Rectangle(2, 2, combo.Width - 4, combo.Height - 4)); frame.Height = combo.Height + Px(4); };
            return combo;
        }

        void Preview()
        {
            var old = new[] { title, body };
            body = Fonts.Make(Family, PointSize, false);
            title = Fonts.Make(Family, PointSize * 20f / 17f, true);
            foreach (var f in old) f?.Dispose();
            preview.Invalidate();
        }

        void Draw(Graphics g)
        {
            // 고른 테마로 보여 준다
            var p = Dark ? Palette.Dark : Palette.Light;
            var high = SystemInformation.HighContrast;
            var card = preview.ClientRectangle;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            using (var path = Shapes.Rounded(new RectangleF(0, 0, card.Width - 1, card.Height - 1), Px(7)))
            using (var back = new SolidBrush(high ? SystemColors.Window : Theme.Rgb(Dark ? p.DarkBody : Palette.NoteBody[0])))
            using (var bar = new SolidBrush(high ? SystemColors.Control : Theme.Rgb(Dark ? p.DarkBar : Palette.NoteBar[0])))
            {
                g.FillPath(back, path);
                g.SetClip(path);
                g.FillRectangle(bar, 0, 0, card.Width, Px(30));
            }
            CardForm.DrawAt(g, "쪽핀 · 100%", Body, 16, 20, high ? SystemColors.ControlText : Theme.Rgb(p.BarText));
            // 글자는 잘라낼 수 없어(GDI) 다 들어가는 줄만 쓴다
            var px = PointSize / 0.75f;
            var line = Math.Max(60f, 34f + px * 1.3f);
            foreach (var (text, font, gap) in new[] { ("오늘의 할 일", title, 1.82f), ("기획안 한 번 더 읽기", body, 1.42f), ("오후 3시 회의 준비", body, 0f) })
            {
                if (Menus.S((int)Math.Round(line + px * 0.3f)) <= card.Bottom) CardForm.DrawAt(g, text, font, 16, (int)Math.Round(line), high ? SystemColors.WindowText : Theme.Rgb(p.Text));
                line += px * gap;
            }
            g.ResetClip();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { title?.Dispose(); body?.Dispose(); }
        }
    }

    /// <summary>단축키를 정하고 지운다. 맞지 않는 것이 있으면 설정 창을 닫지 않고 이유를 보여 준다.</summary>
    sealed class HotkeysPage : SettingsPage
    {
        const string None = "없음";
        const int Top0 = 70, Step = 42; // 여섯 줄과 까닭이 1280x720, 150% 에서도 들어간다
        static readonly Font Large = new Font("Malgun Gothic", 11.25f), Name9 = new Font("Malgun Gothic", 9.75f, FontStyle.Bold);

        [DllImport("user32.dll")] static extern short GetKeyState(int key);

        readonly string[] before;
        readonly TextBox[] boxes;
        readonly Label error;

        /// <summary>Settings.HotkeyNames 와 같은 순서. 없으면 빈 글.</summary>
        public string[] Hotkeys => boxes.Select(b => (string)b.Tag).ToArray();

        public HotkeysPage(string[] hotkeys) : base("단축키")
        {
            before = hotkeys;
            Write("칸을 누르고 원하는 키 조합을 입력하세요. 다른 창을 쓰는 동안에도 됩니다.", Body, 0, 42, Muted);
            boxes = hotkeys.Select((h, i) =>
            {
                var name = Settings.HotkeyNames[i];
                var y = Top0 + i * Step;
                Write(name, Name9, 0, y + 9, Muted);
                var box = new TextBox { ReadOnly = true, BorderStyle = BorderStyle.None, Font = Large, BackColor = BackColor, Width = Px(232), AccessibleName = name + " 단축키" };
                box.Location = new Point(Px(14), (Px(36) - box.PreferredHeight) / 2);
                box.KeyDown += (s, e) => Press(box, e);
                box.KeyUp += (s, e) => Released(e);
                box.Enter += (s, e) => error.Text = "";
                Set(box, h);
                Controls.Add(new Frame(box) { Location = new Point(Px(108), Px(y)), Size = new Size(Px(262), Px(36)) });
                Push("지우기", 380, y + 1, 76, () => { Set(box, ""); error.Text = ""; }).AccessibleName = name + " 단축키 지우기";
                return box;
            }).ToArray();
            error = Write("", Body, 0, Top0 + boxes.Length * Step + 2, Alarm, 54);
            error.AccessibleRole = AccessibleRole.Alert;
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

        /// <summary>쓸 수 없는 조합의 자리와 까닭. 없으면 null.</summary>
        /// <param name="free">다른 프로그램이나 윈도우가 쓰고 있지 않은 조합인지.</param>
        public Action Problem(Func<HotkeyCombo, bool> free)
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
            return null;
        }

        Action Fail(int index, string reason) => () => { boxes[index].Focus(); error.Text = reason; ScrollControlIntoView(error); };
    }

    /// <summary>메모 잠금 방식, 자동 잠금 시간, 쪽핀 잠금, 캡처 가리기.</summary>
    sealed class LockPage : SettingsPage
    {
        const string AppDetail = "쪽핀 창을 모두 감춥니다. 화면만 가리므로 파일까지 지키려면 전체 잠그기를 쓰세요.";
        readonly RoundRadio[] modes, minutes;
        readonly RoundCheck hide, app;
        readonly int saved;

        public LockMode Mode
        {
            get => (LockMode)Array.FindIndex(modes, m => m.Checked);
            set => modes[(int)value].Checked = true;
        }
        public int Minutes => minutes.Any(m => m.Checked) ? Settings.AutoLockChoices[Array.FindIndex(minutes, m => m.Checked)] : saved;
        public bool HideFromCapture => hide.Checked;
        public bool LockApp => app.Checked;

        public LockPage(LockMode mode, int autoLock, bool hideFromCapture, bool lockApp, Action changePassword) : base("잠금")
        {
            saved = autoLock;
            var ways = Group("메모 잠금 방식", 0, 42, 140);
            modes = new[]
            {
                Choice(ways, "사용 안 함", "메모를 보통 텍스트 파일로 저장합니다.", 0, 0, 470, mode == LockMode.Off),
                Choice(ways, "고른 메모만 잠그기", "메모의 … 메뉴에서 하나씩 잠그고, 누르면 암호로 풉니다.", 0, 46, 470, mode == LockMode.Selected),
                Choice(ways, "전체 잠그기", "쪽핀을 켤 때 암호 한 번으로 모두 풉니다. 새 메모도 자동으로 암호화합니다.", 0, 92, 470, mode == LockMode.All),
            };
            Write("자동 잠금", Strong, 0, 192, Ink);
            var group = Group("자동 잠금 시간", 94, 191, 24);
            minutes = Settings.AutoLockChoices.Select((m, i) => Choice(group, m + "분", null, i * 74, 0, 70, m == autoLock)).ToArray();
            Write("이만큼 쓰지 않거나 윈도우를 잠글 때, 절전에 들어갈 때 다시 잠급니다.", Body, 0, 218, Muted);
            app = Check("자동으로 잠글 때 쪽핀도 함께 잠그기", 248, lockApp);
            app.AccessibleDescription = AppDetail;
            app.Enabled = mode != LockMode.Off; // 암호가 없으면 잠글 수 없다
            modes[0].CheckedChanged += (s, e) => app.Enabled = !modes[0].Checked;
            Write(AppDetail, Body, 26, 270, Muted);
            hide = Check("푼 메모를 화면 캡처와 화면 공유에서 가리기", 298, hideFromCapture);
            Write("암호를 잊으면 잠긴 메모를 되찾을 방법이 없습니다.", Body, 0, 330, Muted);
            if (mode != LockMode.Off) Push("암호 바꾸기…", 0, 356, 116, changePassword);
        }
    }

    /// <summary>단추를 누를 때만 GitHub 에 묻고 결과를 보인다.</summary>
    sealed class UpdatePage : SettingsPage
    {
        readonly RoundButton ask, open;
        readonly Label result, detail;
        readonly LinkLabel changes;
        Release found;
        bool busy; // 단추를 끄면 키보드 초점이 ‘취소’로 넘어가므로 켜 둔 채 두 번째 누름만 넘긴다

        public UpdatePage() : base("업데이트")
        {
            Write("지금 버전 " + UpdateCheck.Current, Strong, 0, 48, Ink);
            Write("단추를 누를 때만 GitHub에 가장 새 버전을 한 번 묻습니다.\n자동으로 확인하지 않고, 쪽핀이 스스로 내려받거나 바꾸지 않습니다.", Body, 0, 76, Muted);
            ask = Push("업데이트 확인", 0, 124, 120, Ask);
            result = Write("", Strong, 0, 178, Ink, 22);
            result.AccessibleRole = AccessibleRole.Alert;
            detail = Write("", Body, 0, 204, Muted);
            changes = Link("바뀐 점 보기", 0, 250, () => Browse(found.Changes));
            open = Push("내려받기 페이지 열기", 0, 278, 160, () => Browse(found.Page));
            changes.Visible = open.Visible = false;
        }

        async void Ask()
        {
            if (busy) return;
            busy = true;
            changes.Visible = open.Visible = false;
            Tell("확인하는 중입니다…", "", Ink);
            var (release, failed) = await UpdateCheck.Ask();
            if (IsDisposed) return; // 기다리는 사이에 닫았다
            busy = false;
            found = release;
            if (failed != null) { Tell("확인하지 못했습니다", failed, Alarm); return; }
            var newer = Release.Newer(found.Tag, UpdateCheck.Current);
            if (newer) Tell("새 버전 " + found.Version + "이 있습니다", "내려받기는 브라우저에서 합니다.\n쪽핀을 종료하고 JjokPin.exe 를 새 파일로 덮어쓰세요. 메모는 그대로 남습니다.", Ink);
            else Tell("가장 새 버전을 쓰고 있습니다", "공개된 버전은 " + found.Version + "입니다.", Ink);
            changes.Visible = open.Visible = newer;
        }

        void Tell(string text, string more, Color color)
        {
            result.Text = text;
            result.ForeColor = color;
            detail.Text = more;
            changes.Top = detail.Top + Math.Max(Px(46), detail.Height + Px(10)); // 설명이 길면 그 아래로
            open.Top = changes.Top + Px(28);
        }
    }

    sealed class AboutPage : SettingsPage
    {
        readonly Bitmap picture;

        public AboutPage(Icon icon) : base("정보")
        {
            using (var big = new Icon(icon, Px(48), Px(48))) picture = big.ToBitmap();
            Controls.Add(new PictureBox { Image = picture, SizeMode = PictureBoxSizeMode.Zoom, Location = new Point(0, Px(48)), Size = new Size(Px(48), Px(48)) });
            Write("쪽핀 " + UpdateCheck.Current, Strong, 62, 52, Ink);
            Write("바탕화면에 붙이는 쪽지 · MIT 라이선스 · l4lib", Body, 62, 76, Muted);
            Write("메모와 설정은 이 PC에만 저장합니다. 사용 기록을 모으지 않습니다.\n업데이트 확인 단추를 누를 때 말고는 네트워크에 연결하지 않습니다.", Body, 0, 116, Muted);
            Link("GitHub 페이지 열기", 0, 162, () => Browse(Release.Home));
        }

        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) picture.Dispose(); }
    }
}
