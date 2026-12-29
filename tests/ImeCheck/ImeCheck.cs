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

    static string Only = ""; // 셋째 인자 veil 이면 숨기기와 단축키만, rest 면 나머지만 본다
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

    // ── 커서가 없는 줄의 기호 숨기기 ──

    [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IDoc
    {
        void S1(); void S2(); void S3(); void S4(); void S5(); void S6(); void S7(); void S8(); void S9(); void S10(); void S11(); void S12(); void S13(); void S14(); void S15(); void S16(); void S17();
        IRange Range(int start, int end);
    }
    [ComImport, Guid("8CC497C2-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IRange { void S1(); void S2(); void S3(); void S4(); void S5(); void S6(); void S7(); void S8(); void S9(); void S10(); void S11(); IFont GetFont(); }
    [ComImport, Guid("8CC497C3-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
    interface IFont
    {
        void S1(); void S2(); void S3(); void S4(); void S5(); void S6(); void S7(); void S8(); void S9(); void S10(); void S11(); void S12(); void S13(); void S14(); void S15(); void S16(); void S17(); void S18(); void S19(); int GetHidden();
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref IntPtr lParam);

    /// <summary>화면에 보이는 글. 선택을 건드리지 않고 글자마다 숨었는지 묻는다.</summary>
    static string Shown(NoteEditor box)
    {
        var ole = IntPtr.Zero;
        SendMessage(box.Handle, 0x43C, IntPtr.Zero, ref ole);
        var doc = (IDoc)Marshal.GetObjectForIUnknown(ole);
        Marshal.Release(ole);
        var text = box.Text;
        return Flat(string.Concat(text.Where((c, i) => doc.Range(i, i + 1).GetFont().GetHidden() == 0)));
    }

    static void Key(NoteEditor box, Keys key)
    {
        var m = new Message { HWnd = box.Handle, Msg = 0x100, WParam = (IntPtr)(int)(key & Keys.KeyCode) };
        held = key & Keys.Modifiers;
        // 단축키는 ProcessCmdKey 로, 화살표는 글 상자로 바로 간다
        var args = new object[] { m, key };
        var done = (bool)typeof(NoteEditor).GetMethod("ProcessCmdKey", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(box, args);
        if (!done) SendMessage(box.Handle, 0x100, m.WParam, (IntPtr)1);
        Application.DoEvents();
    }
    static Keys held;

    static void Veils(Func<NoteEditor> fresh, Control other)
    {
        const string Text = "첫 줄\n# 큰 **제목**\n- [ ] *할* 일\n1. ~~하나~~\n> `code` 말\n```\n**안**\n```\n끝";
        const string Bare = "첫 줄|큰 제목|- [ ] 할 일|1. 하나|code 말||**안**||끝";
        var box = fresh();
        box.Text = Text;
        box.Select(0, 0);
        Pump(320);
        Check("marks are hidden away from the caret", Shown(box) == Bare && !box.VeilOff, Shown(box));
        Check("hidden: text is the same", box.Text == Text && box.TextLength == Text.Length && box.StyleErrors == 0, "veil off " + box.VeilOff + ", errors " + box.StyleErrors + ", focused " + box.Focused);

        var wrong = "";
        var lines = Text.Split('\n');
        var bare = Bare.Split('|');
        Func<string> expected = () =>
        {
            var now = (string[])bare.Clone();
            var line = Text.Substring(0, box.SelectionStart).Count(c => c == '\n');
            now[line] = lines[line];
            return string.Join("|", now);
        };
        // 화살표로 처음부터 끝까지, 다시 처음까지
        foreach (var key in new[] { Keys.Right, Keys.Left, Keys.Down, Keys.Up })
        {
            int steps = 0, stuck = 0;
            for (var last = -1; steps < 200; steps++)
            {
                if (Shown(box) != expected()) wrong += key + "@" + box.SelectionStart + " " + Shown(box) + "; ";
                if (box.SelectionStart == last && ++stuck > 2) break;
                last = box.SelectionStart;
                Key(box, key);
            }
            Check("arrows " + key + ": reaches the end", key == Keys.Right || key == Keys.Down ? box.SelectionStart >= Text.Length - 1 : box.SelectionStart <= 3, box.SelectionStart + " after " + steps);
        }
        Check("arrows: marks show only on the caret line", wrong == "" && box.Text == Text, wrong);

        // 위아래로 갈 때 짧은 줄을 지나도 원래 칸으로 돌아온다
        box = fresh();
        box.Text = "하나\nabcdefghij klmnop\n# **x**\nabcdefghij klmnop";
        Pump(320);
        box.Select(3 + 12, 0);
        Key(box, Keys.Down); Key(box, Keys.Down);
        var want = box.Text.LastIndexOf("abc") + 12;
        Check("arrows down over a short line: column kept", Math.Abs(box.SelectionStart - want) <= 1, box.SelectionStart + " wanted " + want);

        // 줄 처음에서 백스페이스: 줄만 합쳐지고 기호는 그대로
        box = fresh();
        box.Text = "가\n**나** 다\n**라**";
        Pump(320);
        box.Select(2, 0);
        Key(box, Keys.Back);
        Pump(320);
        Check("Backspace at line start joins lines only", box.Text == "가**나** 다\n**라**" && Shown(box) == "가**나** 다|라", Flat(box.Text) + " / " + Shown(box));
        box.Select(0, 0); box.Select(box.TextLength, 0);
        Key(box, Keys.Back);
        Pump(320);
        Check("Backspace at line end takes the mark it shows", box.Text == "가**나** 다\n**라*" && Shown(box) == "가나 다|**라*", Flat(box.Text) + " / " + Shown(box));

        // 다른 줄로 가자마자(기다리지 않고) 친 글자는 보인다
        box = fresh();
        box.Text = "가\n**나**";
        Pump(320);
        box.Select(box.TextLength, 0);
        Char(box, 'x');
        Check("typed right after moving: visible", Shown(box) == "가|**나**x", Shown(box));
        Pump(320);
        box.Select(0, 0);
        Check("leave again: hidden", Shown(box) == "가|나x", Shown(box));

        // 숨은 기호에 걸쳐 골라 덮어 쓰기, 되돌리기
        foreach (var how in new[] { "type", "paste", "delete" })
        {
            box = fresh();
            box.Text = "가나\n**다라** 마\n**바**";
            Pump(320);
            box.ClearUndo();
            box.Select(1, 6); // "나\n**다라" 의 앞부분
            if (how == "type") Char(box, 'x'); else if (how == "paste") box.SelectedText = "붙임"; else Key(box, Keys.Delete);
            var after = "가" + (how == "type" ? "x" : how == "paste" ? "붙임" : "") + "** 마\n**바**";
            if (how == "delete" && box.Text.Length > after.Length) { Console.WriteLine("SKIP delete key"); continue; }
            Check("over hidden marks, " + how, box.Text == after && Shown(box).StartsWith(Flat(after).Substring(0, how == "paste" ? 3 : how == "type" ? 2 : 1)), Flat(box.Text) + " / " + Shown(box));
            Pump(320);
            Check("over hidden marks, " + how + ": settled", Shown(box) == Flat("가" + (how == "type" ? "x" : how == "paste" ? "붙임" : "") + "** 마\n바"), Shown(box));
            for (var i = 0; i < 9 && box.Text != "가나\n**다라** 마\n**바**"; i++) { Undo(box); Pump(20); }
            Pump(320);
            Check("over hidden marks, " + how + ": undo", box.Text == "가나\n**다라** 마\n**바**", Flat(box.Text));
            box.Select(0, 0);
            Pump(320);
            Check("over hidden marks, " + how + ": undo, hidden again", Shown(box) == "가나|다라 마|바", Shown(box));
        }

        // 복사: 숨은 기호도 함께, 복사한 뒤에는 다시 숨는다
        box = fresh();
        box.Text = Text;
        box.Select(0, 0);
        Pump(320);
        SendMessage(box.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1));
        Check("select all: nothing moves", Shown(box) == Bare, Shown(box));
        Check("selected text has the marks", box.SelectedText == Text, Flat(box.SelectedText));
        Clipboard.Clear();
        Key(box, Keys.Control | Keys.C);
        Check("copy: whole text with marks", Clipboard.GetText().Replace("\r\n", "\n").TrimEnd('\n') == Text, Flat(Clipboard.GetText()));
        Check("copy: rich text has the marks shown", !(Clipboard.GetText(TextDataFormat.Rtf) ?? "").Contains("\\v"), "");
        Check("copy: hidden again, still selected", Shown(box) == Bare && box.SelectionLength >= Text.Length, Shown(box));
        // 고치자마자 복사해도 같다
        box.Select(0, 0);
        Char(box, 'z');
        SendMessage(box.Handle, 0xB1, IntPtr.Zero, (IntPtr)(-1));
        Clipboard.Clear();
        Key(box, Keys.Control | Keys.C);
        Check("copy right after typing: rich text has the marks shown", Clipboard.GetText().Replace("\r\n", "\n").TrimEnd('\n') == "z" + Text && !(Clipboard.GetText(TextDataFormat.Rtf) ?? "").Contains("\\v"), Flat(Clipboard.GetText()));
        Undo(box);
        box.Select(0, 0);
        Pump(320);
        Check("copy right after typing: hidden again", Shown(box) == Bare, Shown(box));
        box.Select(6, 8);
        Key(box, Keys.Control | Keys.X);
        Check("cut: with marks", Clipboard.GetText() == Text.Substring(6, 8) && box.Text == Text.Remove(6, 8), Flat(Clipboard.GetText()));
        Undo(box);
        Check("cut: undo", box.Text == Text, Flat(box.Text));

        // 한 줄 안에서 고르면 그 줄이 보이고, 고른 것은 그대로다. 여러 줄을 고르면 보이던 줄이 그대로다
        box = fresh();
        box.Text = "가\n**나다** 라\n**마**";
        box.Select(0, 0);
        Pump(320);
        box.Select(4, 2);
        Pump(320);
        Check("a word selected: its line shows", Shown(box) == "가|**나다** 라|마" && box.SelectedText == "나다", Shown(box));
        box.Select(4, 9);
        Pump(320);
        box.SetColors(Color.Black, Color.LightYellow);
        Check("lines selected: nothing moves", Shown(box) == "가|**나다** 라|마" && box.SelectionStart == 4 && box.SelectionLength == 9, Shown(box));

        // 초점을 잃으면 모두 숨고, 돌아오면 그 줄만 보인다
        box = fresh();
        box.Text = "가\n**나**";
        box.Select(5, 0);
        Pump(320);
        other.Focus();
        Pump(320);
        Check("focus lost: all hidden", Shown(box) == "가|나", Shown(box));
        box.Focus();
        Pump(320);
        Check("focus back: caret line shows", Shown(box) == "가|**나**", Shown(box));

        // 다른 줄에서 조합을 시작해도 그 줄이 먼저 보이고, 조합 중에는 건드리지 않는다
        box = fresh();
        box.Text = "가\n**나** ";
        box.Select(0, 0);
        Pump(320);
        box.Select(box.TextLength, 0);
        Type(box, "하");
        Pump(320);
        if (Typing(box) != "하") Console.WriteLine("SKIP composing on a hidden line");
        else
        {
            Check("composing: line shown, letter visible", Shown(box).StartsWith("가|**나** "), Shown(box));
            Ime(box, c => ImmNotifyIME(c, 0x15, 1, 0));
            Pump(320);
            Check("composed", box.Text == "가\n**나** 하" && Shown(box) == "가|**나** 하", Shown(box));
        }

        // 숨긴 글자가 글에서 빠지는 윈도우라면 모두 보이고 더 숨기지 않는다. 글을 통째로 읽는 다른 길도 같은 글을 준다
        const System.Reflection.BindingFlags inside = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        box = fresh();
        box.Text = Text;
        box.Select(0, 0);
        Pump(320);
        var raw = (string)typeof(NoteEditor).GetMethod("Raw", inside).Invoke(box, null);
        Check("reading past hidden letters: same text", raw == Text, Flat(raw ?? "null"));
        typeof(NoteEditor).GetMethod("ShowMarks", inside).Invoke(box, null);
        Check("hiding turned off: all marks show", Shown(box) == Flat(Text) && box.VeilOff, Shown(box));
        Key(box, Keys.Down);
        box.AppendText("\n**더**");
        Pump(320);
        Check("hiding turned off: stays off", Shown(box) == Flat(Text) + "|**더**", Shown(box));

        // 긴 메모에서 줄을 옮겨 다니고 글자 크기를 바꾸는 데 걸리는 시간
        box = fresh();
        box.Text = string.Join("\n", Enumerable.Range(0, 1000).Select(i => "- [ ] " + i + " 긴 메모 **굵게** 줄 `c` ~~x~~"));
        var whole = Stopwatch.StartNew();
        Pump(20);
        box.Select(0, 0);
        Pump(1);
        var first = whole.ElapsedMilliseconds;
        var moves = new System.Collections.Generic.List<long>();
        for (var i = 0; i < 40; i++) { var w = Stopwatch.StartNew(); Key(box, Keys.Down); moves.Add(w.ElapsedMilliseconds); }
        moves.Sort();
        Check("1000 lines: moving down is quick", moves[20] < 60 && moves[39] < 250, "half " + moves[20] + "ms, slowest " + moves[39] + "ms, first look " + first + "ms");

        // 아무렇게나 고치고 옮겨도 글은 그대로고, 보이는 것은 규칙대로다
        var pieces = new[] { "a", " ", "\n", "**", "`c`", "```\n", "# ", "- [ ] ", "> ", "가나", "**굵게**\n", "~~x~~" };
        int bad = 0;
        var clock = Stopwatch.StartNew();
        for (var seed = First; seed < First + 5 * Rounds; seed++)
        {
            var random = new Random(seed);
            box = fresh();
            box.Text = Text;
            Pump(20);
            var model = Text;
            for (var i = 0; i < 40; i++)
            {
                int at = random.Next(model.Length + 1), length = random.Next(3) == 0 ? random.Next(Math.Min(9, model.Length - at) + 1) : 0;
                box.Select(at, length);
                var how = random.Next(6);
                if (how == 0) Key(box, new[] { Keys.Up, Keys.Down, Keys.Left, Keys.Right }[random.Next(4)]);
                else if (how == 1) { var piece = pieces[random.Next(pieces.Length)]; box.SelectedText = piece; model = model.Remove(at, length).Insert(at, piece); }
                else if (how == 2) { Char(box, 'z'); model = model.Remove(at, length).Insert(at, "z"); }
                else if (how == 3 && (length > 0 || at > 0)) { Key(box, Keys.Back); model = length > 0 ? model.Remove(at, length) : model.Remove(at - 1, 1); }
                else if (how == 4)
                {
                    var style = new[] { Keys.B, Keys.I, Keys.Shift | Keys.X }[random.Next(3)];
                    var e = JjokPin.Core.Markdown.Toggle(model, at, length, style == Keys.B ? JjokPin.Core.MdStyle.Bold : style == Keys.I ? JjokPin.Core.MdStyle.Italic : JjokPin.Core.MdStyle.Strike);
                    if (e != null) model = model.Remove(e.Start, e.Length).Insert(e.Start, e.Text);
                    Key(box, Keys.Control | style);
                }
                if (box.SelectionLength > 0) box.Select(box.SelectionStart, 0);
                if (random.Next(3) == 0) Pump(270);
                else continue;
                int from, to;
                JjokPin.Core.Markdown.LinesAt(model, box.SelectionStart, box.SelectionStart, out from, out to);
                var see = model.ToCharArray();
                foreach (var r in JjokPin.Core.Markdown.Hide(JjokPin.Core.Markdown.Parse(model), from, to))
                    if ((r.Style & JjokPin.Core.MdStyle.Hidden) != 0) for (var k = r.Start; k < r.Start + r.Length; k++) see[k] = '\0';
                var right = Flat(new string(see).Replace("\0", ""));
                if (box.Text == model && Shown(box) == right) continue;
                if (bad++ < 2) Console.WriteLine("seed " + seed + " step " + i + " how " + how + "\n text  " + Flat(box.Text) + "\n model " + Flat(model) + "\n shown " + Shown(box) + "\n right " + right);
                model = box.Text;
            }
        }
        Check("random editing: text and hidden marks are right", bad == 0 && box.StyleErrors == 0 && !box.VeilOff, bad + " bad, " + clock.ElapsedMilliseconds / 1000 + "s");
    }

    static void Shortcuts(Func<NoteEditor> fresh)
    {
        Action<string, string, int, int, Keys, string, string> go = (name, text, at, length, key, expected, selected) =>
        {
            var box = fresh();
            box.Text = text;
            Pump(320);
            box.ClearUndo();
            box.Select(at, length);
            Key(box, key);
            Check(name, box.Text == expected && box.SelectedText == selected && box.StyleErrors == 0, Flat(box.Text) + " selected " + Flat(box.SelectedText));
            Pump(320);
            Undo(box);
            Check(name + ": one undo", box.Text == text, Flat(box.Text));
            Redo(box);
            Check(name + ": redo", box.Text == expected, Flat(box.Text));
        };
        var ctrl = Keys.Control;
        go("Ctrl+B", "가\n나다 라", 2, 2, ctrl | Keys.B, "가\n**나다** 라", "나다");
        go("Ctrl+I", "가\n나다 라", 2, 2, ctrl | Keys.I, "가\n*나다* 라", "나다");
        go("Ctrl+Shift+X", "가\n나다 라", 2, 2, ctrl | Keys.Shift | Keys.X, "가\n~~나다~~ 라", "나다");
        go("Ctrl+B off", "가\n**나다** 라", 4, 2, ctrl | Keys.B, "가\n나다 라", "나다");
        go("Ctrl+B two lines", "가\n나다\n- 라", 2, 6, ctrl | Keys.B, "가\n**나다**\n- **라**", "나다**\n- **라");
        go("Ctrl+B nothing selected", "가\n나", 3, 0, ctrl | Keys.B, "가\n나****", "");

        var box2 = fresh();
        box2.Text = "";
        Pump(320);
        box2.ClearUndo();
        foreach (var c in "ab") Char(box2, c);
        Key(box2, ctrl | Keys.B);
        foreach (var c in "cd") Char(box2, c);
        Key(box2, ctrl | Keys.B); // 다 쓰고 다시 누르면 밖으로
        Char(box2, 'e');
        Check("type, Ctrl+B, type, Ctrl+B, type", box2.Text == "ab**cd**e", box2.Text);
        for (var i = 0; i < 9 && box2.Text != "ab"; i++) Undo(box2);
        Check("undone back to before the shortcut", box2.Text == "ab", box2.Text);

        box2 = fresh();
        box2.Text = "가 나";
        Pump(320);
        box2.ReadOnly = true;
        box2.Select(0, 1);
        Key(box2, ctrl | Keys.B);
        Check("read-only: untouched", box2.Text == "가 나", box2.Text);

        // 한글을 조합하는 중에 누른다: 조합하던 글자가 먼저 들어가고 하나도 빠지지 않는다
        foreach (var key in new[] { ctrl | Keys.B, ctrl | Keys.I, ctrl | Keys.Shift | Keys.X })
        {
            box2 = fresh();
            box2.Text = "가 ";
            box2.Select(2, 0);
            Pump(320);
            box2.ClearUndo();
            Type(box2, "한");
            Pump(50);
            if (Typing(box2) != "한") { Console.WriteLine("SKIP shortcut while composing"); break; }
            Key(box2, key);
            Pump(320);
            var mark = key == (ctrl | Keys.B) ? "**" : key == (ctrl | Keys.I) ? "*" : "~~";
            Check("composing, " + key, box2.Text == "가 한" + mark + mark && box2.SelectionStart == 3 + mark.Length && Typing(box2) == "", box2.Text + " " + box2.SelectionStart);
            Undo(box2);
            Check("composing, " + key + ": one undo keeps the letter", box2.Text == "가 한", box2.Text);
        }
    }

    [STAThread]
    static int Main(string[] args)
    {
        if (args.Length > 2) Only = args[2];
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

            if (Only != "rest")
            {
                Shortcuts(() => { fresh(); return box; });
                Veils(() => { fresh(); return box; }, other);
            }
            if (Only == "veil") { Console.WriteLine("failed " + failed); return failed; }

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
