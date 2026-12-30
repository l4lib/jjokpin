using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>노트 목록. 누르거나 Enter 를 치면 그 메모가 앞으로 오고, 오른쪽 클릭이나 메뉴 키로 메뉴를 연다.</summary>
    sealed class ListForm : CardForm
    {
        sealed class Row
        {
            public NoteForm Form;
            public Reveal Reveal;
            public Note Note => Form.Note;
            // 화면 낭독기가 읽는 이름
            public override string ToString() => NoteList.Title(Note, Reveal) + ", " + Palette.ColorNames[Note.Meta.Color] + (Note.Meta.Hidden ? ", 숨김" : "");
        }

        // 오른쪽 클릭, 메뉴 키, Shift+F10 은 모두 WM_CONTEXTMENU 로 온다. 키보드로 열면 자리가 (-1, -1)이다
        sealed class MenuList : ListBox
        {
            public Action<Point?> Menu;

            protected override void WndProc(ref Message m)
            {
                if (m.Msg != 0x7B) { base.WndProc(ref m); return; }
                var at = unchecked((int)m.LParam.ToInt64());
                Menu(at == -1 ? (Point?)null : PointToClient(new Point((short)(at & 0xFFFF), (short)(at >> 16))));
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] static extern int SetWindowTheme(IntPtr hWnd, string app, string id);

        readonly TrayApp app;
        readonly Func<IEnumerable<NoteForm>> notes;
        readonly Func<Reveal> reveal;
        readonly TextBox search;
        readonly RoundCheck hidden;
        readonly MenuList list;
        ContextMenuStrip menu;
        readonly Label empty;
        readonly Font heading = new Font("Malgun Gothic", 16.5f, FontStyle.Bold);
        readonly Font strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        readonly Font name = new Font("Malgun Gothic", 12f, FontStyle.Bold);
        readonly Font small = new Font("Malgun Gothic", 9f);
        readonly Font tiny = new Font("Malgun Gothic", 8.25f);

        // 화면이 좁으면 오른쪽 칸과 체크 상자를 오른쪽 끝에 맞춰 당긴다
        int Narrow => Math.Max(0, Px(940) - ClientSize.Width);
        // 화면이 낮으면 맨 아래 안내 글을 닫기 단추와 함께 올린다
        int Short => Math.Max(0, Px(610) - ClientSize.Height);
        // 줄 하나도 다 보이지 않을 만큼 낮으면 제목과 설명을 빼고 그만큼 올린다(배율 100% 로 센 값)
        int Lift => ClientSize.Height < Px(368) ? 85 : 0;
        // 검색 칸. 글을 칠 수 없을 만큼 좁아지면 체크 상자 바로 앞까지 넓힌다. 그래도 좁으면 체크 상자를 뺀다(숨긴 메모도 나온다)
        bool Tiny => ClientSize.Width < Px(321);
        int SearchBox => Narrow <= Px(324) ? Px(500) - Narrow : ClientSize.Width - Px(Tiny ? 72 : 225);

        public ListForm(TrayApp app, Func<IEnumerable<NoteForm>> notes, Func<Reveal> reveal, bool hideFromCapture) : base("쪽핀 노트 목록", 940, 610)
        {
            this.app = app;
            this.notes = notes;
            this.reveal = reveal;
            HandleCreated += (s, e) => Desktop.HideFromCapture(this, hideFromCapture && reveal() != Reveal.Plain);
            var w = ClientSize.Width;
            var h = ClientSize.Height;
            search = new TextBox { BorderStyle = BorderStyle.None, Font = small, BackColor = BackColor, ForeColor = Ink, AccessibleName = "제목이나 내용 검색" };
            search.Location = new Point(Px(80), Px(97 - Lift) + (Px(44) - search.PreferredHeight) / 2);
            search.Width = SearchBox - Px(56);
            search.HandleCreated += (s, e) => SendMessage(search.Handle, 0x1501, (IntPtr)1, "제목이나 내용 검색"); // EM_SETCUEBANNER
            hidden = new RoundCheck { Text = "숨긴 메모 포함", Checked = true, Font = small, Visible = !Tiny, Location = new Point(w - Px(166), Px(110 - Lift)), Size = new Size(Px(126), Px(18)), TextAt = Px(24) };
            hidden.BackColor = Theme.Rgb(Theme.P.SurfaceHover);
            list = new MenuList
            {
                DrawMode = DrawMode.OwnerDrawVariable, BorderStyle = BorderStyle.None, IntegralHeight = false,
                BackColor = BackColor, ForeColor = Ink, Location = new Point(Px(36), Px(198 - Lift)), // 스크롤 막대는 오른쪽 여백에 둔다(생겨도 열이 안 밀리게)
                Size = new Size(w - Px(72) + SystemInformation.VerticalScrollBarWidth, h - Px(198 - Lift) - Px(88)),
                AccessibleName = "메모 목록",
            };
            empty = new Label { Font = small, ForeColor = Muted, TextAlign = ContentAlignment.MiddleCenter, Location = list.Location, Size = list.Size, Visible = false };
            Controls.AddRange(new Control[] { search, hidden, empty, list });
            new DarkScroll(list, at => list.TopIndex = at);
            var close = MakeButton("닫기", DialogResult.Cancel, w - Px(118), h - Px(65), 82, Theme.P.Button, Theme.P.Text);
            close.Click += (s, e) => Close();
            CancelButton = close;

            search.TextChanged += (s, e) => Reload();
            hidden.CheckedChanged += (s, e) => Reload();
            // 행 간격: 첫 행 75px, 그 아래는 82px
            list.MeasureItem += (s, e) => e.ItemHeight = Px(e.Index == 0 ? 75 : 82);
            list.DrawItem += DrawRow;
            if (Theme.Dark) list.HandleCreated += (s, e) => SetWindowTheme(list.Handle, "DarkMode_Explorer", null);
            list.MouseUp += (s, e) =>
            {
                var at = list.IndexFromPoint(e.Location);
                if (e.Button == MouseButtons.Left && at >= 0 && list.GetItemRectangle(at).Contains(e.Location)) Raise(at);
            };
            list.Menu = at => OpenMenu(at);
            KeyDown += (s, e) =>
            {
                var row = (list.Focused || search.Focused) && list.Visible ? list.SelectedItem as Row : null;
                // 검색 칸의 Delete 는 글자를 지운다
                if (row != null && (e.KeyData == Keys.F2 || e.KeyData == Keys.Delete && list.Focused))
                {
                    e.SuppressKeyPress = true;
                    if (row.Form.IsDisposed) { Reload(); return; }
                    if (e.KeyCode == Keys.F2) app.AskTitle(row.Form, true); else row.Form.AskDelete(this, true);
                    After();
                    return;
                }
                if (e.KeyCode == Keys.Enter && (list.Focused || search.Focused) && list.Items.Count > 0)
                {
                    e.SuppressKeyPress = true;
                    Raise(Math.Max(0, list.SelectedIndex));
                }
                else if (e.KeyCode == Keys.Down && search.Focused && list.Items.Count > 0) { e.SuppressKeyPress = true; list.Focus(); list.SelectedIndex = 0; }
            };
            Activated += (s, e) => Reload();
            Reload();
            ActiveControl = search;
        }

        void OpenMenu(Point? where)
        {
            var at = where == null ? list.SelectedIndex : list.IndexFromPoint(where.Value);
            if (at < 0 || at >= list.Items.Count || where != null && !list.GetItemRectangle(at).Contains(where.Value)) return;
            list.SelectedIndex = at; // 키보드로 열 때 고른 줄이 화면 밖이면 보이는 곳으로 온다
            var row = (Row)list.Items[at];
            if (row.Form.IsDisposed) { Reload(); return; }
            list.Focus();
            menu?.Dispose();
            menu = row.Form.ListMenu(this, After);
            var r = list.GetItemRectangle(at);
            menu.Show(list, where ?? new Point(r.X + Px(45), r.Y + Px(38)));
            if (where == null) menu.Items.Cast<ToolStripItem>().First(i => i.Available).Select();
        }

        void After() { if (!IsDisposed && Visible) Reload(); }

        void Raise(int index)
        {
            var row = (Row)list.Items[index];
            if (row.Form.IsDisposed) { Reload(); return; }
            row.Form.BringUp();
            list.Invalidate();
        }

        public void Reload()
        {
            var selected = (list.SelectedItem as Row)?.Form;
            var was = list.SelectedIndex;
            var top = list.TopIndex;
            var show = reveal();
            var rows = notes()
                .Where(f => (hidden.Checked || !f.Note.Meta.Hidden) && NoteList.Matches(f.Note, search.Text, show))
                .OrderByDescending(f => f.Note.Modified)
                .Select(f => (object)new Row { Form = f, Reveal = show }).ToArray();
            list.BeginUpdate();
            list.Items.Clear();
            list.Items.AddRange(rows);
            var at = Array.FindIndex(rows, r => ((Row)r).Form == selected);
            if (rows.Length > 0) list.SelectedIndex = at >= 0 ? at : Math.Max(0, Math.Min(was, rows.Length - 1)); // 고른 메모가 목록에서 빠졌으면 그 자리의 줄
            list.EndUpdate();
            if (top < rows.Length) list.TopIndex = top; // 다시 그리기를 켠 뒤에 넣어야 목록이 맨 위로 돌아가지 않는다
            empty.Text = search.Text.Trim().Length > 0 ? "찾는 메모가 없어요." : "보여 줄 메모가 없어요.";
            empty.Visible = rows.Length == 0;
            list.Visible = rows.Length > 0;
        }

        void Fill(Graphics g, Color color, Rectangle r, int radius)
        {
            using (var b = new SolidBrush(color))
            using (var path = Shapes.Rounded(r, Px(radius)))
                g.FillPath(b, path);
        }

        void DrawRow(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var row = (Row)list.Items[e.Index];
            var note = row.Note;
            var g = e.Graphics;
            var high = SystemInformation.HighContrast;
            var on = (e.State & DrawItemState.Selected) != 0;
            var ink = high && on ? SystemColors.HighlightText : Ink;
            var soft = high ? ink : Muted;
            var r = e.Bounds;
            using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, r);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // 열 자리는 스크롤 막대가 있든 없든 같다
            var span = list.Width - SystemInformation.VerticalScrollBarWidth;
            var box = new Rectangle(r.X, r.Y, span - 1, Px(68));
            if (on) Fill(g, Theme.Rgb(Theme.P.SurfaceHover), box, 7);
            else if (note.Meta.Hidden && !Theme.Dark && !high) Fill(g, Theme.Rgb(0xF7F9FB), box, 7);
            if (e.Index > 0 && e.Index < list.Items.Count - 1)
                using (var pen = new Pen(Theme.Rgb(Theme.P.Line))) g.DrawLine(pen, r.X, r.Y + Px(75), r.X + span, r.Y + Px(75));
            var swatch = Theme.Rgb(Palette.NoteBody[note.Meta.Color]);
            using (var b = new SolidBrush(swatch)) g.FillEllipse(b, r.X + Px(15), r.Y + Px(26), Px(16), Px(16));
            using (var pen = new Pen(Theme.Rgb(0xC9D0D6))) g.DrawEllipse(pen, r.X + Px(15), r.Y + Px(26), Px(16), Px(16));

            // 오른쪽 칸: 색 이름, 수정 시각, 숨긴 메모의 단추. 좁은 화면에서는 오른쪽 끝에 맞춰 당긴다
            var right = r.X + span - Px(868);
            const TextFormatFlags flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine;
            var chip = new Rectangle(right + Px(616), r.Y + Px(23), Px(68), Px(24));
            Fill(g, swatch, chip, 12);
            TextRenderer.DrawText(g, Palette.ColorNames[note.Meta.Color], small, new Point(chip.X + Px(19), r.Y + Px(27)), Theme.Rgb(Palette.Light.Text), flags);
            TextRenderer.DrawText(g, NoteList.When(note.Modified, DateTime.Now), small, new Point(right + Px(714), r.Y + Px(26)), note.Meta.Hidden ? soft : ink, flags);

            var width = Math.Max(Px(120), chip.X - (r.X + Px(45)) - Px(12));
            var title = NoteList.Title(note, row.Reveal);
            var badge = note.Meta.Hidden ? Px(56) : 0;
            var titleWidth = Math.Min(TextRenderer.MeasureText(title, name, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding).Width + Px(2), width - badge);
            TextRenderer.DrawText(g, title, name, new Rectangle(r.X + Px(45), r.Y + Px(13), titleWidth, Px(24)), note.Meta.Hidden ? soft : ink, flags);
            TextRenderer.DrawText(g, NoteList.Preview(note, row.Reveal), small, new Rectangle(r.X + Px(45), r.Y + Px(40), width, Px(20)), soft, flags);
            if (!note.Meta.Hidden) return;
            var tag = new Rectangle(r.X + Px(55) + titleWidth, r.Y + Px(13), Px(46), Px(21));
            Fill(g, Theme.Rgb(Theme.P.Button), tag, 10);
            TextRenderer.DrawText(g, "숨김", tiny, tag, Ink, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            var show = new Rectangle(right + Px(786), r.Y + Px(18), Px(78), Px(31));
            Fill(g, Theme.Rgb(Theme.P.Button), show, 5);
            TextRenderer.DrawText(g, "다시 보이기", tiny, show, Ink, flags | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Lift == 0) DrawAt(e.Graphics, "노트 목록", heading, 36, 48, Ink);
            if (Lift == 0) DrawAt(e.Graphics, "메모를 누르면 앞으로 옵니다. 오른쪽 클릭하면 제목, 색, 잠금 등을 바꿀 수 있어요.", small, 36, 74, Muted);
            DrawAt(e.Graphics, "메모", strong, 52, 174 - Lift, Muted);
            DrawAt(e.Graphics, "색", strong, 654 - (int)(Narrow / Menus.Scale), 174 - Lift, Muted);
            DrawAt(e.Graphics, "수정한 시각", strong, 750 - (int)(Narrow / Menus.Scale), 174 - Lift, Muted);
            DrawAt(e.Graphics, "숨긴 메모는 ‘숨긴 메모 포함’을 켜고 ‘다시 보이기’를 누르면 목록에 돌아와요.", small, 36, 558 - (int)(Short / Menus.Scale), Muted);
            DrawBox(e.Graphics, new Rectangle(Px(36), Px(97 - Lift), SearchBox, Px(44)), Edge, 5);
            if (!Tiny) Fill(e.Graphics, Theme.Rgb(Theme.P.SurfaceHover), new Rectangle(ClientSize.Width - Px(181), Px(98 - Lift), Px(145), Px(42)), 5);
            using (var pen = new Pen(Muted, Menus.Scale * 1.5f))
            {
                e.Graphics.DrawEllipse(pen, Px(50), Px(111 - Lift), Px(13), Px(13));
                e.Graphics.DrawLine(pen, Px(61), Px(122 - Lift), Px(67), Px(128 - Lift));
            }
            using (var pen = new Pen(Theme.Rgb(Theme.P.Line)))
            {
                e.Graphics.DrawLine(pen, Px(36), Px(186 - Lift), ClientSize.Width - Px(36), Px(186 - Lift));
                e.Graphics.DrawLine(pen, Px(36), ClientSize.Height - Px(86), ClientSize.Width - Px(36), ClientSize.Height - Px(86));
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            menu?.Dispose();
            foreach (var f in new[] { heading, strong, name, small, tiny }) f.Dispose();
        }
    }
}
