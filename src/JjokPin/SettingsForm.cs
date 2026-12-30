using System;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    enum SettingsTab { General, Look, Hotkeys, Lock, Update, About }

    /// <summary>설정 창 하나. 왼쪽에서 고르고 오른쪽에서 바꾼다. 확인을 눌러야 적용한다.</summary>
    sealed class SettingsForm : CardForm
    {
        const int Left0 = 206, Foot = 62;
        readonly Font title = new Font("Malgun Gothic", 15f, FontStyle.Bold), item = new Font("Malgun Gothic", 10.5f), chosen = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        readonly SettingsPage[] pages;
        readonly ListBox side;

        public GeneralPage General => (GeneralPage)pages[0];
        public LookPage Look => (LookPage)pages[1];
        public HotkeysPage Hotkeys => (HotkeysPage)pages[2];
        public LockPage Lock => (LockPage)pages[3];

        /// <param name="free">다른 프로그램이나 윈도우가 쓰고 있지 않은 조합인지.</param>
        /// <param name="apply">바꾼 것을 적용한다. 끝내지 못했으면 false 를 주고 창을 닫지 않는다.</param>
        public SettingsForm(SettingsTab tab, Func<HotkeyCombo, bool> free, Func<SettingsForm, bool> apply, params SettingsPage[] pages) : base("쪽핀 설정", 706, 520)
        {
            this.pages = pages;
            ShowInTaskbar = false;
            TopMost = true; // 항상 위에 고정한 메모에 가리지 않게. 다른 프로그램을 열 때는 내린다(SettingsPage.Outside)
            side = new ListBox
            {
                AccessibleName = "설정 목록", BorderStyle = BorderStyle.None, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Px(36), IntegralHeight = false,
                Location = new Point(Px(18), Px(72)), Size = new Size(Px(162), Px(36) * pages.Length), BackColor = BackColor, ForeColor = Ink, Font = item,
            };
            side.Items.AddRange(pages.Select(p => (object)p.AccessibleName).ToArray());
            side.DrawItem += DrawSide;
            side.GotFocus += (s, e) => side.Invalidate();
            side.LostFocus += (s, e) => side.Invalidate();
            side.SelectedIndexChanged += (s, e) => { for (var i = 0; i < pages.Length; i++) pages[i].Visible = i == side.SelectedIndex; side.Invalidate(); };
            Controls.Add(side);
            foreach (var p in pages)
            {
                p.Visible = false;
                p.Location = new Point(Px(Left0), Px(30));
                p.Size = new Size(ClientSize.Width - Px(Left0) - Px(10), ClientSize.Height - Px(30) - Px(Foot + 8));
                p.Spread();
                Controls.Add(p);
            }
            var cancel = MakeButton("취소", DialogResult.Cancel, ClientSize.Width - Px(202), ClientSize.Height - Px(52), 82, Theme.P.Button, Theme.P.Text);
            var ok = MakeButton("확인", DialogResult.None, ClientSize.Width - Px(110), ClientSize.Height - Px(52), 82, Theme.P.Accent, Theme.P.AccentText);
            ok.Click += (s, e) =>
            {
                var problem = Hotkeys.Problem(free);
                if (problem != null) { Go(SettingsTab.Hotkeys); problem(); }
                else if (apply(this)) DialogResult = DialogResult.OK;
            };
            AcceptButton = ok;
            CancelButton = cancel;
            Go(tab);
            ActiveControl = side;
        }

        public void Go(SettingsTab tab) => side.SelectedIndex = (int)tab;

        // 다른 프로그램을 여느라 내려갔다가 돌아왔다
        protected override void OnActivated(EventArgs e) { base.OnActivated(e); Desktop.OnTop(this, true, false); }

        void DrawSide(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            var on = (e.State & DrawItemState.Selected) != 0; // 고른 칸이 바뀌는 중에는 SelectedIndex 가 아직 앞 칸일 수 있다
            var high = SystemInformation.HighContrast;
            using (var back = new SolidBrush(BackColor)) e.Graphics.FillRectangle(back, e.Bounds);
            var box = new RectangleF(e.Bounds.X + 1, e.Bounds.Y + Px(1), e.Bounds.Width - 3, e.Bounds.Height - Px(3));
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (on)
                using (var path = Shapes.Rounded(box, Px(5)))
                using (var fill = new SolidBrush(high ? SystemColors.Highlight : Theme.Rgb(Theme.P.SurfaceHover)))
                using (var edge = new Pen(high ? SystemColors.WindowText : Theme.Rgb(Theme.P.Accent), Menus.Scale * 1.4f))
                {
                    e.Graphics.FillPath(fill, path);
                    if (side.Focused) e.Graphics.DrawPath(edge, path); // 키보드가 어디 있는지
                }
            TextRenderer.DrawText(e.Graphics, side.Items[e.Index].ToString(), on ? chosen : item, new Rectangle(e.Bounds.X + Px(14), e.Bounds.Y, e.Bounds.Width - Px(14), e.Bounds.Height - Px(1)), on && high ? SystemColors.HighlightText : Ink,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            DrawAt(e.Graphics, "설정", title, 32, 50, Ink);
            using (var pen = new Pen(Theme.Rgb(Theme.P.Line)))
            {
                e.Graphics.DrawLine(pen, Px(190), Px(24), Px(190), ClientSize.Height - Px(Foot + 4));
                e.Graphics.DrawLine(pen, Px(18), ClientSize.Height - Px(Foot), ClientSize.Width - Px(18), ClientSize.Height - Px(Foot));
            }
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (disposing) { title.Dispose(); item.Dispose(); chosen.Dispose(); }
        }
    }
}
