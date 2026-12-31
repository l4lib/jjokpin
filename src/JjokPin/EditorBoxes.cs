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
    /// <summary>
    /// 체크 칸: 글자(- [ ])는 바탕색으로 칠해 자리만 두고, 윈도우가 글을 그린 바로 뒤에 그 자리에 네모를 그린다.
    /// 글은 그대로라 저장, 복사, 검색, 되돌리기는 달라지지 않는다.
    /// </summary>
    sealed partial class NoteEditor
    {
        struct Box { public int Lead, Start; public bool On; } // 가릴 글자의 처음(- 또는 [), [ 의 자리, 체크했는지
        struct Drawn { public Rectangle At; public int Start; }

        readonly List<Box> boxes = new List<Box>(); // styledText 의 자리
        readonly List<Drawn> drawn = new List<Drawn>(); // 지금 화면에 그려져 있는 네모
        bool bare;   // 고른 글의 체크 칸 글자를 보이게 해 두었다(복사한 서식에 바탕색 글자가 남지 않게)
        bool spaced; // 지금 누른 키가 띄어 쓰는 키다
        bool flipping; // 체크 칸의 한 글자만 바꾸는 중이다. 고른 글을 보이게 하면 모든 칸을 다시 꾸미게 되어 칸이 많을 때 느리다
        int editLength; // 마지막으로 고친 것을 알았을 때의 글 길이
        int madeAt = -1, madeLength; // 저절로 만든 체크 칸을 되돌리면 커서를 둘 자리와 그때의 글 길이
        Rectangle pressed; // 누르고 있는 네모
        /// <summary>네모를 그리지 못해 [ ] 글자를 그대로 보이기로 했다(시험에서 본다).</summary>
        public bool BoxesOff { get; private set; }

        [StructLayout(LayoutKind.Sequential)] struct TextRange { public int Min, Max; public IntPtr Text; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref TextRange lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, ref Point wParam, IntPtr lParam);
        [DllImport("gdi32.dll")] static extern bool BitBlt(IntPtr to, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, int how);
        [DllImport("user32.dll")] static extern bool HideCaret(IntPtr hWnd);
        [DllImport("user32.dll")] static extern bool ShowCaret(IntPtr hWnd);

        void FindBoxes()
        {
            boxes.Clear();
            var lead = new MdRun { Start = -1 };
            foreach (var r in styledRuns)
            {
                if ((r.Style & MdStyle.Check) == 0) continue;
                if ((r.Style & MdStyle.Box) == 0) { lead = r; continue; }
                boxes.Add(new Box { Lead = lead.Start >= 0 && lead.Start + lead.Length == r.Start ? lead.Start : r.Start, Start = r.Start, On = styledText[r.Start + 1] != ' ' });
            }
            if (boxes.Count == 0) drawn.Clear(); // 네모가 없는 글에서는 그리지 않으므로 여기서 지운다
        }

        // 막 고친 곳이 체크 칸에 닿았는지. 칸이 깨졌으면 바탕색으로 칠한 글자가 안 보이는 채 남으므로 바로 다시 꾸민다
        bool Broke() => styledText != null && boxes.Any(b => b.Start + 3 >= head && b.Lead <= styledText.Length - tail);

        // ── 그리기 ──

        void PaintWithBoxes(ref Message m)
        {
            // 커서는 화면의 색을 뒤집어 그리므로, 그 위에 그리는 동안 숨긴다
            var caret = HideCaret(Handle);
            try
            {
                base.WndProc(ref m);
                if (stopped == 0 && !BoxesOff && styledText != null) DrawBoxes(); else drawn.Clear();
            }
            catch (Exception) { ShowLetters(); }
            finally { if (caret) ShowCaret(Handle); }
        }

        // 네모를 그리지 못하면 [ ] 글자라도 보여야 한다
        void ShowLetters()
        {
            BoxesOff = true;
            drawn.Clear();
            BeginInvoke((Action)RestyleAll);
        }

        void DrawBoxes()
        {
            drawn.Clear();
            var client = ClientRectangle;
            Point first = Point.Empty, last = new Point(client.Right - 1, client.Bottom - 1);
            int from = (int)SendMessage(Handle, 0xD7, IntPtr.Zero, ref first), to = (int)SendMessage(Handle, 0xD7, IntPtr.Zero, ref last); // EM_CHARFROMPOS
            // 아직 다시 꾸미지 않은 글이면 고친 곳 앞은 그대로, 뒤는 늘어난 만큼 옮겨 그린다. 고친 곳에 걸친 칸은 곧 다시 꾸민다
            // 방금 고친 것을 아직 듣지 못했으면 커서 자리도 고친 곳으로 본다. 들은 뒤의 커서는 다른 줄을 고르러 간 것일 수 있다
            var heard = pending && TextLength == editLength;
            int same = heard ? head : Math.Min(head, caretHead), after = styledText.Length - (heard ? tail : Math.Min(tail, caretTail)), moved = TextLength - styledText.Length;
            var whole = !pending && moved == 0;
            var at = Selected();
            float px;
            using (var g = Graphics.FromHwnd(Handle))
            {
                px = bodyFont.SizeInPoints * g.DpiY / 72f;
                int? baseline = null;
                foreach (var b in boxes)
                {
                    int shift = whole || b.Start + 3 <= same ? 0 : b.Lead >= after ? moved : int.MinValue;
                    if (shift == int.MinValue || b.Start + shift + 3 < from || b.Lead + shift > to || !Holds(b.Start + shift, b.On)) continue;
                    var place = Where(b.Start + shift);
                    if (baseline == null) baseline = Baseline(b.Start + shift, place, px);
                    DrawBox(g, b, shift, place, place.Y + baseline.Value, px, Focused ? at : new Range());
                }
            }
        }

        Point Where(int index)
        {
            var at = Point.Empty;
            SendMessage(Handle, 0xD6, ref at, (IntPtr)index); // EM_POSFROMCHAR
            return at;
        }

        // 그 자리의 글자가 정말 이 체크 칸인지
        bool Holds(int start, bool on)
        {
            var range = new TextRange { Min = start, Max = start + 3, Text = Marshal.AllocHGlobal(8) };
            try
            {
                var length = (int)SendMessage(Handle, 0x44B, IntPtr.Zero, ref range); // EM_GETTEXTRANGE
                var now = Marshal.PtrToStringUni(range.Text, Math.Max(0, Math.Min(3, length)));
                return on ? now == "[x]" || now == "[X]" : now == "[ ]";
            }
            finally { Marshal.FreeHGlobal(range.Text); }
        }

        // 글자 밑줄 자리(줄 위끝에서). 줄 간격을 늘린 만큼 어디에 붙는지는 윈도우에 묻는다
        int Baseline(int index, Point place, float px)
        {
            ITextDocument document = null;
            try
            {
                document = Document();
                var range = document.Range(index, index);
                int x, y, found = range.GetPoint(32 | 24, out x, out y); // tomStart, TA_BASELINE
                Marshal.ReleaseComObject(range);
                var below = PointToClient(new Point(x, y)).Y - place.Y;
                if (found == 0 && below > 0 && below < 4 * px) return below;
            }
            catch (Exception) { }
            finally { if (document != null) Marshal.ReleaseComObject(document); }
            var family = bodyFont.FontFamily;
            return (int)Math.Round(px * family.GetCellAscent(bodyFont.Style) / family.GetEmHeight(bodyFont.Style));
        }

        void DrawBox(Graphics screen, Box b, int shift, Point place, int baseline, float px, Range picked)
        {
            // 일부만 골랐으면 네모는 보통 색으로 그린다
            int lead = b.Lead + shift, open = b.Start + shift;
            var selected = picked.Min <= open && picked.Max >= open + 3;
            var side = Math.Max(9, (int)Math.Round(px * 0.88f));
            var at = new Rectangle(place.X, baseline - (int)Math.Round(px * 0.36f + side / 2f), side, side);
            var highlight = SystemColors.Highlight;
            if (picked.Min < open + 3 && picked.Max > lead)
            {
                // 고른 글은 윈도우가 글자색을 바꿔 그리므로 - [ ] 글자가 보인다. 그 자리를 고른 색으로 덮는다
                var letters = Rectangle.FromLTRB(Where(Math.Max(lead, picked.Min)).X, baseline - (int)(px * 0.95f), Where(Math.Min(open + 3, picked.Max)).X, baseline + (int)(px * 0.3f));
                var painted = Under(screen, letters, baseline, ref highlight);
                using (var fill = new SolidBrush(highlight)) screen.FillRectangle(fill, painted);
            }
            // 다 그린 그림을 한 번에 올려 깜빡이지 않게 한다
            using (var tile = new Bitmap(side, side))
            {
                using (var g = Graphics.FromImage(tile))
                {
                    var back = selected ? highlight : BackColor;
                    var ink = selected ? SystemColors.HighlightText : ForeColor;
                    var soft = selected ? ink : Soft();
                    g.Clear(back);
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    var line = Math.Max(1f, side / 12f);
                    using (var path = Shapes.Rounded(new RectangleF(line / 2, line / 2, side - line - 0.5f, side - line - 0.5f), side / 5f))
                    {
                        if (b.On) using (var fill = new SolidBrush(soft)) g.FillPath(fill, path);
                        using (var edge = new Pen(soft, line)) g.DrawPath(edge, path);
                    }
                    if (b.On)
                        using (var tick = new Pen(back, Math.Max(1.5f, side / 7f)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                            g.DrawLines(tick, new[] { new PointF(side * .25f, side * .52f), new PointF(side * .43f, side * .69f), new PointF(side * .75f, side * .32f) });
                }
                screen.DrawImageUnscaled(tile, at.Location);
            }
            drawn.Add(new Drawn { At = at, Start = b.Start + shift });
        }

        // 윈도우가 고른 글 밑에 칠한 색과 칠한 자리. 색은 늘 SystemColors.Highlight 인 것은 아니다.
        // 그 자리를 벗어나 칠하면, 고른 것을 풀 때 윈도우가 제 자리만 다시 그려 벗어난 줄이 화면에 남는다
        Rectangle Under(Graphics screen, Rectangle letters, int baseline, ref Color highlight)
        {
            letters.Intersect(ClientRectangle);
            if (letters.Width <= 0 || letters.Height <= 0) return Rectangle.Empty;
            using (var seen = new Bitmap(letters.Width, letters.Height))
            {
                using (var g = Graphics.FromImage(seen))
                {
                    IntPtr to = g.GetHdc(), from = screen.GetHdc();
                    try { BitBlt(to, 0, 0, letters.Width, letters.Height, from, letters.X, letters.Y, 0xCC0020); } // SRCCOPY
                    finally { screen.ReleaseHdc(from); g.ReleaseHdc(to); }
                }
                var count = new Dictionary<int, int>();
                int back = BackColor.ToArgb(), box = Soft().ToArgb(); // 앞서 그린 네모의 색도 뺀다
                for (var y = 0; y < seen.Height; y++)
                    for (var x = 0; x < seen.Width; x++)
                    {
                        var c = seen.GetPixel(x, y).ToArgb();
                        int n;
                        if (c != back && c != box) { count.TryGetValue(c, out n); count[c] = n + 1; }
                    }
                if (count.Count == 0) return Rectangle.Empty;
                var most = count.OrderByDescending(c => c.Value).First().Key;
                highlight = Color.FromArgb(most);
                Func<int, bool> row = y => Enumerable.Range(0, seen.Width).Any(x => seen.GetPixel(x, y).ToArgb() == most);
                Func<int, bool> column = x => Enumerable.Range(0, seen.Height).Any(y => seen.GetPixel(x, y).ToArgb() == most);
                // 글자 밑줄 자리에서 위아래로 이어진 만큼만. 떨어진 것은 옆 줄의 고른 색이다
                int top = Math.Max(0, Math.Min(seen.Height - 1, baseline - 1 - letters.Y)), bottom = top, left = 0, right = seen.Width;
                while (top > 0 && row(top - 1)) top--;
                while (bottom < seen.Height && row(bottom)) bottom++;
                while (left < right && !column(left)) left++;
                while (right > left && !column(right - 1)) right--;
                return Rectangle.FromLTRB(letters.X + left, letters.Y + top, letters.X + right, letters.Y + bottom);
            }
        }

        // ── 고른 글의 체크 칸 글자를 잠깐 보이게 ──

        static void SetInk(ITextDocument document, int start, int end, Color color)
        {
            var range = document.Range(start, end);
            var font = range.GetFont();
            font.SetForeColor(ColorTranslator.ToWin32(color));
            Marshal.ReleaseComObject(font);
            Marshal.ReleaseComObject(range);
        }

        // 복사하거나 잘라낸 글의 서식에 바탕색 글자가 들어가면 붙인 곳에서 안 보인다
        void Bare(int from, int to)
        {
            if (BoxesOff || boxes.Count == 0) return;
            if (pending)
            {
                // 어디가 체크 칸인지 아직 모르니 고른 글을 모두 보이게 하고, 다음에 모두 다시 꾸민다
                var f = new CharFormat2 { dwMask = CfmColor, szFaceName = "", crTextColor = ColorTranslator.ToWin32(ForeColor) };
                f.cbSize = Marshal.SizeOf(typeof(CharFormat2));
                Quietly(() => SendMessage(Handle, 0x444, (IntPtr)1, ref f)); // SCF_SELECTION
                all = true;
                return;
            }
            var inside = boxes.Where(b => b.Lead < to && b.Start + 3 > from).ToList();
            if (inside.Count == 0) return;
            Quietly(() =>
            {
                var document = Document();
                if (document == null) return;
                try { foreach (var b in inside) SetInk(document, Math.Max(from, b.Lead), Math.Min(to, b.Start + 3), ForeColor); }
                finally { Marshal.ReleaseComObject(document); }
            });
            bare = true;
        }

        // 체크 칸 글자 바로 뒤에서 치면 새 글자가 바탕색을 물려받아 보이지 않는다
        void Ink()
        {
            if (boxes.Count == 0 && !pending || !IsHandleCreated) return;
            var at = Selected();
            if (at.Min != at.Max) return;
            var f = new CharFormat2 { szFaceName = "" };
            f.cbSize = Marshal.SizeOf(typeof(CharFormat2));
            SendMessage(Handle, 0x43A, (IntPtr)1, ref f); // EM_GETCHARFORMAT, SCF_SELECTION
            if ((f.dwMask & CfmColor) == 0 || (f.dwEffects & CfmColor) != 0 || f.crTextColor != ColorTranslator.ToWin32(BackColor)) return;
            f.dwMask = CfmColor;
            f.crTextColor = ColorTranslator.ToWin32(ForeColor);
            Quietly(() => SendMessage(Handle, 0x444, (IntPtr)1, ref f));
        }

        // ── 만들기와 바꾸기 ──

        // [] 를 치고 띄어 쓴 줄을 체크 칸으로. 띄어 쓴 것과 따로 되돌아가므로 Ctrl+Z 한 번이면 친 그대로다
        void MakeCheckbox()
        {
            if (IsDisposed || !IsHandleCreated || ReadOnly || Closed || composition.Active) return;
            var at = Selected();
            var edit = at.Min == at.Max ? Markdown.NewCheckbox(Text, at.Min) : null;
            if (edit == null) return;
            madeAt = at.Min;
            madeLength = TextLength;
            Select(edit.Start, edit.Length);
            SelectedText = edit.Text;
            Select(edit.SelectStart, 0);
            Restyle();
        }

        // 되돌리거나 다시 한 뒤 윈도우가 기호를 골라 놓았으면 놓는다. 골라진 채로 치면 그 기호가 지워진다
        void LetGo()
        {
            if (!IsHandleCreated) return;
            var text = Text;
            var at = Selected();
            if (madeAt >= 0 && text.Length == madeLength && Markdown.NewCheckbox(text, madeAt) != null) { Select(madeAt, 0); madeAt = -1; return; }
            var caret = Markdown.AfterUndo(text, at.Min, at.Max - at.Min);
            if (caret >= 0) Select(caret, 0);
        }

        /// <summary>체크 칸을 뒤집는다. 고른 곳과 스크롤은 그대로 둔다.</summary>
        void Flip(int start)
        {
            var text = Text;
            if (start < 0 || Markdown.CheckboxAt(text, start) != start) return;
            var at = Selected();
            var scroll = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref scroll); // EM_GETSCROLLPOS
            var paints = StopPaint();
            try
            {
                Select(start + 1, 1);
                flipping = true;
                try { SelectedText = text[start + 1] == ' ' ? "x" : " "; }
                finally { flipping = false; }
                Select(at.Min, Math.Min(at.Max, text.Length) - at.Min);
                Restyle();
            }
            finally
            {
                SendMessage(Handle, 0x4DE, IntPtr.Zero, ref scroll); // EM_SETSCROLLPOS
                if (paints) StartPaint();
                Invalidate();
            }
        }

        Drawn? BoxAt(Point p)
        {
            foreach (var d in drawn) if (Rectangle.Inflate(d.At, 1, 1).Contains(p)) return d;
            return null;
        }

        // 네모 위에서 누른 것은 글 상자에 주지 않는다. 커서가 칸 안으로 들어가지 않고, 두 번 눌러도 글이 골라지지 않는다
        bool MouseOnBox(ref Message m)
        {
            if (m.Msg != 0x201 && m.Msg != 0x203 && m.Msg != 0x202 && m.Msg != 0x20 || ReadOnly || Closed || drawn.Count == 0 || boxes.Count == 0) return false;
            if (m.Msg == 0x20) // WM_SETCURSOR
            {
                if (((long)m.LParam & 0xFFFF) != 1 || BoxAt(PointToClient(MousePosition)) == null) return false;
                Cursor.Current = Cursors.Hand;
                m.Result = (IntPtr)1;
                return true;
            }
            var raw = unchecked((int)(long)m.LParam);
            var at = new Point((short)(raw & 0xFFFF), (short)(raw >> 16));
            if (m.Msg != 0x202)
            {
                pressed = Rectangle.Empty;
                var hit = BoxAt(at);
                if (hit == null) return false;
                pressed = hit.Value.At;
                Focus();
                return true;
            }
            if (pressed.IsEmpty) return false;
            var was = pressed;
            pressed = Rectangle.Empty;
            Composed(() =>
            {
                Update(); // 조합하던 글자가 들어가 밀렸을 수 있다
                var now = BoxAt(at);
                if (now != null && now.Value.At == was) Flip(now.Value.Start);
            });
            return true;
        }
    }
}
