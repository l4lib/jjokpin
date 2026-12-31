using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>체크 칸을 진짜 네모로 그리는 것과 Shift+휠 투명도. 진짜 키와 마우스로 하고, 화면에 보이는 그대로 견준다.</summary>
static partial class WindowCheck
{
    [DllImport("user32.dll")] static extern bool HideCaret(IntPtr hWnd);
    static void SendMessage(IntPtr hWnd, int msg, ref Point at) { var p = Marshal.AllocHGlobal(8); try { SendMessage(hWnd, msg, IntPtr.Zero, p); at = new Point(Marshal.ReadInt32(p), Marshal.ReadInt32(p, 4)); } finally { Marshal.FreeHGlobal(p); } }
    [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hWnd);
    [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr context);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode)] static extern bool ImmSetCompositionStringW(IntPtr context, int index, string text, int length, IntPtr reading, int readingLength);

    static List<Rectangle> BoxRects(NoteEditor box) => Drawn(box).Select(d => d.Item1).ToList();

    // 그렸다고 적어 둔 네모의 자리와 [ 의 자리
    static List<Tuple<Rectangle, int>> Drawn(NoteEditor box)
    {
        var drawn = (System.Collections.IEnumerable)typeof(NoteEditor).GetField("drawn", BindingFlags.NonPublic | BindingFlags.Instance).GetValue(box);
        return drawn.Cast<object>().Select(d => Tuple.Create((Rectangle)d.GetType().GetField("At").GetValue(d), (int)d.GetType().GetField("Start").GetValue(d))).ToList();
    }

    static Bitmap Seen(Control c)
    {
        var shot = new Bitmap(c.ClientSize.Width, c.ClientSize.Height);
        using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(c.PointToScreen(Point.Empty), Point.Empty, shot.Size);
        return shot;
    }

    static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) <= 12;

    // 화면의 점을 읽어, 글에서 켠 칸은 채운 네모에 체크 표시로, 끈 칸은 빈 네모로 보이는지. 틀린 것을 적어 돌려준다
    static string Wrong(NoteEditor box, Bitmap seen)
    {
        var text = box.Text;
        int from = box.SelectionStart, to = from + box.SelectionLength, looked = 0;
        var soft = (Color)typeof(NoteEditor).GetMethod("Soft", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, null);
        var bad = new List<string>();
        foreach (var d in Drawn(box))
        {
            var at = d.Item1;
            if (!new Rectangle(Point.Empty, seen.Size).Contains(at)) continue; // 화면 끝에 걸친 네모
            looked++;
            Func<double, double, Color> dot = (x, y) => seen.GetPixel(at.X + (int)(at.Width * x), at.Y + (int)(at.Height * y));
            var on = text[d.Item2 + 1] != ' ';
            var picked = box.Focused && from <= d.Item2 && to >= d.Item2 + 3; // 일부만 골랐으면 보통 색
            var ink = picked ? SystemColors.HighlightText : soft;
            var back = picked ? seen.GetPixel(at.Right - 1, at.Top) : box.BackColor; // 고른 색은 윈도우가 정하므로 둥근 모서리 바깥에서 읽는다
            var edge = !Near(dot(0, .5), back) || !Near(seen.GetPixel(at.X + 1, at.Y + at.Height / 2), back);
            var right = on ? Near(dot(.3, .25), ink) && !Near(dot(.43, .69), ink) : edge && Near(dot(.5, .5), back) && Near(dot(.3, .3), back) && Near(dot(.43, .69), back);
            if (!right || Near(ink, back)) bad.Add((on ? "on" : "off") + (picked ? " selected" : "") + " at " + at + ": edge " + edge + ", " + dot(.3, .25) + " " + dot(.5, .5) + " " + dot(.43, .69) + ", back " + back + " ink " + ink);
        }
        return looked == 0 ? "no box to look at" : string.Join(" | ", bad);
    }

    static void Looks(string name, NoteEditor box)
    {
        HideCaret(box.Handle);
        Pump(60);
        using (var now = Seen(box)) { var wrong = Wrong(box, now); Check(name + ": boxes on the screen match the text", wrong == "", wrong); }
    }

    // 지금 화면이, 모두 새로 그린 화면과 같은지. 다르면 덜 지워졌거나 덜 그려진 것이다
    static void Clean(string name, NoteEditor box, string to)
    {
        HideCaret(box.Handle);
        Pump(60);
        using (var now = Seen(box))
        {
            box.Refresh();
            Pump(60);
            using (var fresh = Seen(box))
            {
                var bad = 0;
                for (var x = 0; x < now.Width; x++) for (var y = 0; y < now.Height; y++) if (now.GetPixel(x, y) != fresh.GetPixel(x, y)) bad++;
                Check(name + ": the screen is as if drawn anew", bad == 0, bad + " pixels");
                if (box.FindForm().Opacity == 1) { var wrong = Wrong(box, now); Check(name + ": boxes on the screen match the text", wrong == "", wrong); } // 비치면 뒤 화면과 섞인 색이 된다
                if (bad > 0 && to != null) { now.Save(Path.Combine(to, "bad-" + name.Replace(' ', '-') + "-now.png")); fresh.Save(Path.Combine(to, "bad-" + name.Replace(' ', '-') + "-fresh.png")); }
            }
        }
    }

    static void Tap(Control c, Point p)
    {
        Cursor.Position = c.PointToScreen(p);
        Pump(20);
        mouse_event(2, 0, 0, 0, IntPtr.Zero);
        Pump(20);
        mouse_event(4, 0, 0, 0, IntPtr.Zero);
        Pump(60);
    }

    [DllImport("user32.dll")] static extern uint GetClipboardSequenceNumber();

    // 쪽핀이 손대지 않은 윈도우 글 상자는 같은 글을 잘랐을 때 클립보드에 무엇을 두는지 적는다. 다르면 쪽핀 탓, 같으면 윈도우의 동작이다
    static Tuple<string, string> CutProbe(string name, string text, Point range)
    {
        Tuple<string, string> last = null; // 자른 뒤 클립보드의 글, 남은 글
        using (var form = new Form { Text = "bare", StartPosition = FormStartPosition.Manual, Location = new Point(500, 60) })
        using (var bare = new RichTextBox { Dock = DockStyle.Fill })
        {
            form.Controls.Add(bare);
            form.Show();
            form.Activate();
            foreach (var cut in new[] { false, true })
            {
                bare.Text = text;
                bare.Focus();
                Clipboard.SetText("before");
                bare.Select(range.X, range.Y);
                Pump(30);
                if (cut) bare.Cut(); else bare.Copy();
                last = Tuple.Create(Clipboard.GetText().Replace("\r\n", "\n"), bare.Text);
                Console.WriteLine("INFO " + name + (cut ? ", cut: " : ", copied: ") + Codes(last.Item1) + ", selected text " + (cut ? "" : Codes(bare.SelectedText)) + ", left " + Codes(bare.Text));
            }
        }
        return last;
    }

    static void Hold(Keys key, Action act)
    {
        keybd_event((byte)key, 0, 0, IntPtr.Zero);
        Pump(20);
        act();
        keybd_event((byte)key, 0, 2, IntPtr.Zero);
        Pump(40);
    }

    static void Boxes(string to)
    {
        if (to != null) Directory.CreateDirectory(to);
        Action<Form, string> save = (form, name) => { if (to != null) { Pump(60); Shot(form, Path.Combine(to, name + ".png")); } };
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-box-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        var english = LoadKeyboardLayout("00000409", 1);
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(400);
            const string Text = "장보기\n- [ ] 우유 두 개\n- [x] 사과와 **빵**\n1. [ ] 번호가 있는 일\n  - [x] 안쪽 일\n> - [ ] 인용한 일\n글 가운데 [ ] 는 글자\n끝";
            app.NewNote();
            var form = Forms(app).Last();
            form.Location = new Point(80, 60);
            form.Size = new Size(360, 330);
            var box = Field<NoteEditor>(form, "box");
            Func<string, NoteEditor> put = text => { box.ReadOnly = false; box.Text = text; box.ClearUndo(); box.Select(0, 0); box.Focus(); Pump(320); return box; };
            form.BringUp();
            put(Text);

            // 보이는 모양: 밝은/어두운 색, 글자 크기 둘
            foreach (var dark in new[] { false, true })
            {
                Theme.Dark = dark;
                foreach (var size in new[] { 12.75f, 20f })
                {
                    form.Note.Meta.FontSize = size;
                    form.ApplyLook();
                    Pump(320);
                    var name = (dark ? "dark" : "light") + "-" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "pt";
                    Check("boxes " + name + ": five drawn", BoxRects(box).Count == 5 && !box.BoxesOff && box.StyleErrors == 0, string.Join(" ", BoxRects(box)));
                    save(form, "boxes-" + name);
                    SendMessage(box.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1));
                    Pump(320);
                    save(form, "boxes-" + name + "-selected");
                    Looks("boxes " + name + " selected", box);
                    box.Select(0, 0);
                    Pump(320);
                    Clean("boxes " + name + " selected and let go", box, to);
                }
            }
            Theme.Dark = false;
            form.Note.Meta.FontSize = NoteMeta.DefaultFont;
            form.ApplyLook();

            // 누르기: 네모 어디를 눌러도 바뀌고, 글자나 빈 곳은 아니다
            put(Text);
            box.Select(Text.Length, 0);
            Pump(320);
            var first = BoxRects(box)[0];
            foreach (var p in new[] { new Point(first.Left, first.Top), new Point(first.Right - 1, first.Top), new Point(first.Left, first.Bottom - 1), new Point(first.Right - 1, first.Bottom - 1), new Point(first.Left + first.Width / 2, first.Top + first.Height / 2) })
            {
                Tap(box, p);
                var on = box.Text == Text.Replace("- [ ] 우유", "- [x] 우유");
                var kept = box.SelectionStart == Text.Length && box.SelectionLength == 0;
                Looks("tapped on at " + (p.X - first.X) + "," + (p.Y - first.Y), box);
                Tap(box, p);
                Check("tap in the box at " + (p.X - first.X) + "," + (p.Y - first.Y) + ": on and off, caret stays", on && kept && box.Text == Text && box.SelectionStart == Text.Length, on + " " + kept + " " + Codes(box.Text.Substring(4, 10)));
            }
            var letter = At(box, Text.IndexOf("우유"));
            var end = At(box, Text.IndexOf("\n- [x]"));
            foreach (var p in new[] { new Point(first.Left - 6, first.Top + 6), new Point(first.Right + 3, first.Top + 6), new Point(letter.X + 3, first.Top + 6), new Point(end.X + 2, first.Top + 6), new Point(end.X + 80, first.Top + 6), new Point(first.Left + 4, first.Top - 5) })
            {
                Tap(box, p);
                Check("tap at " + (p.X - first.X) + "," + (p.Y - first.Y) + ": nothing changes", box.Text == Text, Codes(box.Text.Substring(4, 10)));
                Pump(500); // 다음 누르기가 두 번 누르기가 되지 않게
            }
            // 네모에서 눌러 다른 데서 떼면 그대로
            Cursor.Position = box.PointToScreen(new Point(first.X + 5, first.Y + 5)); Pump(20);
            mouse_event(2, 0, 0, 0, IntPtr.Zero); Pump(20);
            Cursor.Position = box.PointToScreen(new Point(first.X + 70, first.Y + 50)); Pump(40);
            mouse_event(4, 0, 0, 0, IntPtr.Zero); Pump(60);
            Check("pressed in the box, let go elsewhere: nothing changes", box.Text == Text && box.SelectionLength == 0, box.SelectionLength.ToString());

            // 바꾼 것을 되돌리면 커서가 기호를 골라 놓지 않는다
            box.ClearUndo();
            Tap(box, new Point(first.X + 5, first.Y + 5));
            Hold(Keys.ControlKey, () => Press((byte)'Z', false));
            Check("one undo takes the tick back", box.Text == Text && box.SelectionLength == 0, Codes(box.Text.Substring(4, 10)) + " selected " + box.SelectionLength);
            Pump(320);
            Clean("tapped and undone", box, to);

            // 키보드: 커서가 있는 줄
            box.Select(Text.IndexOf("사과"), 0);
            Hold(Keys.ControlKey, () => Press(13, false));
            Check("Ctrl+Enter: the caret line changes", box.Text == Text.Replace("- [x] 사과", "- [ ] 사과") && box.SelectionStart == Text.IndexOf("사과"), Codes(box.Text.Substring(16, 10)));
            Hold(Keys.ControlKey, () => Press(13, false));
            Check("Ctrl+Enter again: back", box.Text == Text, "");

            // 읽기 전용이면 그대로
            box.ReadOnly = true;
            Tap(box, new Point(first.X + 5, first.Y + 5));
            Hold(Keys.ControlKey, () => Press(13, false));
            Check("read-only: tap and Ctrl+Enter change nothing", box.Text == Text, "");
            box.ReadOnly = false;

            // 치고 띄어 쓰면 체크 칸
            ActivateKeyboardLayout(english, 0);
            Action brackets = () => { Press(0xDB, false); Press(0xDD, false); };
            foreach (var how in new[] { "[] ", "[ ] " })
            {
                put("가\n");
                box.Select(2, 0);
                box.ClearUndo();
                Press(0xDB, false);
                if (how.Length == 4) Press(32, false);
                Press(0xDD, false);
                Check(how + "before the space: still letters", box.Text == "가\n" + how.TrimEnd(), Codes(box.Text));
                Press(32, false);
                Pump(40);
                Check(how + "becomes a box", box.Text == "가\n- [ ] " && box.SelectionStart == 8 && BoxRects(box).Count == 1, Codes(box.Text) + " at " + box.SelectionStart + ", boxes " + BoxRects(box).Count);
                Hold(Keys.ControlKey, () => Press((byte)'Z', false));
                Check(how + "one undo gives back what was typed", box.Text == "가\n" + how && box.SelectionStart == 2 + how.Length && box.SelectionLength == 0, Codes(box.Text) + " at " + box.SelectionStart + "+" + box.SelectionLength);
                Press((byte)'A', false);
                Press(32, false);
                Pump(320);
                Check(how + "and typing on leaves it", box.Text == "가\n" + how + "a ", Codes(box.Text));
            }
            put("가\n");
            box.Select(2, 0);
            brackets(); Press(32, false); Pump(40);
            foreach (var c in "ab") Press((byte)char.ToUpper(c), false);
            Press(13, false); Press((byte)'C', false); Pump(320);
            Check("typed on, Enter: the next box", box.Text == "가\n- [ ] ab\n- [ ] c" && BoxRects(box).Count == 2, Codes(box.Text));
            Clean("typed boxes", box, to);
            put("```\n\n```");
            box.Select(4, 0);
            brackets(); Press(32, false); Pump(320);
            Check("in a code block: letters stay", box.Text == "```\n[] \n```", Codes(box.Text));
            put("가\n");
            box.Select(2, 0);
            NotepadCopy(box, "[] 우유\r\n[ ] 빵 ");
            box.PastePlain();
            Pump(320);
            Check("pasted brackets stay letters", box.Text == "가\n[] 우유\n[ ] 빵 ", Codes(box.Text));

            // 칸을 깨면 글자가 바로 보이고, 그 뒤에 친 글자도 보인다
            put("가\n- [ ] 나");
            box.Select(8, 0);
            Press(8, false);
            Press((byte)'Z', false);
            box.Select(8, 1);
            var ink = box.SelectionColor;
            box.Select(3, 1);
            Check("box broken: letters show at once", box.Text == "가\n- [ ]z나" && ink.ToArgb() == box.ForeColor.ToArgb() && box.SelectionColor.ToArgb() != box.BackColor.ToArgb() && BoxRects(box).Count == 0, Codes(box.Text) + " " + ink + " " + box.SelectionColor + " boxes " + BoxRects(box).Count);

            // 복사한 글은 원문, 서식에 바탕색 글자가 없다
            foreach (var typedJustNow in new[] { false, true })
            {
                put(Text);
                if (typedJustNow) { box.Select(0, 0); Press((byte)'Q', false); }
                SendMessage(box.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1));
                Clipboard.Clear();
                Hold(Keys.ControlKey, () => Press((byte)'C', false));
                var rich = Clipboard.GetText(TextDataFormat.Rtf) ?? "";
                var hidden = "\\red" + box.BackColor.R + "\\green" + box.BackColor.G + "\\blue" + box.BackColor.B + ";";
                Check("copied: plain text as it is, no letters in the background colour" + (typedJustNow ? ", right after typing" : ""), Clipboard.GetText().Replace("\r\n", "\n").TrimEnd('\n') == (typedJustNow ? "q" : "") + Text && !rich.Contains(hidden), Codes(Clipboard.GetText()) + (rich.Contains(hidden) ? " " + rich : ""));
                box.Select(0, 0);
                Pump(320);
                box.Select(6, 1);
                Check("and hidden again after copying", box.SelectionColor.ToArgb() == box.BackColor.ToArgb(), box.SelectionColor.ToString());
                box.Select(0, 0);
                Clean("copied" + (typedJustNow ? " right after typing" : ""), box, to);
            }
            // 고른 줄에서 네모 밑에 칠한 높이가, 윈도우가 그 옆 빈칸에 칠한 높이와 같은지. 더 칠하면 고른 것을 풀 때 줄이 남는다
            put(Text);
            foreach (var line in new[] { 4, 17 })
            {
                box.Select(line, 12);
                HideCaret(box.Handle);
                Pump(320);
                using (var seen = Seen(box))
                {
                    Func<int, Point> where = i => (Point)typeof(NoteEditor).GetMethod("Where", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, new object[] { i }); // 윈폼의 GetPositionFromCharIndex 는 Wine 에서 틀린다
                    int under = where(line).X + 1, beside = where(line + 5).X + 1, top = where(line).Y;
                    var picked = seen.GetPixel(beside, top + 8);
                    Func<int, string> rows = x => { var on = Enumerable.Range(Math.Max(0, top - 10), 45).Where(y => y < seen.Height && seen.GetPixel(x, y) == picked).ToList(); return on.Count == 0 ? "none" : on.First() + "~" + on.Last(); };
                    if (to != null) seen.Save(Path.Combine(to, "selected-line-" + line + ".png"));
                    Check("line at " + line + " selected: as high under the box as beside it", rows(under) == rows(beside) && !Near(picked, box.BackColor), rows(under) + " / " + rows(beside));
                }
                box.Select(line, 0);
                Clean("line at " + line + " let go", box, to);
            }

            // 체크 칸의 일부만 골라도 네모가 보인다
            foreach (var part in new[] { new Point(4, 1), new Point(4, 3), new Point(3, 2), new Point(7, 1), new Point(8, 5), new Point(17, 2), new Point(20, 3) })
            {
                put(Text);
                box.Select(part.X, part.Y);
                Pump(320);
                Looks("part of a box selected " + part.X + "+" + part.Y, box);
                if (to != null && part.X == 17) using (var seen = Seen(box)) seen.Save(Path.Combine(to, "selected-part.png"));
                box.Select(0, 0);
                Clean("part of a box let go " + part.X + "+" + part.Y, box, to);
            }

            // 친 바로 뒤에 다른 줄을 골라도 그 사이의 네모가 그대로 있다
            put(Text);
            var all = BoxRects(box).Count;
            foreach (var far in new[] { new Point(Text.IndexOf("글 가운데"), 3), new Point(0, 2) })
            {
                put(Text);
                box.Select(far.X == 0 ? Text.IndexOf("안쪽") : Text.IndexOf("우유"), 0);
                Press((byte)'Q', false);
                box.Select(far.X == 0 ? 0 : far.X + 1, far.Y);
                box.Refresh();
                Check("typed, then letters elsewhere selected (" + far.X + "): the boxes stay", BoxRects(box).Count == all && box.Text.Contains("q"), BoxRects(box).Count + " of " + all);
                Looks("typed, then letters elsewhere selected (" + far.X + ")", box);
            }

            // 띄어 쓴 바로 뒤에 메뉴로 붙인 [] 는 글자로 남는다. Alt+백스페이스로 되돌린 것도 다시 바뀌지 않는다
            put("가 ");
            box.Select(2, 0);
            Press((byte)'\r', false);
            Press(32, false);
            Pump(50);
            box.Text = "가\n";
            box.Select(2, 0);
            Clipboard.SetText("[] ");
            box.PastePlain();
            Pump(320);
            Check("pasted from the menu right after a space: letters stay", box.Text == "가\n[] ", Codes(box.Text));
            put("가\n");
            box.Select(2, 0);
            brackets(); Press(32, false); Pump(60);
            var made = box.Text;
            Hold(Keys.Menu, () => Press(8, false));
            Pump(400);
            if (Wine && box.Text == made) Console.WriteLine("SKIP Alt+Backspace: Wine does not undo with it");
            else Check("Alt+Backspace gives back what was typed, and it stays", made == "가\n- [ ] " && box.Text == "가\n[] ", Codes(made) + " -> " + Codes(box.Text));

            // 칸이 많아도 하나를 누르는 데 오래 걸리지 않는다
            put(string.Join("\n", Enumerable.Range(0, 300).Select(i => "- [ ] " + i)));
            var watchTap = System.Diagnostics.Stopwatch.StartNew();
            for (var i = 0; i < 6; i++) Call(box, "Flip", Drawn(box)[3].Item2);
            Console.WriteLine("INFO 300 boxes: one change takes " + watchTap.ElapsedMilliseconds / 6 + " ms");
            Clean("300 boxes, changed six times", box, to);

            // 자르기: 잃는 글 없이 자른 글은 클립보드에, 나머지는 메모에 있고, 그 자리에 붙이면 처음 글이 된다.
            // 줄 바꿈으로 시작해 줄 바꿈으로 끝나게 고르면 윈도우의 글 상자는 끝 줄 바꿈을 자르지 않고 남긴다. 그래서 꾸미지 않은 글 상자와 같은지 본다
            Tuple<string, string> firstCut = null;
            foreach (var range in new[] { new Point(3, 14), new Point(4, 13), new Point(4, 12), new Point(0, Text.Length) })
            {
                var part = Text.Substring(range.X, range.Y);
                var name = "cut " + range.X + "+" + range.Y;
                put(Text);
                var bareCut = CutProbe(name + ", a bare RichTextBox", Text, range);
                firstCut = firstCut ?? bareCut;
                form.BringUp();
                box.Focus();
                Clipboard.SetText("before");
                var number = GetClipboardSequenceNumber();
                box.Select(range.X, range.Y);
                var picked = box.SelectionStart + "+" + box.SelectionLength;
                Hold(Keys.ControlKey, () => Press((byte)'C', false));
                Console.WriteLine("INFO " + name + ", the note, copied: " + Codes(Clipboard.GetText()));
                Clipboard.SetText("before");
                Hold(Keys.ControlKey, () => Press((byte)'X', false));
                var clip = Clipboard.GetText();
                var left = box.Text;
                Pump(300);
                var later = Wine ? clip : Clipboard.GetText(); // Wine 의 글 상자는(쪽핀 것이 아니어도) 클립보드의 글을 한 번만 내준다
                Check(name + ": the letters are gone and on the clipboard", left == bareCut.Item2 && clip.Replace("\r\n", "\n") == bareCut.Item1
                    && bareCut.Item1.Trim('\n') == part.Trim('\n') && left.Insert(range.X, clip.Replace("\r\n", "\n")) == Text,
                    "clipboard " + Codes(clip) + (later == clip ? "" : ", later " + Codes(later)) + ", changed " + (GetClipboardSequenceNumber() - number) + " times, selected " + picked + ", text " + Codes(left));
                put(Text);
                box.Select(range.X, range.Y);
                Hold(Keys.ControlKey, () => Press((byte)'X', false));
                Pump(320);
                Hold(Keys.ControlKey, () => Press((byte)'V', false));
                Pump(320);
                Check(name + " and pasted back: the same text", box.Text == Text, Codes(box.Text));
            }
            put(Text);
            box.Select(3, 14);
            Hold(Keys.ControlKey, () => Press((byte)'X', false));
            Check("cut and undo: cut", box.Text == firstCut.Item2 && box.Text != Text, Codes(box.Text));
            Hold(Keys.ControlKey, () => Press((byte)'Z', false));
            Pump(400);
            box.Select(0, 0);
            Pump(320);
            box.Select(6, 1);
            Check("cut and undo: hidden again", box.Text == Text && box.SelectionColor.ToArgb() == box.BackColor.ToArgb(), Codes(box.Text) + box.SelectionColor);

            // 한글을 조합하는 동안
            put("가\n- [ ] \n- [x] 끝");
            box.Select(8, 0);
            Pump(320);
            var context = ImmGetContext(box.Handle);
            ImmSetCompositionStringW(context, 9, "한", 2, IntPtr.Zero, 0);
            Pump(400);
            Check("composing: boxes stay", BoxRects(box).Count == 2, "boxes " + BoxRects(box).Count + " " + Codes(box.Text));
            if (to != null) save(form, "boxes-composing");
            Tap(box, new Point(BoxRects(box)[1].X + 5, BoxRects(box)[1].Y + 5));
            Pump(400);
            Check("tapped while composing: the letter is kept and the box changes", box.Text.EndsWith("\n- [ ] 끝") && (box.Text.Contains("한") || context == IntPtr.Zero), Codes(box.Text));
            ImmReleaseContext(box.Handle, context);
            Clean("composed", box, to);

            // 긴 메모: 굴리고, 치고, 고르고, 지우며 본다
            var lines = string.Join("\n", Enumerable.Range(0, 200).Select(i => "- [" + (i % 3 == 0 ? "x" : " ") + "] " + i + " 할 일 **굵게**"));
            put(lines);
            for (var i = 0; i < 12; i++) { SendMessage(box.Handle, 0x115, (IntPtr)(i < 8 ? 3 : i < 10 ? 1 : 2), IntPtr.Zero); Pump(15); } // 쪽, 줄 단위로
            Clean("scrolled by page and line", box, to);
            box.ScrollTo(777);
            Clean("scrolled to a pixel", box, to);
            var scrolled = BoxRects(box);
            var firstLine = box.GetLineFromCharIndex(box.GetCharIndexFromPosition(new Point(2, 2)));
            Tap(box, new Point(scrolled[4].X + 5, scrolled[4].Y + 5));
            Check("tap far from the caret: the view stays", box.Text != lines && box.GetLineFromCharIndex(box.GetCharIndexFromPosition(new Point(2, 2))) == firstLine && box.SelectionStart == 0, "line " + firstLine + " -> " + box.GetLineFromCharIndex(box.GetCharIndexFromPosition(new Point(2, 2))));
            Clean("tapped far from the caret", box, to);
            box.Select(box.GetCharIndexFromPosition(new Point(150, scrolled[2].Y + 5)), 0);
            foreach (var c in "abcde") Press((byte)char.ToUpper(c), false);
            Clean("typed in the middle, not yet styled", box, to);
            Press(13, false); Press(13, false); Press(8, false);
            Clean("lines added and removed", box, to);
            Hold(Keys.ShiftKey, () => { for (var i = 0; i < 3; i++) Key(Keys.Down); });
            Clean("lines selected by keys", box, to);
            for (var i = 0; i < 2; i++) Key(Keys.Up);
            Clean("selection dropped", box, to);

            // 깜빡임: 치고 굴리는 동안 네모 하나가 화면에서 사라진 적이 있는지 아주 자주 찍어 본다
            put("가\n- [x] 나 \n끝");
            var watch = BoxRects(box)[0];
            var middle = box.PointToScreen(new Point(watch.X + watch.Width / 2, watch.Y + 3));
            int looks = 0, gone = 0;
            var stop = false;
            var back = box.BackColor.ToArgb();
            var eye = new Thread(() =>
            {
                using (var dot = new Bitmap(1, 1))
                using (var g = Graphics.FromImage(dot))
                    while (!stop) { g.CopyFromScreen(middle, Point.Empty, dot.Size); looks++; if (dot.GetPixel(0, 0).ToArgb() == back) gone++; }
            });
            box.Select(8, 0);
            Pump(320);
            eye.Start();
            foreach (var c in "the quick brown fox") if (c == ' ') Press(32, false); else Press((byte)char.ToUpper(c), false);
            Pump(400);
            stop = true;
            eye.Join();
            Console.WriteLine("INFO typing on the box line: looked " + looks + " times, box gone " + gone + " times");
            Check("typing on the box line: the box is seen", looks > 0 && gone < looks, gone + " of " + looks);

            // Shift+휠: 투명도
            put(lines);
            box.Select(0, 0);
            form.Note.Meta.Opacity = 1;
            form.ApplyLook();
            Cursor.Position = box.PointToScreen(new Point(150, 100));
            Pump(50);
            Func<int> view = () => { var y = Point.Empty; SendMessage(box.Handle, 0x4DD, ref y); return y.Y; }; // EM_GETSCROLLPOS
            Action<int> wheel = by => { mouse_event(0x800, 0, 0, by, IntPtr.Zero); Pump(60); };
            wheel(-120);
            Pump(300);
            var moved = view();
            Check("wheel alone scrolls", moved > 0 && form.Opacity == 1, moved + " " + form.Opacity + ", lines per notch " + SystemInformation.MouseWheelScrollLines);
            var header = Header(form);
            Hold(Keys.ShiftKey, () => wheel(-120));
            Check("Shift+wheel: more see-through, no scrolling, the bar shows it", form.Opacity == 0.9 && form.Note.Meta.Opacity == 0.9 && view() == moved && !Same(header, Header(form)), form.Opacity + " view " + view());
            save(form, "opacity-shown");
            Pump(1700);
            Check("and the bar goes back", Same(header, Header(form)));
            Hold(Keys.ShiftKey, () => { for (var i = 0; i < 8; i++) wheel(-120); });
            Check("stops at 40%", form.Opacity == 0.4 && view() == moved, form.Opacity.ToString());
            form.Save();
            Check("saved", store.LoadAll().Single(n => n.Id == form.Note.Id).Meta.Opacity == 0.4);
            Hold(Keys.ShiftKey, () => { for (var i = 0; i < 9; i++) wheel(120); });
            Check("stops at 100%", form.Opacity == 1 && view() == moved, form.Opacity.ToString());
            Hold(Keys.ShiftKey, () => { wheel(-40); wheel(-40); });
            Check("two thirds of a notch: nothing yet", form.Opacity == 1, form.Opacity.ToString());
            Hold(Keys.ShiftKey, () => wheel(-40));
            Check("a whole notch in small steps: one step", form.Opacity == 0.9, form.Opacity.ToString());
            Hold(Keys.ShiftKey, () => wheel(-240));
            Check("two notches at once: two steps", form.Opacity == 0.7, form.Opacity.ToString());
            Hold(Keys.ShiftKey, () => wheel(240));
            Check("and two back", form.Opacity == 0.9, form.Opacity.ToString());
            var size0 = form.Note.Meta.FontSize;
            Hold(Keys.ControlKey, () => wheel(120));
            Check("Ctrl+wheel: letters only", form.Note.Meta.FontSize > size0 && form.Opacity == 0.9, form.Note.Meta.FontSize + " " + form.Opacity);
            Hold(Keys.ControlKey, () => Hold(Keys.ShiftKey, () => wheel(-120)));
            Check("Ctrl+Shift+wheel: letters too", form.Note.Meta.FontSize == size0 && form.Opacity == 0.9, form.Note.Meta.FontSize + " " + form.Opacity);
            Clean("see-through", box, to);

            // 뒤에 흑백 창을 두고 40, 70, 100% 를 화면 그대로 찍는다. 종이의 색이 뒤와 섞인 만큼이 투명도다
            put(Text);
            using (var behind = new Form { Text = "behind", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, ShowInTaskbar = false, BackColor = Color.White, Bounds = Rectangle.Inflate(form.Bounds, 30, 30) })
            {
                behind.Controls.Add(new Panel { BackColor = Color.Black, Dock = DockStyle.Left, Width = behind.Width / 2 });
                behind.Show();
                form.SetTopMost(true); // 고정해 두어야 뒤 창이 앞을 가리지 않는다
                form.BringUp();
                Pump(200);
                foreach (var to100 in new[] { 40, 70, 100 })
                {
                    Cursor.Position = box.PointToScreen(new Point(150, 100));
                    Hold(Keys.ShiftKey, () => { for (var i = 0; i < 9 && Math.Round(form.Opacity * 100) != to100; i++) wheel(form.Opacity * 100 > to100 ? -120 : 120); });
                    Pump(400);
                    var y = box.PointToScreen(new Point(0, box.Height - 12)).Y - behind.Top;
                    using (var seen = Seen(behind))
                    {
                        if (to != null) seen.Save(Path.Combine(to, "opacity-" + to100 + ".png"));
                        int dark = seen.GetPixel(behind.Width / 2 - 20, y).G, bright = seen.GetPixel(behind.Width / 2 + 20, y).G;
                        var behindShows = 100 - (int)Math.Round((bright - dark) / 2.55);
                        if (Wine && bright == dark) Console.WriteLine("SKIP " + to100 + "% on the screen: Wine does not blend windows here");
                        else Check(to100 + "% on the screen", Math.Round(form.Opacity * 100) == to100 && Math.Abs(behindShows - to100) <= 2, "opacity " + form.Opacity + ", measured " + behindShows + "% (" + dark + ", " + bright + ")");
                    }
                }
            }
        }
        Directory.Delete(dir, true);
    }
}
