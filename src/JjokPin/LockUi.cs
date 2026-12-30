using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>자물쇠 그림. 글꼴에 기대지 않게 직접 그린다.</summary>
    static class Padlock
    {
        public static void Draw(Graphics g, RectangleF r, Color color)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var body = new RectangleF(r.X + r.Width * .12f, r.Y + r.Height * .44f, r.Width * .76f, r.Height * .54f);
            using (var pen = new Pen(color, r.Width * .1f))
            using (var brush = new SolidBrush(color))
            using (var path = Shapes.Rounded(body, r.Width * .1f))
            {
                float left = r.X + r.Width * .29f, right = r.X + r.Width * .71f, top = r.Y + r.Height * .07f;
                using (var bow = new GraphicsPath())
                {
                    bow.AddLine(left, body.Y + 1, left, top + (right - left) / 2);
                    bow.AddArc(left, top, right - left, right - left, 180, 180);
                    bow.AddLine(right, top + (right - left) / 2, right, body.Y + 1);
                    g.DrawPath(pen, bow);
                }
                g.FillPath(brush, path);
            }
        }
    }

    /// <summary>잠긴 메모의 글 자리에 보이는 판. 누르거나 Enter 를 치면 암호를 묻는다.</summary>
    sealed class LockPanel : Control
    {
        static readonly Font Strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold), Small = new Font("Malgun Gothic", 9f);
        string title = NoteList.LockedName, notice;

        public LockPanel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            TabStop = true;
            AccessibleRole = AccessibleRole.PushButton;
        }

        public void SetTitle(string text, string below)
        {
            title = text;
            notice = below;
            AccessibleName = text + (below == null ? "" : ", " + below) + ", 누르면 암호를 묻습니다";
            Invalidate();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.Clear(BackColor);
            const TextFormatFlags flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            // 작은 메모에서는 안내, 이름 순서로 뺀다
            int icon = Menus.S(34), name = Strong.Height + Menus.S(8), hint = Small.Height + Menus.S(4);
            // 아직 암호화되지 않았다는 말은 자르지 않고 줄을 바꿔 보인다
            const TextFormatFlags wrap = TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            var tall = notice == null ? 0 : TextRenderer.MeasureText(g, notice, Small, new Size(Width, int.MaxValue), wrap).Height + Menus.S(4);
            if (tall > 0 && Height < icon + name + tall) icon = 0; // 자리가 모자라면 그림부터 뺀다
            hint += tall;
            var showNotice = tall > 0 && Height >= icon + name + tall;
            var showHint = Height >= icon + name + hint;
            var showName = Height >= icon + name;
            if (!showName) icon = Math.Min(icon, Math.Max(Menus.S(12), Height - Menus.S(4)));
            var y = Math.Max(0, (Height - icon - (showName ? name : 0) - (showHint ? hint : showNotice ? tall : 0)) / 2);
            if (icon > 0) Padlock.Draw(g, new RectangleF((Width - icon) / 2f, y, icon, icon), ForeColor);
            y += icon + Menus.S(8);
            if (showName) TextRenderer.DrawText(g, title, Strong, new Rectangle(0, y, Width, Strong.Height), ForeColor, flags);
            y += Strong.Height + Menus.S(4);
            if (showNotice) TextRenderer.DrawText(g, notice, Small, new Rectangle(0, y, Width, tall), ForeColor, wrap);
            y += tall;
            if (showHint) TextRenderer.DrawText(g, "누르면 암호를 묻습니다", Small, new Rectangle(0, y, Width, Small.Height), ForeColor, flags);
        }
    }

    /// <summary>잠금 메모에서 복사한 글. 윈도우 클립보드 기록과 다른 기기 동기화에서 빼고 30초 뒤 지운다.</summary>
    static class SecretClipboard
    {
        [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();
        static uint mine;
        static Timer timer;

        public static bool Copy(string text)
        {
            var data = new DataObject();
            data.SetText(text.Replace('\v', '\n').Replace("\n", "\r\n"), TextDataFormat.UnicodeText);
            data.SetData("ExcludeClipboardContentFromMonitorProcessing", false, new MemoryStream(new byte[] { 1, 0, 0, 0 }));
            data.SetData("CanIncludeInClipboardHistory", false, new MemoryStream(new byte[4]));
            data.SetData("CanUploadToCloudClipboard", false, new MemoryStream(new byte[4]));
            try { Clipboard.SetDataObject(data, true, 5, 50); }
            catch (ExternalException) { return false; } // 다른 프로그램이 클립보드를 잡고 있다
            mine = GetClipboardSequenceNumber();
            if (timer == null)
            {
                timer = new Timer { Interval = 30000 };
                timer.Tick += (s, e) => Clear();
            }
            timer.Stop();
            timer.Start();
            return true;
        }

        /// <summary>그 뒤에 다른 것을 복사했으면 건드리지 않는다.</summary>
        public static void Clear()
        {
            if (mine == 0) return;
            if (GetClipboardSequenceNumber() == mine)
                try { Clipboard.Clear(); }
                catch (ExternalException) { return; } // 다음 틱에 다시
            mine = 0;
            timer.Stop();
        }
    }

    static class Desktop
    {
        [StructLayout(LayoutKind.Sequential)] struct LastInput { public int Size; public uint Time; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LastInput info);
        [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(IntPtr hWnd, uint affinity);

        /// <summary>키보드와 마우스를 쓰지 않은 시간.</summary>
        public static TimeSpan Idle()
        {
            var info = new LastInput { Size = Marshal.SizeOf(typeof(LastInput)) };
            return GetLastInputInfo(ref info) ? TimeSpan.FromMilliseconds(unchecked((uint)Environment.TickCount - info.Time)) : TimeSpan.Zero;
        }

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int how);
        [DllImport("user32.dll")] static extern IntPtr GetDlgItem(IntPtr hWnd, int id);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, System.Text.StringBuilder name, int max);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        delegate bool Each(IntPtr hWnd, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, Each each, IntPtr data);

        /// <summary>대화창은 닫으라고 해도 하던 일이 끝나야 사라지므로 먼저 감춘다.</summary>
        public static void HideAtOnce(Form form) { if (form.IsHandleCreated) ShowWindow(form.Handle, 0); }

        /// <summary>떠 있는 알림 상자를 감추고, 아니요나 취소를 누른 것으로 닫는다.</summary>
        public static void CloseMessages() => EnumThreadWindows(GetCurrentThreadId(), (h, data) =>
        {
            var name = new System.Text.StringBuilder(16);
            GetClassName(h, name, name.Capacity);
            if (name.ToString() != "#32770") return true;
            ShowWindow(h, 0);
            const int no = 7, cancel = 2, ok = 1;
            var press = new[] { no, cancel, ok }.FirstOrDefault(id => GetDlgItem(h, id) != IntPtr.Zero);
            PostMessage(h, 0x111, (IntPtr)press, IntPtr.Zero); // WM_COMMAND
            return true;
        }, IntPtr.Zero);

        /// <summary>창을 가리지 못했을 때 한 번만 부른다.</summary>
        public static Action HideFailed;
        static bool told;

        /// <summary>창을 화면 캡처와 공유에서 뺀다. 윈도우 10 2004 전에는 실패한다.</summary>
        public static void HideFromCapture(Form form, bool hide)
        {
            if (!form.IsHandleCreated || SetWindowDisplayAffinity(form.Handle, hide ? 0x11u : 0u) || !hide || told) return;
            told = true;
            HideFailed?.Invoke();
        }

        /// <summary>설정을 켤 때 이 컴퓨터에서 되는지 바로 해 본다.</summary>
        public static void CheckHide(Form form)
        {
            told = false;
            HideFromCapture(form, true);
            HideFromCapture(form, false);
        }
    }

    /// <summary>칸 몇 개를 받는 작은 창(암호, 별명, 제목). 맞지 않으면 닫지 않고 이유를 보여 준다.</summary>
    sealed class PromptForm : CardForm
    {
        const int Wide = 440;
        readonly List<TextBox> boxes = new List<TextBox>();
        readonly Label error;
        readonly string title;
        readonly Font heading = new Font("Malgun Gothic", 15f, FontStyle.Bold), strong = new Font("Malgun Gothic", 9.75f, FontStyle.Bold), large = new Font("Malgun Gothic", 11.25f);

        static int Tall(string message, int fields, bool check) => 74 + message.Split('\n').Length * 19 + 14 + fields * 74 + (check ? 34 : 0) + 56 + 62;

        /// <param name="submit">칸에 적힌 값을 받아 문제가 있으면 이유를, 없으면 null 을 준다.</param>
        public PromptForm(string title, string message, string[] fields, bool secret, string check, string okText, Func<string[], string> submit, int max = NoteMeta.MaxAlias)
            : base(title.StartsWith("쪽핀") ? title : "쪽핀 " + title, Wide, Tall(message, fields.Length, check != null))
        {
            this.title = title;
            TopMost = true; // 항상 위에 고정한 메모에 가리지 않게
            var y = 62;
            Controls.Add(new Label { Text = message, ForeColor = Muted, Location = new Point(Px(30), Px(y)), Size = new Size(ClientSize.Width - Px(56), Px(message.Split('\n').Length * 19 + 4)) });
            y += message.Split('\n').Length * 19 + 14;
            foreach (var name in fields)
            {
                Controls.Add(new Label { Text = name, Font = strong, ForeColor = Muted, AutoSize = true, Location = new Point(Px(30), Px(y)) });
                var box = new TextBox { BorderStyle = BorderStyle.None, Font = large, BackColor = BackColor, ForeColor = Ink, UseSystemPasswordChar = secret, AccessibleName = name, MaxLength = secret ? 200 : max };
                box.Location = new Point(Px(44), Px(y + 22) + (Px(40) - box.PreferredHeight) / 2);
                box.Width = ClientSize.Width - Px(88);
                box.Tag = new Rectangle(Px(32), Px(y + 22), ClientSize.Width - Px(64), Px(40));
                boxes.Add(box);
                Controls.Add(box);
                y += 74;
            }
            RoundCheck agree = null;
            if (check != null)
            {
                agree = new RoundCheck { Text = check, Location = new Point(Px(32), Px(y + 4)), Size = new Size(ClientSize.Width - Px(60), Px(18)), TextAt = Px(26), BackColor = BackColor };
                Controls.Add(agree);
                y += 34;
            }
            error = new Label { ForeColor = SystemInformation.HighContrast ? Ink : Theme.Rgb(Theme.Dark ? 0xFFB4AB : 0xB3261E), Location = new Point(Px(30), Px(y)), Size = new Size(ClientSize.Width - Px(56), Px(54)), AutoEllipsis = true };
            Controls.Add(error);
            var ok = MakeButton(okText, DialogResult.None, ClientSize.Width - Px(120), ClientSize.Height - Px(58), 90, Theme.P.Accent, Theme.P.AccentText);
            var cancel = MakeButton("취소", DialogResult.Cancel, ClientSize.Width - Px(210), ClientSize.Height - Px(58), 82, Theme.P.Button, Theme.P.Text);
            ok.BringToFront(); // 화면보다 커서 줄었을 때 안내 글이 단추를 가리지 않게
            cancel.BringToFront();
            ok.Click += (s, e) =>
            {
                if (agree != null && !agree.Checked) { Fail("위 칸을 확인하고 눌러 주세요.", agree); return; }
                error.Text = "";
                Cursor.Current = Cursors.WaitCursor;
                ok.Enabled = false; // 암호를 확인하는 동안 두 번 눌리지 않게
                string reason;
                try { reason = submit(boxes.Select(b => b.Text).ToArray()); }
                catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { reason = x.Message; }
                finally { ok.Enabled = true; Cursor.Current = Cursors.Default; }
                if (reason != null) { Fail(reason); return; }
                DialogResult = DialogResult.OK;
            };
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = boxes[0];
        }

        public string Value { get => boxes[0].Text; set { boxes[0].Text = value; boxes[0].SelectAll(); } }

        void Fail(string reason, Control where = null)
        {
            error.Text = reason;
            error.AccessibleRole = AccessibleRole.Alert;
            (where ?? boxes[0]).Focus();
            if (where == null) boxes[0].SelectAll();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            Activate();
            boxes[0].Focus();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawAt(e.Graphics, title, heading, 30, 46, Ink);
            foreach (var b in boxes) DrawBox(e.Graphics, (Rectangle)b.Tag, Edge, 5);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { heading.Dispose(); strong.Dispose(); large.Dispose(); }
        }
    }

    /// <summary>누른 일의 결과를 알리는 작은 창. 알림을 꺼 두어도 보이고, 다른 일을 막지 않는다.</summary>
    sealed class NoticeForm : CardForm
    {
        const int Wide = 440;
        readonly string title;
        readonly Font heading = new Font("Malgun Gothic", 15f, FontStyle.Bold);

        static int Lines(string message)
        {
            using (var font = new Font("Malgun Gothic", 9f))
                return (int)Math.Ceiling(TextRenderer.MeasureText(message, font, new Size(Menus.S(Wide - 62), int.MaxValue), TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix).Height / Menus.Scale);
        }

        public NoticeForm(string title, string message) : base("쪽핀 " + title, Wide, 74 + Lines(message) + 28 + 58)
        {
            this.title = title;
            TopMost = true; // 항상 위에 고정한 메모에 가리지 않게
            ShowInTaskbar = false;
            AccessibleRole = AccessibleRole.Alert;
            AccessibleDescription = message;
            Controls.Add(new Label { Text = message, ForeColor = Ink, UseMnemonic = false, Location = new Point(Px(30), Px(66)), Size = new Size(ClientSize.Width - Px(56), Px(Lines(message) + 8)) });
            var ok = MakeButton("확인", DialogResult.OK, ClientSize.Width - Px(112), ClientSize.Height - Px(58), 82, Theme.P.Accent, Theme.P.AccentText);
            ok.Click += (s, e) => Close();
            AcceptButton = CancelButton = ok;
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); Activate(); }

        protected override void OnPaint(PaintEventArgs e) { base.OnPaint(e); DrawAt(e.Graphics, title, heading, 30, 46, Ink); }

        protected override void Dispose(bool disposing) { base.Dispose(disposing); if (disposing) heading.Dispose(); }
    }

    /// <summary>제목과 설명이 있는 선택 단추.</summary>
    sealed class RoundRadio : RadioButton
    {
        public string Detail;
        static readonly Font Strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            var high = SystemInformation.HighContrast;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float side = Menus.S(16), top = Menus.S(3);
            using (var edge = new Pen(high ? SystemColors.WindowText : Theme.Rgb(Checked ? Theme.P.Accent : 0x8B9BAA), Focused && ShowFocusCues ? 2.5f : 1.3f)) g.DrawEllipse(edge, 1, top, side, side);
            if (Checked)
                using (var fill = new SolidBrush(high ? SystemColors.WindowText : Theme.Rgb(Theme.P.Accent)))
                    g.FillEllipse(fill, 1 + side * .25f, top + side * .25f, side * .5f, side * .5f);
            const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            var x = Menus.S(26);
            TextRenderer.DrawText(g, Text, Detail == null ? Font : Strong, new Point(x, Detail == null ? Menus.S(3) : 0), ForeColor, flags);
            if (Detail != null) TextRenderer.DrawText(g, Detail, Font, new Point(x, Menus.S(23)), high ? ForeColor : Theme.Rgb(Theme.P.Muted), flags);
        }
    }

    /// <summary>메모 잠금 설정: 방식, 자동 잠금 시간, 캡처 가리기.</summary>
    sealed class LockForm : CardForm
    {
        readonly RoundRadio[] modes;
        readonly RoundRadio[] minutes;
        readonly RoundCheck hide, app;
        readonly Font heading = new Font("Malgun Gothic", 16.5f, FontStyle.Bold), strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);

        const string AppDetail = "쪽핀 창을 모두 감춥니다. 화면만 가리므로 파일까지 지키려면 전체 잠그기를 쓰세요.";

        public LockMode Mode => (LockMode)Array.FindIndex(modes, m => m.Checked);
        public int Minutes => Settings.AutoLockChoices[Array.FindIndex(minutes, m => m.Checked)];
        public bool HideFromCapture => hide.Checked;
        public bool LockApp => app.Checked;

        public LockForm(LockMode mode, int autoLock, bool hideFromCapture, bool lockApp, Action<Form> changePassword) : base("쪽핀 메모 잠금", 535, 492)
        {
            TopMost = true;
            RoundRadio Choice(string text, string detail, int x, int y, int width, int height, bool on) =>
                new RoundRadio { Text = text, Detail = detail, AccessibleDescription = detail, Location = new Point(Px(x), Px(y)), Size = new Size(Px(width), Px(height)), BackColor = BackColor, ForeColor = Ink, Checked = on };
            modes = new[]
            {
                Choice("사용 안 함", "메모를 보통 텍스트 파일로 저장합니다.", 32, 68, 470, 42, mode == LockMode.Off),
                Choice("고른 메모만 잠그기", "메모의 … 메뉴에서 하나씩 잠그고, 누르면 암호로 풉니다.", 32, 116, 470, 42, mode == LockMode.Selected),
                Choice("전체 잠그기", "쪽핀을 켤 때 암호 한 번으로 모두 풉니다. 새 메모도 자동으로 암호화합니다.", 32, 164, 470, 42, mode == LockMode.All),
            };
            var group = new Panel { Location = new Point(Px(126), Px(232)), Size = new Size(Px(300), Px(24)), BackColor = BackColor, AccessibleName = "자동 잠금 시간" };
            minutes = Settings.AutoLockChoices.Select((m, i) => Choice(m + "분", null, i * 74, 0, 70, 22, m == autoLock)).ToArray();
            group.Controls.AddRange(minutes);
            hide = new RoundCheck { Text = "푼 메모를 화면 캡처와 화면 공유에서 가리기", Checked = hideFromCapture, Location = new Point(Px(33), Px(294)), Size = new Size(Px(420), Px(18)), TextAt = Px(26), BackColor = BackColor };
            Controls.AddRange(modes);
            app = new RoundCheck { Text = "자동으로 잠글 때 쪽핀도 함께 잠그기", Checked = lockApp, Location = new Point(Px(33), Px(324)), Size = new Size(Px(420), Px(18)), TextAt = Px(26), BackColor = BackColor };
            app.AccessibleDescription = AppDetail;
            foreach (var m in modes) m.CheckedChanged += (s, e) => app.Enabled = !modes[0].Checked; // 암호가 없으면 잠글 수 없다
            app.Enabled = mode != LockMode.Off;
            Controls.AddRange(new Control[] { group, hide, app });
            var ok = MakeButton("확인", DialogResult.OK, ClientSize.Width - Px(119), ClientSize.Height - Px(62), 82, Theme.P.Accent, Theme.P.AccentText);
            var cancel = MakeButton("취소", DialogResult.Cancel, ClientSize.Width - Px(209), ClientSize.Height - Px(62), 82, Theme.P.Button, Theme.P.Text);
            if (mode != LockMode.Off)
                MakeButton("암호 바꾸기…", DialogResult.None, Px(32), ClientSize.Height - Px(62), 116, Theme.P.Button, Theme.P.Text).Click += (s, e) => changePassword(this);
            AcceptButton = ok;
            CancelButton = cancel;
            ActiveControl = modes[(int)mode];
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawAt(e.Graphics, "메모 잠금", heading, 32, 48, Ink);
            using (var pen = new Pen(Theme.Rgb(Theme.P.Line))) e.Graphics.DrawLine(pen, Px(32), Px(218), ClientSize.Width - Px(32), Px(218));
            DrawAt(e.Graphics, "자동 잠금", strong, 32, 249, Ink);
            DrawAt(e.Graphics, "이만큼 쓰지 않거나 윈도우를 잠글 때, 절전에 들어갈 때 다시 잠급니다.", Font, 32, 276, Muted);
            DrawAt(e.Graphics, AppDetail, Font, 59, 358, Muted);
            DrawAt(e.Graphics, "암호를 잊으면 잠긴 메모를 되찾을 방법이 없습니다.", Font, 32, 392, Muted);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { heading.Dispose(); strong.Dispose(); }
        }
    }

    /// <summary>전체 잠금에서 고른 메모로 바꿀 때: 잠근 채로 둘 메모를 고른다. 표시를 뺀 메모는 보통 파일이 된다.</summary>
    sealed class KeepForm : CardForm
    {
        readonly CheckedListBox list;
        readonly Font heading = new Font("Malgun Gothic", 15f, FontStyle.Bold), item = new Font("Malgun Gothic", 10.5f);

        public bool Keeps(int index) => list.GetItemChecked(index);

        public KeepForm(IEnumerable<string> names, bool hideFromCapture) : base("쪽핀 잠근 채로 둘 메모", 480, 440)
        {
            HandleCreated += (s, e) => Desktop.HideFromCapture(this, hideFromCapture);
            TopMost = true;
            Controls.Add(new Label { Text = "표시한 메모는 계속 잠겨 있습니다.\n표시를 빼면 암호 없이 읽을 수 있는 보통 파일로 바뀝니다.", ForeColor = Muted, Location = new Point(Px(30), Px(62)), Size = new Size(ClientSize.Width - Px(56), Px(42)) });
            list = new CheckedListBox { BorderStyle = BorderStyle.None, CheckOnClick = true, IntegralHeight = false, Font = item, BackColor = BackColor, ForeColor = Ink, Location = new Point(Px(40), Px(122)), Size = new Size(ClientSize.Width - Px(80), ClientSize.Height - Px(212)), AccessibleName = "잠근 채로 둘 메모" };
            foreach (var name in names) list.Items.Add(name, true);
            Controls.Add(list);
            new DarkScroll(list, at => list.TopIndex = at);
            AcceptButton = MakeButton("확인", DialogResult.OK, ClientSize.Width - Px(112), ClientSize.Height - Px(58), 82, Theme.P.Accent, Theme.P.AccentText);
            CancelButton = MakeButton("취소", DialogResult.Cancel, ClientSize.Width - Px(202), ClientSize.Height - Px(58), 82, Theme.P.Button, Theme.P.Text);
            if (list.Items.Count > 0) list.SelectedIndex = 0;
            ActiveControl = list;
            if (Theme.Dark) list.HandleCreated += (s, e) => Theme.ScrollBars(list);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawAt(e.Graphics, "잠근 채로 둘 메모", heading, 30, 46, Ink);
            DrawBox(e.Graphics, new Rectangle(Px(30), Px(112), ClientSize.Width - Px(60), ClientSize.Height - Px(192)), Edge, 5);
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { heading.Dispose(); item.Dispose(); }
        }
    }
}
