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

/// <summary>고정한 메모 위로 다른 프로그램의 창이 올라오는 길이 있는지. 한 가지 일을 할 때마다 다른 프로그램의 창을 진짜 마우스로 눌러 앞으로 가져온 뒤, 윈도우가 아는 순서를 본다.</summary>
static partial class WindowCheck
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct DevMode
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        public short SpecVersion, DriverVersion, Size, DriverExtra; public int Fields;
        public int X, Y, Orientation, FixedOutput; public short Color, Duplex, YResolution, TTOption, Collate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Form;
        public short LogPixels; public int BitsPerPel, Width, Height, Flags, Frequency, M1, M2, M3, M4, M5, M6, PanningWidth, PanningHeight;
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(ref DevMode mode, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int ChangeDisplaySettings(IntPtr mode, int flags);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettings(string device, int index, ref DevMode mode);

    // 다른 프로그램 노릇: 화면을 덮는 보통 창. 0x8001 을 받으면 1 전체 화면, 2 전체 화면이면서 항상 위, 3 최대화, 4 항상 위로 뜨는 작은 창을 잠깐 띄우기(시작 화면, 도구 창처럼), 0 보통 창으로. 0x8002 를 받으면 스스로 맨 앞으로 나온다
    sealed class RivalForm : Form
    {
        public RivalForm() { Text = "rival"; StartPosition = FormStartPosition.Manual; Bounds = Usual; BackColor = Color.Black; }
        static readonly Rectangle Usual = new Rectangle(4, 4, 1000, 640);
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x8001)
            {
                var how = (int)m.WParam;
                if (how == 4)
                {
                    var small = new Form { Text = "rival popup", FormBorderStyle = FormBorderStyle.None, StartPosition = FormStartPosition.Manual, Bounds = new Rectangle(300, 300, 200, 100), ShowInTaskbar = false, TopMost = true };
                    small.Show(this);
                    var close = new System.Windows.Forms.Timer { Interval = 400 };
                    close.Tick += (s, e) => { close.Dispose(); small.Close(); };
                    close.Start();
                    return;
                }
                WindowState = how == 3 ? FormWindowState.Maximized : FormWindowState.Normal;
                if (how == 3) return;
                FormBorderStyle = how == 0 ? FormBorderStyle.Sizable : FormBorderStyle.None;
                TopMost = how == 2;
                Bounds = how == 0 ? Usual : Screen.PrimaryScreen.Bounds;
                return;
            }
            if (m.Msg == 0x8002) { BringToFront(); return; }
            base.WndProc(ref m);
        }
    }

    // 항상 위가 아닌데 이 창보다 앞에 보이는 창
    static bool AnyOrdinaryBefore(IntPtr h) { for (var w = GetWindow(h, 3); w != IntPtr.Zero; w = GetWindow(w, 3)) if (IsWindowVisible(w) && !ReallyOnTop(w)) return true; return false; }

    static void Tops()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-top-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        // a 켤 때부터 고정, b 고정하고 반투명, c 고정 안 함, d 고정하고 숨김
        var meta = new Dictionary<string, string> { { "a", "\"TopMost\":true" }, { "b", "\"TopMost\":true,\"Opacity\":0.7" }, { "c", "\"TopMost\":false" }, { "d", "\"TopMost\":true,\"Hidden\":true" } };
        var place = 0;
        foreach (var m in meta)
        {
            File.WriteAllText(Path.Combine(dir, "notes", m.Key + ".md"), "note " + m.Key);
            File.WriteAllText(Path.Combine(dir, "notes", m.Key + ".json"), "{\"X\":" + (240 + 190 * place) + ",\"Y\":" + (80 + 60 * place++) + ",\"Width\":260,\"Height\":220," + m.Value + "}");
        }
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"HotkeyPinAll\":\"Ctrl+Alt+P\"}");
        using (var program = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "rival") { UseShellExecute = false }))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            var rival = IntPtr.Zero;
            for (var i = 0; i < 100 && (rival = FindWindow(null, "rival")) == IntPtr.Zero; i++) Pump(100);
            using (var app = new TrayApp(store, signal))
            {
                Pump(500);
                Func<string, NoteForm> note = id => Forms(app).Single(f => f.Note.Id == id);
                NoteForm a = note("a"), b = note("b"), c = note("c"), d = note("d");

                Action<string> covered = name =>
                {
                    Pump(150);
                    // 우리 창에 가리지 않은 자리를 찾아 누른다
                    var spots = Enumerable.Range(0, 60).Select(i => new Point(30 + i % 10 * 100, 620 - i / 10 * 100)).Where(p => GetAncestor(WindowFromPoint(p), 2) == rival).ToList();
                    if (spots.Count > 0) Cursor.Position = spots[0];
                    Pump(30);
                    mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero);
                    for (var i = 0; i < 20 && GetForegroundWindow() != rival; i++) Pump(50);
                    if (Wine) SendMessage(rival, 0x8002, IntPtr.Zero, IntPtr.Zero); // Wine 은 눌러도 앞으로 올리지 않는다
                    Pump(100);
                    var pinned = Forms(app).Where(f => f.Visible && f.Note.Meta.TopMost).ToList();
                    var under = pinned.Where(f => !Before(f.Handle, rival) || GetAncestor(WindowFromPoint(new Point(f.Left + 60, f.Top + 100)), 2) == rival).Select(f => f.Note.Id);
                    var front = GetForegroundWindow() == rival && !AnyOrdinaryBefore(rival); // 보통 창 가운데 맨 앞
                    var styles = string.Join(" ", pinned.Where(f => !ReallyOnTop(f.Handle)).Select(f => f.Note.Id));
                    var pictures = string.Join(" ", Forms(app).Where(f => Field<GlyphButton>(f, "pin").Active != f.Note.Meta.TopMost).Select(f => f.Note.Id));
                    var free = Forms(app).Where(f => f.Visible && !f.Note.Meta.TopMost && Before(f.Handle, rival)).Select(f => f.Note.Id).ToList();
                    Check(name + ": pinned notes stay above", front && pinned.Count > 0 && !under.Any() && styles == "" && pictures == "", "pinned " + string.Join(" ", pinned.Select(f => f.Note.Id)) + (under.Any() ? ", UNDER " + string.Join(" ", under) : "") + (styles == "" ? "" : ", not topmost for windows " + styles) + (pictures == "" ? "" : ", button differs " + pictures) + (front ? "" : ", the other window did not come forward"));
                    // Wine 은 고정을 하나만 풀 때 항상 위에서 내리지 않는다. 진짜 윈도우에서만 견준다
                    if (!Wine) Check("  and the others go behind", !front || free.Count == 0, string.Join(" ", free));
                };
                Action<Form, string, Action> modal = (by, name, open) =>
                {
                    by.Activate();
                    Pump(150);
                    open();
                    covered(name);
                };
                Func<Action, Action> cancel = open => () => Asked(p => { Pump(200); Cancel(p); }, open);
                Action<Action<SettingsForm>> settings = act =>
                {
                    using (var once = new System.Windows.Forms.Timer { Interval = 400 })
                    {
                        once.Tick += (s, e) =>
                        {
                            var form = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
                            if (form == null) return;
                            once.Stop();
                            try { act(form); } finally { form.DialogResult = DialogResult.Cancel; }
                        };
                        once.Start();
                        Call(app, "OpenSettings", SettingsTab.General);
                    }
                };

                // 앞에서부터: 메모와 다른 창. * 는 윈도우의 항상 위 표시, (*) 는 메모의 숨은 주인 창에 붙은 표시
                Action<string> order = name =>
                {
                    var found = new List<string>();
                    for (var w = GetWindow(rival, 0); w != IntPtr.Zero; w = GetWindow(w, 2))
                    {
                        var f = Forms(app).FirstOrDefault(n => n.Handle == w);
                        if (f == null && w != rival) continue;
                        var owner = GetWindow(w, 4);
                        found.Add((f == null ? "rival" : f.Note.Id) + (ReallyOnTop(w) ? "*" : "") + (owner != IntPtr.Zero && ReallyOnTop(owner) ? "(*)" : ""));
                    }
                    Console.WriteLine("INFO order, " + name + ": " + string.Join(" ", found));
                };

                covered("started with pinned notes");
                a.BringUp(); covered("a pinned note brought up");
                c.BringUp(); covered("a note without a pin was in front");
                foreach (var on in new[] { "on", "off", "on" })
                {
                    c.BringUp();
                    Pump(200);
                    Tap2(Field<GlyphButton>(c, "pin"));
                    Check("the pin button was pressed", c.Note.Meta.TopMost == (on == "on"));
                    covered("pin button " + on);
                }
                c.SetTopMost(false);
                Call(app, "PinAll"); covered("pin all");
                Call(app, "PinAll"); Call(app, "PinAll"); covered("pin all off and on");
                // 다른 프로그램을 쓰다가 단축키로 모두 푼다: 푼 메모는 그 창 뒤로 간다
                order("pinned all again");
                Call(app, "PinAll"); if (!Wine) Pump(200); // Wine 은 창 관리자가 없는 화면에서 잠시 뒤 메모 하나를 제멋대로 앞으로 올린다
                order("all let go while the other window was in use");
                var still = Forms(app).Where(f => f.Visible && (!Before(rival, f.Handle) || ReallyOnTop(f.Handle))).Select(f => f.Note.Id).ToList();
                Check("all let go while another program was in use: the notes go behind it", GetForegroundWindow() == rival && still.Count == 0, string.Join(" ", still));
                Call(app, "PinAll"); covered("pin all after that");
                c.BringUp(); Pump(200); // 고정 단추를 누를 때처럼 메모가 활성이다
                c.SetTopMost(false);
                order("let c go");
                covered("one let go after pin all");
                order("the other window pressed");
                d.BringUp(); covered("a hidden one shown");
                a.HideNote(); Pump(200); a.BringUp(); covered("hidden and shown");
                Call(app, "HideAll"); Pump(200); Call(app, "ShowAll"); covered("all hidden and shown");
                foreach (var o in new[] { 0.9, 1.0, 0.4, 1.0 }) { a.Note.Meta.Opacity = o; a.ApplyLook(); covered("opacity " + o); }
                foreach (var dark in new[] { true, false }) { Call(app, "SetTheme", dark); covered("theme " + (dark ? "dark" : "light")); }
                remaking = true;
                typeof(Control).GetMethod("RecreateHandle", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(a, null);
                remaking = false;
                covered("window made again");
                // 진짜 마우스로 끌고 크기를 바꾼다
                Action<Form, Point, Size> drag = (f, from, by) =>
                {
                    f.Activate(); Pump(100);
                    var was = f.Bounds;
                    var at = f.PointToScreen(from);
                    Cursor.Position = at; Pump(50);
                    // 끄는 동안에는 윈도우가 이 스레드를 붙들고 있으므로 다른 스레드가 마우스를 움직인다
                    var hand = new Thread(() =>
                    {
                        mouse_event(2, 0, 0, 0, IntPtr.Zero); Thread.Sleep(150);
                        for (var i = 1; i <= 6; i++) { Cursor.Position = new Point(at.X + by.Width * i / 6, at.Y + by.Height * i / 6); Thread.Sleep(40); }
                        mouse_event(4, 0, 0, 0, IntPtr.Zero);
                    });
                    hand.Start();
                    while (hand.IsAlive) Pump(50);
                    Pump(200);
                    Console.WriteLine("INFO dragged " + was + " -> " + f.Bounds);
                };
                drag(a, new Point(a.Width / 2, 12), new Size(40, 30)); covered("a pinned note dragged");
                drag(a, new Point(a.Width - 3, a.Height - 3), new Size(40, 30)); covered("a pinned note resized");
                // 고정한 메모와 안 한 메모가 섞였을 때, 안 한 메모를 누르고 쓴 뒤
                var spot = c.PointToScreen(new Point(60, 100));
                c.BringUp(); Cursor.Position = spot; Pump(50); mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); Pump(150);
                covered("a note without a pin was clicked");

                modal(a, "settings closed", () => settings(f => Pump(100)));
                modal(a, "settings: another program was used meanwhile", () => settings(f => covered("settings open")));
                modal(b, "settings, folder opened", () => settings(f => { Call(f.General, "Outside"); Pump(100); covered("settings let another program over"); f.Activate(); Pump(100); }));
                modal(a, "settings, browser missing", () => settings(f =>
                {
                    using (var look = new System.Windows.Forms.Timer { Interval = 400 }) { look.Tick += (s, e) => { look.Stop(); Key(Keys.Escape); }; look.Start(); Call(f.General, "Browse", "no-such-program"); }
                }));
                modal(a, "title asked", cancel(() => app.AskTitle(a)));
                modal(a, "list opened and closed", () => { Call(app, "OpenList"); Pump(200); Field<ListForm>(app, "list").Close(); });
                Call(app, "OpenList");
                Pump(200);
                covered("list open");
                modal(a, "asked before deleting", () => { using (var once = new System.Windows.Forms.Timer { Interval = 400 }) { once.Tick += (s, e) => { once.Stop(); SendMessage(FindWindow("#32770", "쪽핀"), 0x111, (IntPtr)7, IntPtr.Zero); }; once.Start(); a.AskDelete(a, true); } });
                Field<ListForm>(app, "list").Close();
                modal(a, "menu opened and closed", () => { Key(Keys.F10); Pump(200); Key(Keys.Escape); Key(Keys.Escape); });
                modal(a, "colour menu opened and closed", () => { Call(a, "ShowPalette"); Pump(200); Key(Keys.Escape); });
                modal(a, "button tip shown", () => { Cursor.Position = Field<GlyphButton>(a, "more").PointToScreen(new Point(8, 8)); Pump(1200); });
                modal(a, "notice shown", () => { Call(app, "Notice", "알림", "알림 글"); Pump(300); Application.OpenForms.OfType<NoticeForm>().ToList().ForEach(f => f.Close()); });
                modal(a, "new note", app.NewNote);
                app.Delete(Forms(app).Last(), null); covered("deleted a note");

                // 잠그기
                Asked(First, () => app.LockNote(a, a)); covered("a pinned note locked");
                modal(a, "asked for the password and cancelled", cancel(() => app.UnlockNote(a)));
                Asked(p => { Type(Password); Key(Keys.Enter); }, () => app.UnlockNote(a)); covered("the note opened");
                Call(app, "LockApp"); Pump(400);
                Check("app locked", !Forms(app).Any(f => f.Visible));
                Asked(p => { Type(Password); Key(Keys.Enter); }, () => Call(app, "UnlockApp"));
                covered("app locked and opened");

                // 다른 프로그램이 전체 화면이 됐다 돌아온다
                foreach (var how in new[] { 1, 2, 3, 4 })
                {
                    SendMessage(rival, 0x8001, (IntPtr)how, IntPtr.Zero);
                    Pump(700);
                    if (how == 1) covered("another program is full screen");
                    else if (how == 3) covered("another program is maximized");
                    else if (how == 4) covered("another program showed a popup on top");
                    else Console.WriteLine("INFO another program is full screen and topmost: notes above it " + string.Join(" ", Forms(app).Where(f => f.Visible && Before(f.Handle, rival)).Select(f => f.Note.Id)));
                    SendMessage(rival, 0x8001, IntPtr.Zero, IntPtr.Zero);
                    Pump(500);
                    covered((how < 3 ? "back from full screen " : "back to usual ") + how);
                }
                Shell(app, covered, rival);
                foreach (var f in Forms(app)) f.Save();
            }
            using (var app = new TrayApp(new NoteStore(dir), signal))
            {
                Pump(500);
                Check("started again: pins as saved", Unlike(Forms(app).ToArray()) == "" && string.Join(" ", Forms(app).Where(f => f.Note.Meta.TopMost).Select(f => f.Note.Id).OrderBy(i => i)) == "a b d", Unlike(Forms(app).ToArray()));
            }
            if (!program.HasExited) program.Kill();
        }
        Directory.Delete(dir, true);
    }

    // 윈도우의 셸이 창을 옮기는 일들. Wine 에는 없는 것이 많다
    static void Shell(TrayApp app, Action<string> covered, IntPtr rival)
    {
        Action<Keys> win = key => { keybd_event(0x5B, 0, 1, IntPtr.Zero); Pump(30); keybd_event((byte)key, 0, 0, IntPtr.Zero); keybd_event((byte)key, 0, 2, IntPtr.Zero); Pump(30); keybd_event(0x5B, 0, 3, IntPtr.Zero); Pump(1200); };
        Func<string> look = () => "notes on screen " + string.Join(" ", Forms(app).Where(f => IsWindowVisible(f.Handle) && f.WindowState != FormWindowState.Minimized && GetAncestor(WindowFromPoint(new Point(f.Left + 60, f.Top + 100)), 2) == f.Handle).Select(f => f.Note.Id)) + ", minimized " + string.Join(" ", Forms(app).Where(f => f.WindowState == FormWindowState.Minimized).Select(f => f.Note.Id));
        if (Wine) { Console.WriteLine("NOTE Wine: Win+D, Win+M and the restart of the explorer are not checked"); }
        else if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == null) { Console.WriteLine("NOTE only on the runner: Win+D, Win+M, the restart of the explorer, another screen size"); return; }
        else
        {
            // 가상 데스크톱을 하나 만들었다가 닫는다
            keybd_event(0x11, 0, 0, IntPtr.Zero); win(Keys.D); keybd_event(0x11, 0, 2, IntPtr.Zero);
            Console.WriteLine("INFO another virtual desktop: " + look());
            keybd_event(0x11, 0, 0, IntPtr.Zero); win(Keys.F4); keybd_event(0x11, 0, 2, IntPtr.Zero);
            Console.WriteLine("INFO the virtual desktop closed: " + look());
            SwitchTo(rival); Pump(500);
            covered("back from another virtual desktop");
            win(Keys.D); Console.WriteLine("INFO Win+D: " + look());
            win(Keys.D); Console.WriteLine("INFO Win+D again: " + look());
            covered("Win+D twice");
            win(Keys.D);
            SwitchTo(rival);
            Pump(700);
            Console.WriteLine("INFO Win+D, then another program from the taskbar: " + look());
            covered("Win+D, then another program");
            win(Keys.M);
            Console.WriteLine("INFO Win+M: " + look());
            SwitchTo(rival);
            Pump(700);
            Console.WriteLine("INFO Win+M, then another program: " + look());
            Call(app, "ShowAll");
            covered("Win+M, then all shown");
            foreach (var p in Process.GetProcessesByName("explorer")) try { p.Kill(); p.WaitForExit(5000); } catch (Exception e) { Console.WriteLine("INFO explorer " + e.Message); }
            Pump(1500);
            covered("the explorer is gone");
            if (Process.GetProcessesByName("explorer").Length == 0) Process.Start("explorer.exe");
            Pump(5000);
            foreach (var p in Process.GetProcessesByName("explorer")) Console.WriteLine("INFO explorer runs again");
            covered("the explorer started again");
            SwitchTo(rival);
        }
        var mode = new DevMode { Size = (short)Marshal.SizeOf(typeof(DevMode)) };
        EnumDisplaySettings(null, -1, ref mode);
        int width = mode.Width, height = mode.Height;
        mode.Width = 1280; mode.Height = 1024; mode.Fields = 0x80000 | 0x100000;
        if (width == 1280) { mode.Width = 1024; mode.Height = 768; }
        var changed = ChangeDisplaySettings(ref mode, 0);
        Pump(1500);
        Console.WriteLine("INFO screen " + width + "x" + height + " -> " + Screen.PrimaryScreen.Bounds.Width + "x" + Screen.PrimaryScreen.Bounds.Height + ", answer " + changed);
        covered(changed == 0 ? "screen size changed" : "screen size asked to change, refused");
        ChangeDisplaySettings(IntPtr.Zero, 0);
        Pump(1500);
        covered("screen size back");
    }

    [DllImport("user32.dll")] static extern void SwitchToThisWindow(IntPtr hWnd, bool alt);
    static void SwitchTo(IntPtr h) => SwitchToThisWindow(h, true);

    static void Tap2(Control c)
    {
        Cursor.Position = c.PointToScreen(new Point(c.Width / 2, c.Height / 2));
        Pump(50);
        mouse_event(2, 0, 0, 0, IntPtr.Zero); Pump(30);
        mouse_event(4, 0, 0, 0, IntPtr.Zero); Pump(150);
    }
}
