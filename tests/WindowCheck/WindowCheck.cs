using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

static partial class WindowCheck
{
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);

    static int failed;
    static readonly Stopwatch clock = Stopwatch.StartNew();
    static long checkedAt;

    // 다른 프로그램 노릇: 화면을 넓게 덮은 보통 창
    static void Desk() => Application.Run(new Form { Text = "desk", StartPosition = FormStartPosition.Manual, Location = new System.Drawing.Point(52, 53), Size = new System.Drawing.Size(972, 627), BackColor = System.Drawing.Color.Black });

    // 60초 동안 아무 결과가 없으면 멈춘 자리를 적고 끝낸다
    static void Watch(Thread main, string part)
    {
        new Thread(() =>
        {
            while (clock.ElapsedMilliseconds - Interlocked.Read(ref checkedAt) < 60000) Thread.Sleep(500);
            Console.WriteLine("FAIL stopped for 60 s");
            // 멈춘 스레드의 창에 이름을 물으면 같이 멈출 수 있으므로 하나씩 5초만 기다린다
            foreach (var step in new Action[]
            {
                () => Screenshot(part + "-stopped-here"),
                () => Console.WriteLine("  windows:" + Order(false)),
                () => Console.WriteLine("  front: " + Front()),
#pragma warning disable 618
                () => { main.Suspend(); Console.WriteLine(new StackTrace(main, false)); },
#pragma warning restore 618
            })
            {
                var one = new Thread(() => { try { step(); } catch (Exception e) { Console.WriteLine("  " + e.Message); } }) { IsBackground = true };
                one.Start();
                if (!one.Join(5000)) Console.WriteLine("  no answer");
            }
            Process.GetCurrentProcess().Kill();
        }) { IsBackground = true }.Start();
    }
    static void Check(string name, bool ok, string more = "") { if (!ok) failed++; Interlocked.Exchange(ref checkedAt, clock.ElapsedMilliseconds); Console.WriteLine((ok ? "PASS " : "FAIL ") + (clock.ElapsedMilliseconds / 1000) + "s " + name + " " + more + (ok ? "" : " [front: " + Front() + "]" + Order())); }

    [DllImport("user32.dll")] static extern bool EnumWindows(EachWindow each, IntPtr data);
    static bool ReallyOnTop(IntPtr h) => (GetWindowLong(h, -20) & 8) != 0; // WS_EX_TOPMOST

    // 앞에서부터 보이는 창과 우리 폼(숨긴 것도). * 은 윈도우가 아는 항상 위, <는 주인 창. 다른 프로그램의 창은 종류만
    static string Order(bool names = true)
    {
        var text = new System.Text.StringBuilder();
        EnumWindows((h, d) =>
        {
            GetWindowThreadProcessId(h, out var process);
            var ours = process == Process.GetCurrentProcess().Id;
            var form = ours ? Control.FromHandle(h) as Form : null; // names 가 거짓이면 창에 이름을 묻지 않는다(멈춘 스레드는 답하지 않는다)
            if (form == null && !IsWindowVisible(h)) return true;
            var kind = new System.Text.StringBuilder(100);
            GetClassName(h, kind, 100);
            var owner = GetWindow(h, 4);
            text.Append("\n       ").Append(ReallyOnTop(h) ? "* " : "  ").Append(form != null ? (names ? "'" + form.Text + "' " : "") + form.GetType().Name : ours ? "ours " + kind : "another program " + kind)
                .Append(h == GetForegroundWindow() ? " (front)" : "").Append(IsWindowVisible(h) ? "" : " hidden").Append(owner == IntPtr.Zero ? "" : " < " + (Control.FromHandle(owner) is Form of ? names ? of.Text : of.GetType().Name : "a window without a form"));
            return true;
        }, IntPtr.Zero);
        return text.ToString();
    }

    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr hWnd, out int process);

    // 실패했을 때 글자가 가던 창. 다른 프로그램의 창이면 그렇다고 적는다
    static string Front()
    {
        var front = GetForegroundWindow();
        if (front == IntPtr.Zero) return "none";
        var kind = new System.Text.StringBuilder(100);
        var title = new System.Text.StringBuilder(100);
        GetClassName(front, kind, 100);
        GetWindowText(front, title, 100);
        GetWindowThreadProcessId(front, out var process);
        return (process == Process.GetCurrentProcess().Id ? "ours " : "another program ") + kind + " '" + title + "', focus " + (Form.ActiveForm?.ActiveControl?.GetType().Name ?? "-");
    }
    static void Pump(int ms) { for (var w = Stopwatch.StartNew(); w.ElapsedMilliseconds < ms; Thread.Sleep(5)) { Application.DoEvents(); WatchBoxes(); } }

    // 모든 시험에서: 메모의 글 상자 창은 한 번만 만들어져야 한다. 다시 만들어지면 진짜 윈도우에서 제목 아래가 벌어진다(SpaceCheck). 시험이 일부러 다시 만들 때만 remaking 을 켠다
    static bool remaking;
    static int remade;
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<NoteEditor, object> watched = new System.Runtime.CompilerServices.ConditionalWeakTable<NoteEditor, object>();
    static void WatchBoxes()
    {
        for (var i = Application.OpenForms.Count - 1; i >= 0; i--)
        {
            if (i >= Application.OpenForms.Count || !(Application.OpenForms[i] is NoteForm form) || form.InvokeRequired) continue;
            var box = Field<NoteEditor>(form, "box");
            if (!box.IsHandleCreated || watched.TryGetValue(box, out _)) continue;
            watched.Add(box, "");
            box.HandleCreated += Remade;
        }
    }
    static void Remade(object box, EventArgs e) { remade++; if (!remaking) Check("the text box window of a note is made only once", false, Environment.StackTrace); }
    static T Field<T>(object of, string name) => (T)of.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance).GetValue(of);
    static List<NoteForm> Forms(TrayApp app) => Field<List<NoteForm>>(app, "forms");

    // 진짜 키처럼 앞에 있는 창으로 간다
    static void Key(Keys key)
    {
        var extended = key == Keys.Down || key == Keys.Up ? 1 : 0;
        keybd_event((byte)key, 0, extended, IntPtr.Zero);
        Pump(30);
        keybd_event((byte)key, 0, extended | 2, IntPtr.Zero);
        Pump(200);
    }

    // 지역 변수가 창을 붙잡지 않게 따로 뺀다
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference MakeAndDelete(TrayApp app)
    {
        app.NewNote();
        Pump(20);
        var form = Forms(app).Last();
        app.Delete(form, null);
        Pump(10);
        return new WeakReference(form);
    }

    static void Arrows(NoteForm form)
    {
        form.BringUp();
        Pump(300);
        var menu = Field<ContextMenuStrip>(form, "menu");
        Func<int> at = () => menu.Items.Cast<ToolStripItem>().Where(i => i.Available && !(i is ToolStripSeparator)).ToList().FindIndex(i => i.Selected);
        Key(Keys.F10);
        var seen = new List<int> { at() };
        foreach (var key in new[] { Keys.Down, Keys.Down, Keys.Up }) { Key(key); seen.Add(at()); }
        Check("F10 menu: arrow keys move", seen.SequenceEqual(new[] { 0, 1, 2, 1 }), string.Join(",", seen));
        Key(Keys.Escape);
        Check("F10 menu: Esc closes", !menu.Visible);
    }

    // 절반 배율에서 만든 큰 메모. 지금 배율에서는 화면보다 커서 줄여 띄운다
    static void Big(NoteStore store, NoteForm form, int dpi)
    {
        Func<string> back = () => { var m = store.LoadAll().Single(n => n.Id == "big").Meta; m.FitDpi(dpi / 2); return m.Width + "x" + m.Height; };
        var area = Screen.PrimaryScreen.WorkingArea;
        var shown = form.Size;
        Check("big note: fits the screen", shown.Width <= area.Width && shown.Height <= area.Height, shown.ToString());
        form.Left += 5;
        form.Save();
        Check("big note: moved and saved, still big at the old scale", back() == "1000x700", back());
        Func<NoteMeta, Box> open = m => (Box)typeof(NoteForm).GetMethod("FirstBounds", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { m, dpi });
        var again = open(store.LoadAll().Single(n => n.Id == "big").Meta);
        Check("big note: started again at this scale, still fits", again.X >= area.Left && again.Y >= area.Top && again.X + again.Width <= area.Right && again.Y + again.Height <= area.Bottom, again.X + "," + again.Y + " " + again.Width + "x" + again.Height);
        var small = new NoteMeta { X = 50, Y = 50, Width = 150, Height = 120, Dpi = dpi / 2 };
        open(small);
        small.X = area.Right - 100; // 화면 끝에 걸쳐 둔 작은 메모
        var edge = open(small);
        Check("small note: left at the edge, stays there", edge.X == area.Right - 100 && edge.Width == 300 && edge.Height == 240, edge.X + " " + edge.Width + "x" + edge.Height);
        form.BringUp();
        Pump(100);
        form.Save();
        Check("big note: brought up, same size", form.Size == shown && back() == "1000x700", form.Size + " " + back());
        form.Size = new System.Drawing.Size(600, 400);
        form.Size = shown; // 바꿨다가 처음 크기로 되돌려도 지금 크기를 적는다
        form.Save();
        Check("big note: resized by hand, the new size is kept", back() == shown.Width / 2 + "x" + shown.Height / 2, back());
    }

    // ── 제목과 글자 확대율 ──

    static System.Drawing.Bitmap Header(NoteForm form)
    {
        var header = Field<Control>(form, "header");
        var shot = new System.Drawing.Bitmap(header.Width, header.Height);
        header.DrawToBitmap(shot, new System.Drawing.Rectangle(0, 0, shot.Width, shot.Height));
        return shot;
    }

    static bool Same(System.Drawing.Bitmap a, System.Drawing.Bitmap b)
    {
        for (var x = 0; x < a.Width; x++) for (var y = 0; y < a.Height; y++) if (a.GetPixel(x, y) != b.GetPixel(x, y)) return false;
        return true;
    }

    [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    static void Titles(TrayApp app, NoteStore store, string dir)
    {
        app.NewNote();
        Pump(100);
        var form = Forms(app).Last();
        var box = Field<NoteEditor>(form, "box");
        Func<string> heading = () => Field<string>(form, "heading");
        Func<string> saved = () => string.Concat(Directory.GetFiles(Path.Combine(dir, "notes")).Select(f => File.ReadAllText(f)));
        Check("empty note: new-note title", heading() == "새 메모" && form.Text == "새 메모", heading());
        box.Text = "# **장보기** 목록\n우유";
        Pump(50);
        Check("first line without marks", heading() == "장보기 목록" && form.Text == "장보기 목록", heading());

        // 위쪽 바를 두 번 누르면 묻는 창이 뜬다
        Func<string, DialogResult, string> ask = (type, result) =>
        {
            string shown = null;
            var wait = new System.Windows.Forms.Timer { Interval = 100 };
            wait.Tick += (s, e) =>
            {
                var prompt = Application.OpenForms.OfType<PromptForm>().FirstOrDefault();
                if (prompt == null) return;
                wait.Stop();
                shown = prompt.Value;
                prompt.Value = type;
                prompt.DialogResult = result;
            };
            wait.Start();
            SendMessage(form.Handle, 0xA3, (IntPtr)2, IntPtr.Zero);
            Pump(900);
            wait.Dispose();
            return shown;
        };
        Check("double click asks for a title", ask("  내\t제목 ", DialogResult.OK) == "" && heading() == "내 제목" && form.Text == "내 제목", heading());
        Check("cancel changes nothing", ask("딴것", DialogResult.Cancel) == "내 제목" && heading() == "내 제목", heading());
        box.AppendText("\n더");
        form.Save();
        Check("own title stays while typing, and is saved", heading() == "내 제목" && store.LoadAll().Single(n => n.Id == form.Note.Id).Title == "내 제목", heading());
        ask("", DialogResult.OK);
        Check("emptied: back to the first line", heading() == "장보기 목록", heading());
        // & 도 한 글자로 재고 그린다. 폭을 모자라게 재면 자리가 남아도 … 으로 잘린다
        Func<string, int> end = title =>
        {
            ask(title, DialogResult.OK);
            var shot = Header(form);
            for (var x = Field<Control>(form, "pin").Left - 1; x > 0; x--)
                for (var y = 3; y < shot.Height - 3; y++) if (shot.GetPixel(x, y) != shot.GetPixel(2, 3)) return x;
            return 0;
        };
        int without = end("RD 정리"), with = end("R&D 정리");
        Check("& in the title is not cut", with - without >= 5, without + " -> " + with);
        ask("숨길제목", DialogResult.OK);

        // 글자 확대율: 휠로 바꾸면 위쪽 바가 바로 바뀌고, 투명도는 위쪽 바에 나오지 않는다
        var normal = form.Note.Meta.FontSize;
        var before = Header(form);
        typeof(NoteForm).GetMethod("StepFont", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, new object[] { 1 });
        Check("bigger letters: the bar changes at once", !Same(before, Header(form)) && NoteMeta.Zoom(form.Note.Meta.FontSize, app.NormalFont) == 108, NoteMeta.Zoom(form.Note.Meta.FontSize, app.NormalFont) + "%");
        typeof(NoteForm).GetMethod("StepFont", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(form, new object[] { -1 });
        Check("back to 100%", form.Note.Meta.FontSize == normal && Same(before, Header(form)));
        form.Note.Meta.Opacity = 0.6;
        form.ApplyLook();
        Check("opacity is not in the bar", Same(before, Header(form)));
        form.Note.Meta.Opacity = 1;
        form.ApplyLook();

        // 잠그기: 위쪽 바, 창 이름, 목록, 파일 어디에도 제목이 없다
        form.Save();
        var keys = app.Vault.Create("시험용 암호", LockMode.Selected);
        app.Vault.Lock(form.Note, keys);
        form.ShowContent();
        Check("locked and open: bar shows it, window name does not", heading() == "숨길제목" && form.Text == "잠긴 메모", heading() + " / " + form.Text);
        // 제목을 바꾸는 창을 띄워 둔 채 잠긴다
        var closed = false;
        var auto = new System.Windows.Forms.Timer { Interval = 300 };
        auto.Tick += (s, e) => { if (!Application.OpenForms.OfType<PromptForm>().Any()) return; auto.Stop(); app.LockNow(); closed = true; };
        auto.Start();
        SendMessage(form.Handle, 0xA3, (IntPtr)2, IntPtr.Zero);
        Pump(1500);
        Check("locking closes the title window", closed && !Application.OpenForms.OfType<PromptForm>().Any());
        Check("locked: title is nowhere", form.Note.Sealed && form.Note.Title == null && heading() == "잠긴 메모" && form.Text == "잠긴 메모" && NoteList.Title(form.Note, app.Reveal) == "잠긴 메모" && !saved().Contains("숨길제목") && !saved().Contains("장보기"), heading() + " / " + form.Text);
        SendMessage(form.Handle, 0xA3, (IntPtr)2, IntPtr.Zero);
        Pump(300);
        Check("locked: double click does not ask", !Application.OpenForms.OfType<PromptForm>().Any());
        app.Vault.Open(form.Note, keys);
        form.ShowContent();
        Check("opened again: title is back", heading() == "숨길제목" && box.Text.StartsWith("# **장보기**"), heading());
    }

    [STAThread]
    static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false); // 앱(Program.cs)과 같게. 빠지면 글의 폭을 다르게 잰다
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        // 윈폼의 오류 창이 떠서 멈추지 않게 적고 끝낸다
        Application.ThreadException += (s, e) => { Console.WriteLine("FAIL exception " + e.Exception); Environment.Exit(failed + 1); };
        // 인자 lock 은 잠그기만, list 는 목록 메뉴만, keys 는 다시 잠그기 알림과 단축키만, shut 은 쪽핀 잠금만, settings 는 트레이 메뉴와 설정만, pin 은 모두 고정만, fault 는 쓰는 중인 파일과 저장 실패만, small 은 노트 목록의 크기만, box 는 체크 칸과 Shift+휠만, space 는 친 글과 붙인 글의 간격만, top 은 고정한 메모가 다른 프로그램 창 위에 남는지만, rest 는 나머지만. 없으면 모두
        var part = args.FirstOrDefault();
        if (part == "shots") { Shots(args[1]); Console.WriteLine("failed " + failed); return failed; } // 그림만: shots <폴더>
        if (part == "typist") { Typist(args[1]); return 0; }
        if (part == "desk") { Desk(); return 0; }
        if (part == "rival") { Application.Run(new RivalForm()); return 0; }
        Watch(Thread.CurrentThread, part);
        // 시험이 던진 오류도 윈도우의 오류 창으로 가면 멈춘 것처럼 보인다
        AppDomain.CurrentDomain.UnhandledException += (s, e) => { Console.WriteLine("FAIL exception " + e.ExceptionObject + Order()); Screenshot(part + "-exception"); Environment.Exit(failed + 1); };
        if (part == null || part == "lock") Locks();
        if (part == null || part == "shut") Shuts();
        if (part == null || part == "settings") Settles();
        if (part == null || part == "pin") Pins();
        if (part == null || part == "list" || part == "keys") Lists(part != "keys", part != "list");
        if (part == null || part == "fault") Faults();
        if (part == null || part == "small") Small(args.Skip(1).FirstOrDefault());
        if (part == null || part == "box") Boxes(args.Skip(1).FirstOrDefault());
        if (part == null || part == "space") Spaces(args.Skip(1).FirstOrDefault());
        if (part == null || part == "top") Tops();
        if (part != null && part != "rest") { Console.WriteLine("failed " + failed); return failed; }
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-window-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        var plain = Path.Combine(dir, "notes", "a.md");
        File.WriteAllText(plain, "글");
        File.WriteAllText(Path.Combine(dir, "notes", "a.json"), "{\"Color\":1,\"X\":"); // 쓰다가 잘린 모양 파일
        File.SetAttributes(plain, FileAttributes.ReadOnly);
        int dpi;
        using (var g = System.Drawing.Graphics.FromHwnd(IntPtr.Zero)) dpi = (int)g.DpiX;
        File.WriteAllText(Path.Combine(dir, "notes", "big.md"), "큰 메모");
        File.WriteAllText(Path.Combine(dir, "notes", "big.json"), "{\"X\":10,\"Y\":10,\"Width\":1000,\"Height\":700,\"Dpi\":" + dpi / 2 + "}");

        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(500);
            Big(store, Forms(app).Single(f => f.Note.Id == "big"), dpi);
            var form = Forms(app).Single(f => f.Note.Id == "a");
            Check("starts with a cut .json", form.Note.Text == "글");
            var box = Field<NoteEditor>(form, "box");
            box.AppendText(" 더");
            Check("read-only file: not saved, and the note knows", !form.Save() && form.Note.Unwritable && File.ReadAllText(plain) == "글");
            File.SetAttributes(plain, FileAttributes.Normal);
            Check("writable again: saved", form.Save() && !form.Note.Unwritable && File.ReadAllText(plain) == "글 더");
            Check("cut .json kept aside", File.Exists(Path.Combine(dir, "notes", "a.json.broken1")));

            Arrows(form);
            Titles(app, store, dir);

            var gone = Enumerable.Range(0, 30).Select(i => MakeAndDelete(app)).ToList();
            for (var i = 0; i < 3; i++) { Pump(50); GC.Collect(); GC.WaitForPendingFinalizers(); }
            var left = gone.Count(g => g.IsAlive);
            Check("deleted notes are let go", left <= 2, left + " of 30 left"); // 마지막 한두 개는 윈폼이 잠깐 들고 있을 수 있다
        }
        Directory.Delete(dir, true);
        Console.WriteLine("failed " + failed);
        return failed;
    }
}
