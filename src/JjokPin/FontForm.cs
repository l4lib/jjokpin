using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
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

    /// <summary>글꼴 설정 창. 글꼴은 모든 메모에, 크기는 새 메모에 쓴다.</summary>
    sealed class FontForm : CardForm
    {
        static readonly int[] Sizes = { 13, 15, 17, 19, 21, 24, 28 }; // 화면 px (pt = px × 0.75)

        readonly ComboBox family, size;
        readonly List<KeyValuePair<string, string>> choices = Fonts.Choices();
        readonly string saved;
        readonly float savedSize;
        readonly Font heading = new Font("Malgun Gothic", 16.5f, FontStyle.Bold);
        readonly Font strong = new Font("Malgun Gothic", 10.5f, FontStyle.Bold);
        readonly Font choice = new Font("Malgun Gothic", 12f);
        readonly Font tiny = new Font("Malgun Gothic", 9f);
        Font title, body;

        // 고르지 않았으면 저장된 값을 그대로 돌려준다(이 PC 에 없는 글꼴을 지우지 않게)
        public string Family => family.SelectedIndex >= 0 && family.SelectedIndex != savedIndex ? choices[family.SelectedIndex].Value : saved;
        public float PointSize => size.SelectedIndex >= 0 && size.SelectedIndex != savedSizeIndex ? Sizes[size.SelectedIndex] * 0.75f : savedSize;

        readonly int savedIndex, savedSizeIndex;

        // 배율이 커서 창이 화면보다 크면 모자라는 만큼 미리보기를 줄이고 단추를 올린다
        int Short => Math.Max(0, Px(540) - ClientSize.Height);

        public FontForm(string currentFamily, float currentSize) : base("쪽핀 글꼴", 535, 540)
        {
            saved = currentFamily;
            savedSize = currentSize;
            ShowInTaskbar = false;
            family = MakeCombo("글꼴", 112);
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
            size = MakeCombo("새 메모 기본 글자 크기", 218);
            size.Items.AddRange(Sizes.Select(s => (object)(s + " px")).ToArray());
            savedSizeIndex = Array.FindIndex(Sizes, s => Math.Abs(s * 0.75f - currentSize) < 0.4f);
            size.SelectedIndex = savedSizeIndex;
            var cancel = MakeButton("취소", DialogResult.Cancel, Px(326), Px(484) - Short, 82, Theme.P.Button, Theme.P.Text);
            var ok = MakeButton("확인", DialogResult.OK, Px(416), Px(484) - Short, 82, Theme.P.Accent, Theme.P.AccentText);
            AcceptButton = ok;
            CancelButton = cancel;
            family.SelectedIndexChanged += (s, e) => Preview();
            size.SelectedIndexChanged += (s, e) => Preview();
            Preview();
        }

        ComboBox MakeCombo(string name, int y)
        {
            var combo = new FlatCombo
            {
                DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat, DrawMode = DrawMode.OwnerDrawFixed,
                Font = choice, BackColor = BackColor, ForeColor = Ink, AccessibleName = name, ItemHeight = Px(38),
                Location = new Point(Px(37), Px(y) + Px(2)), Width = Px(461), MaxDropDownItems = 8,
            };
            combo.DrawItem += (s, e) =>
            {
                using (var back = new SolidBrush((e.State & DrawItemState.ComboBoxEdit) == 0 && (e.State & DrawItemState.Selected) != 0
                           ? Theme.Rgb(Theme.P.SurfaceHover) : BackColor))
                    e.Graphics.FillRectangle(back, e.Bounds);
                if (e.Index >= 0)
                    TextRenderer.DrawText(e.Graphics, combo.Items[e.Index].ToString(), choice, Rectangle.FromLTRB(e.Bounds.Left + Px((e.State & DrawItemState.ComboBoxEdit) != 0 ? 10 : 14), e.Bounds.Top, e.Bounds.Right, e.Bounds.Bottom),
                        SystemInformation.HighContrast && (e.State & DrawItemState.Selected) != 0 ? SystemColors.WindowText : Ink,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            };
            Controls.Add(combo);
            // 콤보 자신의 네모 테두리는 잘라내고 둥근 테두리를 바탕에 그린다
            combo.HandleCreated += (s, e) => combo.Region = new Region(new Rectangle(2, 2, combo.Width - 4, combo.Height - 4));
            return combo;
        }

        void Preview()
        {
            var oldTitle = title;
            var oldBody = body;
            body = Fonts.Make(Family, PointSize, false);
            title = Fonts.Make(Family, PointSize * 20f / 17f, true);
            oldTitle?.Dispose();
            oldBody?.Dispose();
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            DrawAt(g, "글꼴 설정", heading, 35, 52, Ink);
            DrawAt(g, "글꼴", strong, 35, 97, Muted);
            DrawAt(g, "새 메모 기본 글자 크기", strong, 35, 203, Muted);
            if (Short == 0) DrawAt(g, "글꼴은 모든 메모에, 크기는 새 메모에 적용해요.", tiny, 35, 486, Muted);
            DrawBox(g, new Rectangle(Px(35), Px(112), Px(465), Px(48)), Edge, 5);
            DrawBox(g, new Rectangle(Px(35), Px(218), Px(465), Px(48)), Edge, 5);
            var card = new Rectangle(Px(35), Px(323), Px(465), Px(133) - Short);
            if (card.Bottom < Px(394)) return; // 첫 줄도 안 들어가면 미리보기를 뺀다
            DrawAt(g, "미리보기", strong, 35, 306, Muted);
            var high = SystemInformation.HighContrast;
            using (var path = Shapes.Rounded(card, Px(7)))
            using (var back = new SolidBrush(high ? SystemColors.Window : Theme.Rgb(Theme.Dark ? Theme.P.DarkBody : Palette.NoteBody[0])))
            using (var bar = new SolidBrush(high ? SystemColors.Control : Theme.Rgb(Theme.Dark ? Theme.P.DarkBar : Palette.NoteBar[0])))
            {
                g.FillPath(back, path);
                g.SetClip(path);
                g.FillRectangle(bar, card.X, card.Y, card.Width, Px(32));
            }
            var ink = high ? SystemColors.WindowText : Ink;
            DrawAt(g, "쪽핀 · 100%", tiny, 52, 343, high ? SystemColors.ControlText : Theme.Rgb(Theme.P.BarText));
            // 줄 자리는 글자 크기를 따라 내려간다(17px 이면 388·419·443).
            // 글자는 잘라낼 수 없어(GDI) 미리보기 안에 다 들어가는 줄만 쓴다
            var px = PointSize / 0.75f;
            var first = Math.Max(388f, 355f + px * 1.3f);
            var second = first + px * 1.82f;
            var third = second + px * 1.42f;
            void Line(string text, Font font, float baseline)
            {
                if (Menus.S((int)Math.Round(baseline + px * 0.3f)) <= card.Bottom) DrawAt(g, text, font, 52, (int)Math.Round(baseline), ink);
            }
            Line("오늘의 할 일", title, first);
            Line("기획안 한 번 더 읽기", body, second);
            Line("오후 3시 회의 준비", body, third);
            g.ResetClip();
        }

        protected override void Dispose(bool disposing)
        {
            base.Dispose(disposing);
            if (!disposing) return;
            foreach (var f in new[] { heading, strong, choice, tiny, title, body }) f?.Dispose();
        }
    }
}
