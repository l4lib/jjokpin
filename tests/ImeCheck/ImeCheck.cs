using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin;

static class ImeCheck
{
    const int Start = 0x10D, End = 0x10E;
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hWnd);
    [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr context);
    [DllImport("imm32.dll")] static extern IntPtr ImmAssociateContext(IntPtr hWnd, IntPtr context);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode)] static extern bool ImmSetCompositionStringW(IntPtr context, int index, string text, int length, IntPtr reading, int readingLength);
    [DllImport("imm32.dll", CharSet = CharSet.Unicode)] static extern int ImmGetCompositionStringW(IntPtr context, int index, byte[] text, int length);
    [DllImport("imm32.dll")] static extern bool ImmNotifyIME(IntPtr context, int action, int index, int value);

    static int failed, Rounds = 1, First; // ImeCheck 배수 첫씨앗: 무작위 시험을 더 오래 한다
    static void Check(string name, bool ok, string more = "") { if (!ok) failed++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " " + more); }
    static void Pump(int ms) { for (var w = Stopwatch.StartNew(); w.ElapsedMilliseconds < ms; System.Threading.Thread.Sleep(5)) Application.DoEvents(); }

    static bool Bold(NoteEditor box, int at)
    {
        int start = box.SelectionStart, length = box.SelectionLength;
        box.Select(at, 1);
        var bold = box.SelectionFont != null && box.SelectionFont.Bold;
        box.Select(start, length);
        return bold;
    }

    static T Ime<T>(Control box, Func<IntPtr, T> use)
    {
        var context = ImmGetContext(box.Handle);
        try { return use(context); } finally { ImmReleaseContext(box.Handle, context); }
    }
    static string Typing(Control box) => Ime(box, c => { var b = new byte[64]; var n = ImmGetCompositionStringW(c, 8, b, b.Length); return n > 0 ? System.Text.Encoding.Unicode.GetString(b, 0, n) : ""; });
    static bool Type(Control box, string text) => Ime(box, c => ImmSetCompositionStringW(c, 9, text, text.Length * 2, IntPtr.Zero, 0)); // SCS_SETSTR

    static void Undo(Control box) => SendMessage(box.Handle, 0xC7, IntPtr.Zero, IntPtr.Zero); // EM_UNDO

    /// <summary>바뀐 줄만 꾸민 모양이 전부 다시 꾸민 모양과 같은지. 아무 데나 여러 번 고쳐 본다.</summary>
    static void Partial(NoteEditor box, Action all)
    {
        var pieces = new[] { "a", " ", "\n", "**", "`c`", "```\n", "# ", "- [ ] ", "- [x] 끝", "> ", "가나", "**굵게**\n", "" };
        int bad = 0, dropped = 0;
        for (var seed = First; seed < First + 6 * Rounds; seed++)
        {
            var random = new Random(seed);
            box.Text = "제목\n# 큰 제목\n본문 **굵게**\n```\n코드\n```\n- [ ] 할 일\n끝";
            Pump(60);
            for (var i = 0; i < 25; i++)
            {
                for (var edits = random.Next(1, 3); edits > 0; edits--)
                {
                    var at = random.Next(box.TextLength + 1);
                    box.Select(at, random.Next(Math.Min(5, box.TextLength - at) + 1));
                    var how = random.Next(8);
                    var changed = false;
                    EventHandler onChange = (o, e) => changed = true;
                    box.TextChanged += onChange;
                    if (how == 0) Undo(box);
                    else if (how == 1) SendMessage(box.Handle, 0x102, (IntPtr)"a*`- "[random.Next(5)], IntPtr.Zero); // WM_CHAR
                    else if (how == 2 && box.SelectionStart > 0) SendMessage(box.Handle, 0x102, (IntPtr)8, IntPtr.Zero); // Backspace
                    else if (how > 3) box.SelectedText = pieces[random.Next(pieces.Length)];
                    else
                    {
                        box.SelectedText = box.SelectedText;
                        box.ClearUndo(); // 같은 글로 덮은 것을 되돌리면 글이 그대로라 어디인지 알 수 없다. 그 줄은 다음에 고칠 때 꾸민다
                    }
                    box.TextChanged -= onChange;
                    // 글은 그대로고 고르기만 했으면 놓을 때까지 꾸밈을 미룬다. 여기서는 놓는다
                    if (!changed && box.SelectionLength > 0) { box.Select(box.SelectionStart, 0); dropped++; }
                }
                Pump(300);
                var part = box.Rtf;
                var text = box.Text;
                all();
                if (part == box.Rtf) continue;
                if (bad++ == 0) Console.WriteLine("seed " + seed + " step " + i + "\n" + text.Replace("\n", "|") + "\n" + part + "\n---\n" + box.Rtf);
            }
        }
        Check("changed lines only: looks like styling everything", bad == 0, bad + "/" + 150 * Rounds + ", only selected " + dropped);
    }

    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
    static void Char(Control box, char c)
    {
        if (c != '\r') { SendMessage(box.Handle, 0x102, (IntPtr)c, IntPtr.Zero); return; } // WM_CHAR
        PostMessage(box.Handle, 0x100, (IntPtr)13, (IntPtr)0x1C0001); // Enter 는 키로 눌러야 줄이 바뀐다
        Application.DoEvents();
    }
    static void Redo(Control box) => SendMessage(box.Handle, 0x454, IntPtr.Zero, IntPtr.Zero); // EM_REDO
    static string Flat(string text) => text.Replace("\n", "|");

    /// <summary>전체 선택이나 여러 줄 선택 뒤에 덮어 쓰기. Ctrl+A 처럼 글 끝의 문단 표시까지 고른다(SelectAll 과 다르다).</summary>
    static void Replace(Func<NoteEditor> fresh, Action<NoteEditor> all)
    {
        const string Old = "alpha one\nbravo **two**\ncharlie three";
        Action<NoteEditor> everything = b => SendMessage(b.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1)); // EM_SETSEL 0, -1
        Action<NoteEditor> lines = b => b.Select(3, 15);
        Action<string, string, string, Action<NoteEditor>, Action<NoteEditor>> go = (name, old, expected, select, type) =>
        {
            var box = fresh();
            var thrown = "";
            System.Threading.ThreadExceptionEventHandler onThrow = (o, e) => thrown += e.Exception.Message;
            Application.ThreadException += onThrow;
            try
            {
                box.Text = old;
                Pump(320);
                box.ClearUndo();
                select(box);
                type(box);
                Pump(320);
                var text = box.Text;
                Check(name, text == expected && thrown == "" && box.StyleErrors == 0, Flat(text) + " " + thrown);
                var look = box.Rtf;
                all(box);
                Check(name + ": looks right", look == box.Rtf);
                for (var i = 0; i < 9 && box.Text != old; i++) { Undo(box); Pump(20); }
                Pump(320);
                Check(name + ": undo", box.Text == old && thrown == "" && box.StyleErrors == 0, Flat(box.Text) + " " + thrown);
                for (var i = 0; i < 9 && box.Text != expected; i++) { Redo(box); Pump(20); }
                Pump(320);
                Check(name + ": redo", box.Text == expected && thrown == "" && box.StyleErrors == 0, Flat(box.Text) + " " + thrown);
            }
            finally { Application.ThreadException -= onThrow; }
        };
        go("select all, type", Old, "Q\nabc", everything, b => { Char(b, 'Q'); Pump(320); Char(b, '\r'); Pump(320); foreach (var c in "abc") Char(b, c); });
        go("select all, type fast", Old, "Q\nabc", everything, b => { foreach (var c in "Q\rabc") Char(b, c); });
        go("select all, paste", Old, "# 새 글\n- [ ] **굵게**", everything, b => b.SelectedText = "# 새 글\n- [ ] **굵게**");
        go("select all, Enter", Old, "\n", everything, b => Char(b, '\r'));
        go("select all, Backspace, type", Old, "a", everything, b => { Char(b, '\b'); Pump(320); Char(b, 'a'); });
        go("select all twice", Old, "b", everything, b => { Char(b, 'a'); Pump(320); everything(b); Char(b, 'b'); });
        // 글이 여러 번 비었다가 채워져도 원문까지 되돌아간다
        go("emptied again and again", Old, "c", everything, b =>
        {
            foreach (var c in "ab") { Char(b, c); Pump(320); everything(b); Char(b, '\b'); Pump(320); }
            Char(b, 'c');
        });
        go("select lines, type", Old, "alpZ" + Old.Substring(18), lines, b => Char(b, 'Z'));
        go("select lines, Enter", Old, "alp\n" + Old.Substring(18), lines, b => Char(b, '\r'));
        go("empty note, select all, type", "", "a", everything, b => Char(b, 'a'));

        // 진짜 조합으로 덮어 쓴다
        foreach (var select in new[] { everything, lines })
        {
            var box = fresh();
            box.Text = Old;
            Pump(320);
            select(box);
            Type(box, "하");
            Pump(320);
            if (Typing(box) != "하") { Console.WriteLine("SKIP composing over a selection"); continue; }
            Type(box, "한");
            Pump(320);
            Ime(box, c => ImmNotifyIME(c, 0x15, 1, 0));
            Pump(320);
            var expected = select == everything ? "한" : "alp한" + Old.Substring(18);
            Check("compose over a selection", box.Text == expected && box.StyleErrors == 0, Flat(box.Text));
        }
    }

    /// <summary>꾸밈이 실패해도(버린 글꼴) 치던 글과 되돌리기는 살아 있다.</summary>
    static void Broken(NoteEditor box)
    {
        var thrown = "";
        System.Threading.ThreadExceptionEventHandler onThrow = (o, e) => thrown += e.Exception.Message;
        Application.ThreadException += onThrow;
        var bad = new Font("Tahoma", 12);
        var badTitle = new Font("Tahoma", 16);
        box.SetFonts(bad, badTitle, 24);
        box.Text = "하나\n둘";
        Pump(320);
        box.ClearUndo();
        box.Select(box.TextLength, 0);
        bad.Dispose();
        badTitle.Dispose();
        foreach (var c in "ab\rcd") { Char(box, c); Pump(320); }
        Check("styling fails: typing goes on", box.StyleErrors > 0 && box.Text == "하나\n둘ab\ncd" && box.SelectionStart == box.TextLength && box.SelectionLength == 0 && thrown == "", box.StyleErrors + " errors, " + Flat(box.Text) + " " + thrown);
        for (var i = 0; i < 9 && box.Text != "하나\n둘"; i++) { Undo(box); Pump(20); }
        Check("styling fails: undo works", box.Text == "하나\n둘" && thrown == "", Flat(box.Text) + " " + thrown);
        Application.ThreadException -= onThrow;
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 0) Rounds = int.Parse(args[0]);
        if (args.Length > 1) First = int.Parse(args[1]);
        using (var form = new Form { Width = 500, Height = 300, StartPosition = FormStartPosition.CenterScreen })
        using (var body = new Font("Tahoma", 12))
        using (var title = new Font("Tahoma", 16, FontStyle.Bold))
        {
            var other = new TextBox { Dock = DockStyle.Bottom };
            NoteEditor box = null;
            Action fresh = () =>
            {
                box?.Dispose();
                box = new NoteEditor { Dock = DockStyle.Fill };
                form.Controls.Add(box);
                box.SetFonts(body, title, 24);
                box.Text = "제목\n본문";
                box.Focus();
                box.Select(box.TextLength, 0);
                Pump(400);
            };
            form.Controls.Add(other);
            form.Show();
            form.Activate();

            fresh();
            SendMessage(box.Handle, Start, IntPtr.Zero, IntPtr.Zero);
            box.SelectedText = " **굵게**";
            Pump(700);
            Check("start without end: styled", Bold(box, 8), box.Text.Replace("\n", "|"));

            fresh();
            SendMessage(box.Handle, Start, IntPtr.Zero, IntPtr.Zero);
            box.SelectedText = "\n- [ ] 할 일\n**굵게**";
            Pump(700);
            Check("start without end, new line: styled", Bold(box, box.TextLength - 3));

            fresh();
            box.SelectedText = " **굵게** ";
            var typed = Type(box, "하");
            Pump(700);
            var text = box.Text;
            if (!typed || Typing(box) != "하") Console.WriteLine("SKIP real composition is not available here");
            else
            {
                Check("composing: left alone", !Bold(box, 8) && Typing(box) == "하", text.Replace("\n", "|"));
                Type(box, "한");
                Pump(700);
                Check("composing on: left alone", !Bold(box, 8) && Typing(box) == "한", box.Text.Replace("\n", "|"));
                Ime(box, c => ImmNotifyIME(c, 0x15, 1, 0)); // NI_COMPOSITIONSTR, CPS_COMPLETE
                Pump(700);
                Check("composed: once, then styled", box.Text == "제목\n본문 **굵게** 한" && Bold(box, 8) && Typing(box) == "", box.Text.Replace("\n", "|"));
            }

            // 조합하던 글자를 다 지우고 쉬었다가 다시 친다. 시작 신호는 새로 오지 않는다
            fresh();
            Type(box, "ㅎ");
            Pump(100);
            Type(box, "");
            Pump(500);
            box.SelectedText = " **굵게** ";
            Type(box, "하");
            Pump(700);
            if (Typing(box) == "하")
            {
                Check("emptied, then composing: left alone", !Bold(box, box.Text.IndexOf("굵게")), box.Text.Replace("\n", "|"));
                Ime(box, c => ImmNotifyIME(c, 0x15, 1, 0));
                Pump(700);
                Check("emptied, then composed: styled", Bold(box, box.Text.IndexOf("굵게")) && Typing(box) == "", box.Text.Replace("\n", "|"));
            }
            else Console.WriteLine("SKIP emptied composition");

            fresh();
            SendMessage(box.Handle, Start, IntPtr.Zero, IntPtr.Zero);
            box.SelectedText = " **굵게**";
            other.Focus();
            Pump(700);
            Check("focus lost: styled", Bold(box, 8));

            fresh();
            var old = ImmAssociateContext(box.Handle, IntPtr.Zero);
            SendMessage(box.Handle, Start, IntPtr.Zero, IntPtr.Zero);
            box.SelectedText = " **굵게**";
            Pump(700);
            Check("no input context: styled", Bold(box, 8));
            ImmAssociateContext(box.Handle, old);

            fresh();
            SendMessage(box.Handle, Start, IntPtr.Zero, IntPtr.Zero);
            box.SelectedText = "\n- 하나";
            var enter = new Message { HWnd = box.Handle, Msg = 0x100, WParam = (IntPtr)13 };
            box.PreProcessMessage(ref enter);
            Pump(300);
            Check("Enter continues the list", box.Text.EndsWith("- 하나\n- "), box.Text.Replace("\n", "|"));

            // 색과 글꼴을 바꾸는 것은 되돌리기 단계를 남기지 않는다
            fresh();
            box.ClearUndo();
            box.SelectedText = " abc";
            Pump(400);
            using (var bigBody = new Font("Tahoma", 15))
            using (var bigTitle = new Font("Tahoma", 19, FontStyle.Bold))
            {
                box.SetColors(Color.Black, Color.LightYellow);
                box.SetColors(Color.DarkBlue, Color.LightPink);
                box.SetFonts(bigBody, bigTitle, 30);
                Pump(400);
                Undo(box);
                Check("look changes: one undo takes the text back", box.Text == "제목\n본문", box.Text.Replace("\n", "|"));
                box.SetFonts(body, title, 24);
                Undo(box); // 되돌릴 것이 없거나, 되돌린 것을 다시 하는 판이 있다
            }

            fresh();
            Partial(box, () => box.SetFonts(body, title, 24));

            // 치자마자 고르면 고른 것을 놓을 때까지 꾸미지 않는다
            fresh();
            box.SelectedText = " **굵게**";
            box.Select(0, 2);
            Pump(700);
            Check("selecting: left alone", !Bold(box, 8) && box.SelectionLength == 2);
            box.Select(box.TextLength, 0);
            Pump(700);
            Check("selection dropped: styled", Bold(box, 8));

            // 되돌리기로 살아난 글은 골라진 채여도 꾸며진다
            foreach (var before in new[] { "제목\n본문 **굵게**", "본문 # **굵게**" })
            {
                fresh();
                box.Text = before;
                Pump(400);
                box.ClearUndo();
                SendMessage(box.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1));
                Char(box, 'a');
                Pump(400);
                Undo(box);
                Pump(700);
                Check("undone: styled", box.Text == before && Bold(box, before.IndexOf("굵게")), Flat(box.Text) + " selected " + box.SelectionLength);
            }

            Replace(() => { fresh(); return box; }, b => b.SetFonts(body, title, 24));
            fresh();
            Broken(box);

            // 긴 메모에서 글자 하나를 치면 그 줄만 꾸민다
            fresh();
            box.Text = string.Join("\n", Enumerable.Range(0, 1000).Select(i => "- [ ] " + i + " 긴 메모 **굵게** 줄 `c` ~~x~~"));
            Pump(500);
            box.Select(box.TextLength, 0);
            Pump(500);
            box.SelectedText = "a";
            var longest = 0L;
            for (var until = Stopwatch.StartNew(); until.ElapsedMilliseconds < 600;) { var w = Stopwatch.StartNew(); Application.DoEvents(); longest = Math.Max(longest, w.ElapsedMilliseconds); }
            Check("1000 lines: one letter is quick", longest < 500, longest + "ms");

            // 맨 끝에 둔다: 조합하던 글자가 입력기에 남아 다음 시험에 섞인다
            fresh();
            Type(box, "하");
            Pump(20);
            var thrown = "";
            System.Threading.ThreadExceptionEventHandler onThrow = (o, e) => thrown += e.Exception.GetType().Name;
            Application.ThreadException += onThrow;
            box.Dispose();
            Pump(700);
            Application.ThreadException -= onThrow;
            Check("disposed while composing: no exception", thrown == "", thrown);
        }
        Console.WriteLine("failed " + failed);
        return failed;
    }
}
