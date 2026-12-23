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

    static int failed;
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

    [STAThread]
    static int Main()
    {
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
