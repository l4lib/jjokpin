using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>직접 친 글과 메모장에서 복사해 붙인 글의 글자 사이와 줄 사이가 같은지 잰다. 저장하고 다시 연 뒤도 본다.</summary>
static partial class WindowCheck
{
    // gap: C++ 헤더의 CHARFORMAT2W 는 CHARFORMATW 를 이어받아 글꼴 이름 뒤에 두 바이트가 빈다
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 2)]
    struct Look
    {
        public int cbSize; public uint dwMask, dwEffects; public int yHeight, yOffset, crTextColor; public byte bCharSet, bPitchAndFamily;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szFaceName;
        public short gap, wWeight, sSpacing; public int crBackColor, lcid, dwReserved; public short sStyle, wKerning; public byte bUnderlineType, bAnimation, bRevAuthor, bUnderlineColor;
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Look lParam);
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, ref Point wParam, IntPtr lParam);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadKeyboardLayout(string id, int flags);
    [DllImport("user32.dll")] static extern IntPtr ActivateKeyboardLayout(IntPtr layout, int flags);
    [DllImport("user32.dll")] static extern IntPtr GetKeyboardLayout(int thread);
    [DllImport("user32.dll")] static extern bool OpenClipboard(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool EmptyClipboard();
    [DllImport("user32.dll")] static extern bool CloseClipboard();
    [DllImport("user32.dll")] static extern IntPtr SetClipboardData(int format, IntPtr data);
    [DllImport("imm32.dll")] static extern bool ImmIsIME(IntPtr layout);

    // 메모장처럼 CF_UNICODETEXT 하나만 올린다
    static void NotepadCopy(Control owner, string text)
    {
        var open = false;
        for (var i = 0; i < 20 && !(open = OpenClipboard(owner.Handle)); i++) Thread.Sleep(20);
        var put = open && EmptyClipboard() && SetClipboardData(13, Marshal.StringToHGlobalUni(text)) != IntPtr.Zero; // 이 뒤로 메모리는 윈도우 것이다
        if (open) CloseClipboard();
        if (!put) Check("copied to the clipboard", false, Codes(text));
    }

    static void Press(byte key, bool shift)
    {
        if (shift) keybd_event(0x10, 0, 0, IntPtr.Zero);
        keybd_event(key, 0, 0, IntPtr.Zero);
        keybd_event(key, 0, 2, IntPtr.Zero);
        if (shift) keybd_event(0x10, 0, 2, IntPtr.Zero);
        Pump(40);
    }

    // 진짜 키로 친다. 시험에 쓰는 글자만 안다
    static void TypeKeys(string text)
    {
        foreach (var c in text)
            if (c == '\n') Press(13, false); else if (c == '\t') Press(9, false); else if (c == ' ') Press(32, false); else Press((byte)char.ToUpperInvariant(c), char.IsUpper(c));
    }

    static Point At(NoteEditor box, int i)
    {
        var p = Point.Empty;
        SendMessage(box.Handle, 0xD6, ref p, (IntPtr)i); // EM_POSFROMCHAR
        return p;
    }

    // 글자마다: 다음 글자까지의 폭
    static string Widths(NoteEditor box, int from, int length) => string.Join(",", Enumerable.Range(from, length).Select(i => At(box, i + 1).Y == At(box, i).Y ? (At(box, i + 1).X - At(box, i).X).ToString() : "-"));

    static string Lines(NoteEditor box)
    {
        var text = box.Text;
        var starts = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++) if (text[i] == '\n') starts.Add(i + 1);
        return string.Join(",", starts.Select(i => At(box, i).Y));
    }

    static string LookAt(NoteEditor box, int from, int length, bool lang = true)
    {
        int start = box.SelectionStart, selected = box.SelectionLength;
        var seen = new List<string>();
        for (var i = from; i < from + length; i++)
        {
            box.Select(i, 1);
            var f = new Look { szFaceName = "" };
            f.cbSize = Marshal.SizeOf(typeof(Look));
            SendMessage(box.Handle, 0x43A, (IntPtr)1, ref f); // EM_GETCHARFORMAT, SCF_SELECTION
            var s = f.szFaceName + " " + f.yHeight / 20.0 + "pt charset " + f.bCharSet + " pitch " + f.bPitchAndFamily + " weight " + f.wWeight + " bold " + (f.dwEffects & 1) + " spacing " + f.sSpacing + " kerning " + f.wKerning + (lang ? " lang " + (f.lcid & 0xFFFF).ToString("x4") : "");
            if (seen.Count == 0 || seen[seen.Count - 1] != s) seen.Add(s);
        }
        box.Select(start, selected);
        return string.Join(" | ", seen);
    }

    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    struct Para
    {
        public int cbSize; public uint dwMask; public short wNumbering, wEffects; public int dxStartIndent, dxRightIndent, dxOffset; public short wAlignment, cTabCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] rgxTabs;
        public int dySpaceBefore, dySpaceAfter, dyLineSpacing; public short sStyle; public byte bLineSpacingRule, bOutlineLevel;
        public short wShadingWeight, wShadingStyle, wNumberingStart, wNumberingStyle, wNumberingTab, wBorderSpace, wBorderWidth, wBorders;
    }
    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Para lParam);

    // 제목 줄과 그다음 줄: 줄의 자리, 문단 간격, 글자(줄 끝 글자까지) 글꼴
    static string FirstLines(NoteEditor box)
    {
        var text = box.Text;
        int start = box.SelectionStart, selected = box.SelectionLength, from = 0;
        var seen = "lines " + Lines(box) + ", zoom " + box.ZoomFactor + ", options " + SendMessage(box.Handle, 0x479, IntPtr.Zero, IntPtr.Zero).ToString("x");
        for (var line = 0; line < 2 && from < text.Length; line++)
        {
            var end = text.IndexOf('\n', from);
            if (end < 0) end = text.Length - 1;
            box.Select(from, 0);
            var p = new Para { rgxTabs = new int[32] };
            p.cbSize = Marshal.SizeOf(typeof(Para));
            SendMessage(box.Handle, 0x43D, IntPtr.Zero, ref p); // EM_GETPARAFORMAT
            seen += "\n         line " + line + ": before " + p.dySpaceBefore + " after " + p.dySpaceAfter + " spacing " + p.dyLineSpacing + " rule " + p.bLineSpacingRule + " | " + LookAt(box, from, end - from + 1);
            from = end + 1;
        }
        box.Select(start, selected);
        return seen;
    }

    static string Codes(string text) => string.Concat(text.Select(c => c == '\n' ? "\\n" : c == '\r' ? "\\r" : c == '\t' ? "\\t" : c < 127 ? c.ToString() : "\\u" + ((int)c).ToString("x4")));

    // 쓰는 사람이 할 수 있는 일과 윈도우가 알리는 일 뒤에도 글 상자의 창이 처음 그대로인지
    static void KeepsWindow(TrayApp app, NoteForm form)
    {
        var box = Field<NoteEditor>(form, "box");
        var settings = Field<Settings>(app, "settings");
        form.BringUp();
        Pump(400);
        IntPtr handle = box.Handle, owner = form.Handle;
        var lines = Lines(box);
        Action<string, Action> keeps = (name, act) =>
        {
            act();
            Pump(350);
            Check(name + ": the text box keeps its window", box.IsHandleCreated && box.Handle == handle && form.Handle == owner, handle + " -> " + (box.IsHandleCreated ? box.Handle.ToString() : "none"));
        };
        keeps("pinned", () => form.SetTopMost(true));
        keeps("let go", () => form.SetTopMost(false));
        keeps("all pinned", () => Call(app, "PinAll"));
        keeps("all let go", () => Call(app, "PinAll"));
        foreach (var o in new[] { 0.4, 1.0 }) keeps("opacity " + o, () => { form.Note.Meta.Opacity = o; form.ApplyLook(); });
        keeps("colour", () => { form.Note.Meta.Color = (form.Note.Meta.Color + 1) % 5; form.ApplyLook(); });
        keeps("theme dark", () => Call(app, "SetTheme", true));
        keeps("theme light", () => Call(app, "SetTheme", false));
        var family = settings.FontFamily;
        keeps("another font in the settings", () => { settings.FontFamily = "Arial"; form.ApplyLook(); });
        keeps("the font put back", () => { settings.FontFamily = family; form.ApplyLook(); });
        var size = form.Note.Meta.FontSize;
        keeps("bigger letters", () => { form.Note.Meta.FontSize = size + 4; form.ApplyLook(); });
        keeps("letters put back", () => { form.Note.Meta.FontSize = size; form.ApplyLook(); });
        keeps("resized", () => form.Size = new Size(form.Width + 60, form.Height - 40));
        keeps("hidden and shown", () => { form.HideNote(); Pump(200); form.BringUp(); });
        keeps("all hidden and shown", () => { Call(app, "HideAll"); Pump(200); Call(app, "ShowAll"); });
        keeps("read-only and back", () => { box.ReadOnly = true; box.ReadOnly = false; });
        foreach (var f in Forms(app)) if (f != form) f.HideNote(); // 겹쳐 있으면 아래에서 누르는 것이 다른 메모로 간다
        form.BringUp();
        Pump(200);
        keeps("note locked", () => Asked(First, () => Menu(form, "이 메모 잠그기")));
        Check("the note is locked", form.Note.Sealed);
        keeps("note opened with the password", () => Asked(Enter, () => Click(Middle(Field<Control>(form, "locked")))));
        Check("the note is open", !form.Note.Sealed);
        keeps("locked by Windows, then opened", () => { app.LockNow(); Pump(300); Asked(Enter, () => Click(Middle(Field<Control>(form, "locked")))); });
        // 윈도우가 테마, 색, 설정, 글꼴, 화면이 바뀌었다고 알릴 때
        foreach (var m in new[] { Tuple.Create("theme", 0x31A), Tuple.Create("system colours", 0x15), Tuple.Create("settings", 0x1A), Tuple.Create("fonts", 0x1D), Tuple.Create("display", 0x7E) })
            keeps("Windows says changed: " + m.Item1, () => { SendMessage(form.Handle, m.Item2, IntPtr.Zero, IntPtr.Zero); SendMessage(box.Handle, m.Item2, IntPtr.Zero, IntPtr.Zero); });
        Check("after all that: the lines are where they were", Lines(box) == lines, lines + " -> " + Lines(box));
    }

    static void Spaces(string to)
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-space-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        IntPtr english = LoadKeyboardLayout("00000409", 1), korean = LoadKeyboardLayout("00000412", 1);
        Console.WriteLine("layouts: english " + english.ToString("x") + ", korean " + korean.ToString("x") + " ime " + ImmIsIME(korean) + ", dpi " + (int)(Menus.Scale * 96) + ", windows " + Environment.OSVersion.Version);
        // 앞의 글, 넣을 글, 뒤의 글
        var places = new[]
        {
            new[] { "first line", "", "XML", "" },
            new[] { "title above a line", "", "XML", "\n다음" },
            new[] { "a whole note", "", "XML\nXML\nXML", "" },
            new[] { "second line", "제목\n", "XML", "\n다음" },
            new[] { "after hangul", "제목\n가나 ", "XML", " 다라\n다음" },
            new[] { "touching hangul", "제목\n가나", "XML", "다라\n다음" },
            new[] { "lower case", "제목\n", "xml version Tolerant AVATAR", "\n다음" },
            new[] { "tab and spaces", "제목\n", "X\tM  L", "\n다음" },
            new[] { "three lines", "제목\n", "XML\nXML\nXML", "\n다음" },
        };
        var ways = new Dictionary<string, Action<NoteEditor, string>>
        {
            { "typed, english layout", (box, text) => { ActivateKeyboardLayout(english, 0); Pump(50); TypeKeys(text); } },
            { "typed, korean layout", (box, text) => { ActivateKeyboardLayout(korean, 0); Pump(50); TypeKeys(text); } },
            { "typed, hangul key twice", (box, text) => { ActivateKeyboardLayout(korean, 0); Pump(50); Press(0x15, false); Press(0x15, false); TypeKeys(text); } },
            { "pasted, Ctrl+V", (box, text) => { ActivateKeyboardLayout(english, 0); NotepadCopy(box, text.Replace("\n", "\r\n")); keybd_event(0x11, 0, 0, IntPtr.Zero); Press((byte)'V', false); keybd_event(0x11, 0, 2, IntPtr.Zero); Pump(60); } },
            { "pasted, korean layout", (box, text) => { ActivateKeyboardLayout(korean, 0); NotepadCopy(box, text.Replace("\n", "\r\n")); box.PastePlain(); Pump(60); } },
        };
        // 이 둘은 꼭 재야 한다. 나머지는 러너에 한글 자판이 없으면 못 잴 수 있으므로 몇 개인지만 센다
        const string typed = "typed, english layout", pasted = "pasted, Ctrl+V";
        var skipped = 0;
        var results = new List<Tuple<string, string, string, int, int, string>>(); // 자리, 방법, 메모, 시작, 길이, 잰 값
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(400);
            foreach (var place in places)
            {
                string expected = null, font = null, name = place[0]; // 기준은 영문 자판으로 친 것
                foreach (var way in ways)
                {
                    app.NewNote();
                    var form = Forms(app).Last();
                    form.Location = new Point(60, 60);
                    form.Size = new Size(420, 260);
                    var box = Field<NoteEditor>(form, "box");
                    form.BringUp();
                    if (place[1] + place[3] != "") box.Text = place[1] + place[3];
                    box.Select(place[1].Length, 0);
                    Pump(320);
                    way.Value(box, place[2]);
                    var whole = place[1] + place[2] + place[3];
                    if (box.Text != whole)
                    {
                        if (way.Key == typed || way.Key == pasted) Check(name + ", " + way.Key + ": the text went in", false, Codes(box.Text));
                        else { skipped++; Console.WriteLine("SKIP " + name + ", " + way.Key + ": got " + Codes(box.Text)); }
                        form.Hide();
                        continue;
                    }
                    string early = Widths(box, place[1].Length, place[2].Length) + " lines " + Lines(box);
                    Pump(700);
                    string late = Widths(box, place[1].Length, place[2].Length) + " lines " + Lines(box);
                    var look = LookAt(box, place[1].Length, place[2].Length, false);
                    if (way.Key == typed) { expected = late; font = look; }
                    Check(name + ", " + way.Key + ": same widths and lines", late == expected, late);
                    Check(name + ", " + way.Key + ": same font", look == font, look == font ? "" : font + " -> " + look);
                    if (early != late) Console.WriteLine("INFO before styling it was different: " + early);
                    Console.WriteLine("       " + LookAt(box, place[1].Length, place[2].Length));
                    if (name == "after hangul" || name == "first line") Console.WriteLine("       " + Codes(box.Rtf));
                    if (way.Key == typed || way.Key == pasted) Console.WriteLine("INFO " + name + ", " + way.Key + ": " + FirstLines(box));
                    form.Save();
                    results.Add(Tuple.Create(name, way.Key, form.Note.Id, place[1].Length, place[2].Length, late));
                    form.Hide();
                }
            }
            // 한글을 입력기로 친 것과 붙인 것. 러너에 한글 입력기가 없으면 잴 수 없다
            string hangul = null;
            foreach (var typing in new[] { false, true })
            {
                app.NewNote();
                var form = Forms(app).Last();
                form.Location = new Point(60, 60);
                form.Size = new Size(420, 260);
                var box = Field<NoteEditor>(form, "box");
                form.BringUp();
                Pump(320);
                const string whole = "가나\n가나\n가나";
                if (!typing) { NotepadCopy(box, whole.Replace("\n", "\r\n")); box.PastePlain(); }
                else
                {
                    ActivateKeyboardLayout(korean, 0);
                    Pump(200);
                    for (var i = 0; i < 2 && box.Text != whole; i++)
                    {
                        box.Text = "";
                        Pump(300);
                        Press(0x15, false); // 한/영. 처음 상태를 모르므로 안 되면 한 번 더 바꿔 본다
                        foreach (var c in "rksk\nrksk\nrksk") TypeKeys(c.ToString());
                        Press((byte)Keys.Right, false);
                        Pump(300);
                    }
                }
                Pump(900);
                var now = Lines(box);
                Console.WriteLine("INFO hangul " + (typing ? "typed" : "pasted") + " " + Codes(box.Text) + ": " + FirstLines(box));
                if (!typing) hangul = now;
                else if (box.Text != whole) { skipped++; Console.WriteLine("SKIP hangul typed: got " + Codes(box.Text)); }
                else Check("hangul typed and pasted: same lines", now == hangul, hangul + " -> " + now);
                form.Hide();
            }
            // 붙여야만 넣을 수 있는 글자. 다르게 보이는 것이 맞고, 얼마나 다른지만 적는다
            foreach (var text in new[] { "XML", "XML\r\n", "ＸＭＬ", "X\u00A0M\u00A0L", "X M L", "\uFEFFXML", "X\u200BM\u200BL", "\"XML\"", "“XML”" })
            {
                app.NewNote();
                var form = Forms(app).Last();
                form.Size = new Size(420, 260);
                var box = Field<NoteEditor>(form, "box");
                form.BringUp();
                box.Text = "제목\n\n다음";
                box.Select(3, 0);
                Pump(320);
                NotepadCopy(box, text);
                box.PastePlain();
                Pump(700);
                Console.WriteLine("INFO pasted " + Codes(text) + " -> " + Codes(box.Text) + " widths " + Widths(box, 3, text.TrimEnd('\r', '\n').Length) + " lines " + Lines(box) + " " + LookAt(box, 3, text.TrimEnd('\r', '\n').Length));
                form.Hide();
            }
            // 한 메모에 나란히: 친 줄과 붙인 줄
            app.NewNote();
            var side = Forms(app).Last();
            side.Location = new Point(60, 60);
            side.Size = new Size(420, 300);
            var both = Field<NoteEditor>(side, "box");
            side.BringUp();
            both.Text = "제목\n";
            both.Select(3, 0);
            Pump(320);
            ActivateKeyboardLayout(korean, 0);
            TypeKeys("XML XML\n");
            NotepadCopy(both, "XML XML\r\n");
            both.PastePlain();
            TypeKeys("XML XML");
            Pump(700);
            Console.WriteLine("INFO typed, pasted, typed: " + string.Join(" / ", new[] { 3, 11, 19 }.Select(i => Widths(both, i, 7))) + " lines " + Lines(both));
            if (to != null) { Directory.CreateDirectory(to); Shot(side, Path.Combine(to, "typed-pasted-typed.png")); }
            side.Save();
        }
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(400);
            foreach (var r in results)
            {
                var form = Forms(app).Single(f => f.Note.Id == r.Item3);
                var box = Field<NoteEditor>(form, "box");
                form.BringUp();
                Pump(320);
                var now = Widths(box, r.Item4, r.Item5) + " lines " + Lines(box);
                if (r.Item2 == typed)
                {
                    // 다르면 무엇이 다른지 볼 수 있게 적는다
                    Console.WriteLine("INFO opened again, " + r.Item1 + ": " + FirstLines(box));
                    if (to != null && r.Item1 == "second line") { Directory.CreateDirectory(to); Shot(form, Path.Combine(to, "opened-again.png")); }
                }
                Check(r.Item1 + ", " + r.Item2 + ": same after opening again", now == r.Item6, now == r.Item6 ? "" : r.Item6 + " -> " + now + " " + LookAt(box, r.Item4, r.Item5));
                if (r.Item2 == typed)
                {
                    // 글 상자의 창을 다시 만든 뒤. 윈폼이 서식이 든 글(RTF)로 옮겨 담아 진짜 윈도우에서는 제목 아래가 41 로 벌어진다(1.2.2 도 같다).
                    // 쪽핀에서는 생기지 않는 일이라(아래 KeepsWindow 와 모든 시험의 WatchBoxes 가 지킨다) 실패로 세지 않고 적기만 한다
                    var before = remade;
                    remaking = true;
                    typeof(Control).GetMethod("RecreateHandle", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(box, null);
                    remaking = false;
                    Check(r.Item1 + ": a window made again is noticed", remade == before + 1, (remade - before).ToString());
                    Pump(700);
                    var options = (long)SendMessage(box.Handle, 0x479, IntPtr.Zero, IntPtr.Zero); // EM_GETLANGOPTIONS
                    Check(r.Item1 + ": automatic fonts stay off", (options & 0x82) == 0, options.ToString("x"));
                    now = Widths(box, r.Item4, r.Item5) + " lines " + Lines(box);
                    Console.WriteLine("INFO " + r.Item1 + ", the box window made again: " + (now == r.Item6 ? "same" : r.Item6 + " -> " + now));
                }
                form.Hide();
            }
            // 친 메모는 바로 위에서 창을 억지로 다시 만들어 41 로 벌어져 있다. 그대로인 붙인 메모로 본다
            KeepsWindow(app, Forms(app).Single(f => f.Note.Id == results.First(r => r.Item1 == "second line" && r.Item2 == pasted).Item3));
        }
        ActivateKeyboardLayout(english, 0);
        Console.WriteLine("skipped " + skipped);
        Directory.Delete(dir, true);
    }
}
