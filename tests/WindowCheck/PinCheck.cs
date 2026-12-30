using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>모두 위에 고정, 모두 고정 해제. 0~2 는 보이는 메모, 3 은 켤 때부터 숨긴 메모, 1 은 잠근 메모.</summary>
static partial class WindowCheck
{
    struct Edges { public int Left, Top, Right, Bottom; }
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hWnd, out Edges r);
    [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr hWnd, uint how);
    [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hWnd);

    static bool Before(IntPtr a, IntPtr b) { for (var w = GetWindow(a, 2); w != IntPtr.Zero; w = GetWindow(w, 2)) if (w == b) return true; return false; }
    static Point Middle(IntPtr h) { GetWindowRect(h, out var r); return new Point((r.Left + r.Right) / 2, (r.Top + r.Bottom) / 2); }

    // 다른 프로그램 노릇: 글 상자에 들어온 글을 파일에 적는다
    static void Typist(string file)
    {
        var form = new Form { Text = "typist", StartPosition = FormStartPosition.Manual, Location = new Point(600, 420), TopMost = true };
        var box = new TextBox { Dock = DockStyle.Top };
        form.Controls.Add(box);
        box.TextChanged += (s, e) => File.WriteAllText(file, box.Text);
        form.Shown += (s, e) => { form.Activate(); box.Focus(); File.WriteAllText(file, ""); };
        var end = new System.Windows.Forms.Timer { Interval = 20000 };
        end.Tick += (s, e) => form.Close();
        end.Start();
        Application.Run(form);
    }

    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int width, int height, int flags);

    // 윈도우가 하는 일을 적기만 한다: 주인 창이 있는 창의 항상 위를 바꾸면 다른 쪽도 바뀌는지. 앞은 주인, 뒤는 딸린 창
    static void Owners()
    {
        foreach (var flags in new[] { 0x13, 0x213 })
            foreach (var which in new[] { "owner", "owned" })
                foreach (var up in new[] { false, true })
                    using (var owner = new Form { Text = "owner", ShowInTaskbar = false })
                    using (var owned = new Form { Text = "owned", ShowInTaskbar = false })
                    {
                        owner.Show();
                        owned.Show(owner);
                        foreach (var f in new[] { owner, owned }) SetWindowPos(f.Handle, (IntPtr)(up ? -2 : -1), 0, 0, 0, 0, flags);
                        Pump(50);
                        Func<string> state = () => ReallyOnTop(owner.Handle) + "," + ReallyOnTop(owned.Handle);
                        var before = state();
                        SetWindowPos((which == "owner" ? owner : owned).Handle, (IntPtr)(up ? -1 : -2), 0, 0, 0, 0, flags);
                        Pump(50);
                        Console.WriteLine("NOTE flags " + flags.ToString("x") + ", " + which + (up ? " to top" : " no longer on top") + ": " + before + " -> " + state());
                    }
    }

    // 메모에 적힌 고정과 윈도우가 아는 것이 다른 메모
    static string Unlike(NoteForm[] notes) => string.Join(" ", notes.Where(f => f.IsHandleCreated && ReallyOnTop(f.Handle) != f.Note.Meta.TopMost).Select(f => f.Note.Id));

    static void Pins()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-pin-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 4; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"X\":" + (40 + i * 60) + ",\"Y\":" + (40 + i * 40) + ",\"Width\":300,\"Height\":260,\"Hidden\":" + (i == 3 ? "true" : "false") + "}");
        }
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"HotkeyPinAll\":\"Ctrl+Alt+P\"}");
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            using (var app = new TrayApp(store, signal))
            {
                Pump(500);
                var n = Forms(app).OrderBy(f => f.Note.Id).ToArray();
                var item = Field<ToolStripMenuItem>(app, "pinAll");
                Action press = () => { item.PerformClick(); Pump(200); };
                Action hotkey = () => { Keys2(Keys.ControlKey, Keys.Menu, Keys.P); Pump(300); };
                Func<Form, bool> up = OnTop;

                Asked(First, () => app.LockNote(n[1], n[1]));
                Check("ready: one sealed, one never shown", n[1].Note.Sealed && !n[3].IsHandleCreated && !n[3].Visible);
                Check("none pinned: says pin all", item.Text == "모두 위에 고정" && item.Enabled && item.AccessibleName == "모두 위에 고정, Ctrl+Alt+P", item.AccessibleName);
                n[0].SetTopMost(true);
                Check("some pinned: still says pin all", item.Text == "모두 위에 고정", item.Text);

                n[0].BringUp(); n[2].BringUp(); n[1].BringUp();
                var between = Above(n[1], n[2]); // 0 은 고정해서 맨 앞이다
                var handleOfHidden = n[3].IsHandleCreated;
                press();
                Check("all pinned", n.All(f => f.Note.Meta.TopMost) && n.Take(3).All(up) && item.Text == "모두 고정 해제", item.Text);
                Check("hidden stays hidden, sealed stays sealed", !n[3].Visible && n[3].Note.Meta.Hidden && n[3].IsHandleCreated == handleOfHidden && n[1].Note.Sealed);
                Check("the notes keep their order", Above(n[0], n[1]) && Above(n[0], n[2]) && Above(n[1], n[2]) == between);
                Check("the pin button of each note agrees", n.All(f => Field<Control>(f, "pin").AccessibleName == "항상 위 고정 해제"));
                n[3].BringUp();
                Check("the hidden one is pinned when shown", up(n[3]));
                n[3].HideNote();
                Pump(1300);
                Check("it is on the disk", Directory.GetFiles(Path.Combine(dir, "notes"), "*.json").All(f => File.ReadAllText(f).Contains("\"TopMost\":true")));

                // 다른 창에서 글을 쓰는 동안 단축키로
                using (var other = new Form { Text = "other", Left = 700, Top = 400 })
                {
                    var typing = new TextBox();
                    other.Controls.Add(typing);
                    other.Show();
                    other.Activate();
                    typing.Focus();
                    Pump(200);
                    Check("order before the hotkey", Above(n[0], n[1]) && Above(n[0], n[2]) && Above(n[1], n[2]) == between);
                    hotkey();
                    Check("hotkey: all unpinned, also the hidden one", n.All(f => !f.Note.Meta.TopMost && !OnTop(f)) && !n[3].Visible && item.Text == "모두 위에 고정", item.Text);
                    Type("a");
                    Check("the keyboard stayed in the other window", GetForegroundWindow() == other.Handle && typing.Text == "a", "other '" + typing.Text + "', notes " + string.Join(" ", n.Select(f => "'" + Field<NoteEditor>(f, "box").Text + "'")));
                    hotkey();
                    Type("b");
                    Check("pinning: stayed as well", n.All(f => f.Note.Meta.TopMost) && GetForegroundWindow() == other.Handle && typing.Text == "ab", typing.Text);
                    Check("still in order", Above(n[0], n[1]) && Above(n[0], n[2]) && Above(n[1], n[2]) == between);
                }
                // 다른 프로그램에서 글을 쓰는 동안. 친 글자는 그 프로그램에만 들어가고, 숨긴 메모를 비롯한 어느 메모에도 들어가지 않는다
                var written = Path.Combine(dir, "typed.txt");
                using (var typist = Process.Start(new ProcessStartInfo(Application.ExecutablePath, "typist \"" + written + "\"") { UseShellExecute = false }))
                {
                    for (var i = 0; i < 100 && !File.Exists(written); i++) Pump(100);
                    Pump(300);
                    var texts = n.Select(f => Field<NoteEditor>(f, "box").Text).ToArray();
                    Type("a");
                    foreach (var c in "bc") { hotkey(); Type(c + ""); }
                    Pump(300);
                    var got = File.Exists(written) ? File.ReadAllText(written) : "";
                    Check("another program: what is typed after the hotkey stays there", got == "abc" && n.Select(f => Field<NoteEditor>(f, "box").Text).SequenceEqual(texts), "got '" + got + "', notes changed " + n.Count(f => Field<NoteEditor>(f, "box").Text != texts[Array.IndexOf(n, f)]));
                    if (!typist.HasExited) typist.Kill();
                }
                // 노트 목록에서 묻는 상자. 고정한 메모가 화면 가운데를 덮고 있다
                Call(app, "OpenList");
                Pump(200);
                var list = Field<ListForm>(app, "list");
                var bounds = n[0].Bounds;
                n[0].Bounds = new Rectangle(370, 200, 700, 500);
                var asked = 0;
                using (var once = new System.Windows.Forms.Timer { Interval = 500 })
                {
                    once.Tick += (s, e) =>
                    {
                        once.Stop();
                        var box = FindWindow("#32770", "쪽핀");
                        asked++;
                        Check("asked from the list: the box is before the pinned notes", box != IntPtr.Zero && n.Take(3).All(f => Before(box, f.Handle) && OnTop(f)));
                        Check("  and can be clicked", GetAncestor(WindowFromPoint(Middle(box)), 2) == box);
                        hotkey();
                        Check("  still when unpinned", n.All(f => !OnTop(f)) && n.Take(3).All(f => Before(box, f.Handle)));
                        hotkey();
                        Check("  and pinned again", n.Take(3).All(f => OnTop(f) && Before(box, f.Handle)) && GetAncestor(WindowFromPoint(Middle(box)), 2) == box);
                        SendMessage(box, 0x111, (IntPtr)7, IntPtr.Zero); // 아니요. 진짜 윈도우에서는 예/아니요 상자가 Esc 로 닫히지 않는다
                    };
                    once.Start();
                    n[0].AskDelete(list, true);
                }
                Check("answered no: nothing deleted, the list is not pinned", asked == 1 && Forms(app).Count == 4 && !OnTop(list) && FindWindow("#32770", "쪽핀") == IntPtr.Zero);
                n[0].Bounds = bounds;

                // 다른 프로그램 뒤에 있는 목록. 우리 창 목록에 없는 창이어야 한다
                var program = new NativeWindow();
                program.CreateHandle(new CreateParams { Caption = "program", X = 200, Y = 150, Width = 900, Height = 600, Style = 0x10CF0000 });
                SetForegroundWindow(program.Handle);
                Pump(300);
                Check("another program is before the list", Before(program.Handle, list.Handle));
                hotkey();
                Check("unpinned: the list stays behind it", n.All(f => !OnTop(f)) && Before(program.Handle, list.Handle) && n.Take(3).All(f => Before(f.Handle, program.Handle)));
                hotkey();
                Check("pinned: as well", n.Take(3).All(OnTop) && Before(program.Handle, list.Handle));
                program.DestroyHandle();
                list.Close();

                n[2].SetTopMost(false);
                Check("one unpinned by hand: says pin all again", item.Text == "모두 위에 고정");

                // 설정 창이 떠 있을 때
                using (var once = new System.Windows.Forms.Timer { Interval = 400 })
                {
                    once.Tick += (s, e) =>
                    {
                        once.Stop();
                        var form = Application.OpenForms.OfType<SettingsForm>().Single();
                        press();
                        Check("settings open: the notes do not cover it", n.Take(3).All(f => up(f) && Above(form, f)));
                        press();
                        Check("  unpinned: windows agrees", Unlike(n) == "" && ReallyOnTop(form.Handle), Unlike(n));
                        Check("  nor when unpinned", n.Take(3).All(f => !OnTop(f) && Above(form, f)));
                        press();
                        // 브라우저를 열지 못했을 때. 이때는 설정 창이 고정한 메모 뒤로 내려가 있다
                        var place = n[0].Bounds;
                        n[0].Bounds = new Rectangle(370, 200, 700, 500);
                        var told = 0;
                        using (var look = new System.Windows.Forms.Timer { Interval = 500 })
                        {
                            look.Tick += (s2, e2) =>
                            {
                                look.Stop();
                                told++;
                                var box = FindWindow("#32770", "쪽핀");
                                Check("no browser: the box is before the pinned notes", box != IntPtr.Zero && n.Take(3).All(f => up(f) && Before(box, f.Handle)));
                                Check("  windows agrees", Unlike(n) == "", Unlike(n));
                                Check("  and can be clicked", box != IntPtr.Zero && GetAncestor(WindowFromPoint(Middle(box)), 2) == box);
                                Key(Keys.Escape);
                            };
                            look.Start();
                            Call(form.General, "Browse", "no-such-program");
                        }
                        Pump(200);
                        Check("  closed: settings are before the notes again", told == 1 && FindWindow("#32770", "쪽핀") == IntPtr.Zero && OnTop(form) && n.Take(3).All(f => Above(form, f)));
                        Check("  closed: windows agrees", Unlike(n) == "", Unlike(n));
                        n[0].Bounds = place;
                        form.DialogResult = DialogResult.Cancel;
                    };
                    once.Start();
                    Call(app, "OpenSettings", SettingsTab.General);
                }
                app.NewNote();
                Check("a new note is not pinned", !Forms(app).Last().Note.Meta.TopMost && item.Text == "모두 위에 고정");
                app.Delete(Forms(app).Last(), null);
                Check("deleted: all pinned again", item.Text == "모두 고정 해제");
                foreach (var f in n) f.Save();
            }
            using (var app = new TrayApp(new NoteStore(dir), signal))
            {
                Pump(500);
                var item = Field<ToolStripMenuItem>(app, "pinAll");
                Check("started again: still pinned, hidden and sealed", Forms(app).All(f => f.Note.Meta.TopMost) && Forms(app).Count(f => f.Visible && OnTop(f)) == 3 && Forms(app).Count(f => f.Note.Sealed) == 1 && item.Text == "모두 고정 해제");
                foreach (var f in Forms(app).ToArray()) app.Delete(f, null);
                Check("no notes: greyed", !item.Enabled && item.Text == "모두 위에 고정");
                Keys2(Keys.ControlKey, Keys.Menu, Keys.P);
                Pump(200);
                Check("no notes, hotkey: nothing", Forms(app).Count == 0);
                app.NewNote();
                Check("a note again: can be used", item.Enabled);
            }
        }
        Directory.Delete(dir, true);
    }
}
