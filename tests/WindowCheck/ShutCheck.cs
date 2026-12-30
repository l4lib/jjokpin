using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;
using Microsoft.Win32;

/// <summary>
/// 쪽핀 잠금: 잠긴 동안 메모가 보이는 길이 있는지. 다른 스레드가 1ms 마다 윈도우에 보이는 창을 물어, 암호 창 말고 하나라도 뜨면 적어 둔다.
/// 글과 암호는 모두 지어낸 것이다.
/// </summary>
static partial class WindowCheck
{
    delegate bool EachWindow(IntPtr hWnd, IntPtr data);
    [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, EachWindow each, IntPtr data);
    [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr hWnd, StringBuilder text, int max);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr hWnd, StringBuilder name, int max);

    const string Gate = "쪽핀 풀기";

    static List<string> Visible(uint thread)
    {
        var seen = new List<string>();
        EnumThreadWindows(thread, (h, d) =>
        {
            if (!IsWindowVisible(h)) return true;
            var text = new StringBuilder(200);
            GetWindowText(h, text, 200);
            var kind = new StringBuilder(100);
            if (text.Length == 0 && GetClassName(h, kind, 100) == 0) return true; // 보는 사이에 사라진 창
            seen.Add(text.Length > 0 ? text.ToString() : "(no title) " + kind);
            return true;
        }, IntPtr.Zero);
        return seen;
    }

    static string Open() => string.Join(" | ", Visible(GetCurrentThreadId()));

    /// <summary>act 를 하는 동안과 그 뒤에 암호 창 말고 보인 창.</summary>
    static string Leaks(Action act)
    {
        var ui = GetCurrentThreadId();
        var leaks = new HashSet<string>();
        var stop = false;
        var spy = new Thread(() => { while (!stop) { foreach (var w in Visible(ui)) if (w != Gate) lock (leaks) leaks.Add(w); Thread.Sleep(1); } }) { IsBackground = true };
        spy.Start();
        act();
        Pump(500);
        stop = true;
        while (spy.IsAlive) Pump(10); // 살피는 스레드가 이 스레드의 창에 이름을 묻는 중이면 Join 은 끝나지 않는다
        return string.Join(" | ", leaks);
    }

    /// <summary>항상 위가 아닌 창 가운데 맨 앞에서부터, 우리 메모의 순서. 다른 창이 사이에 있으면 ? 로 적는다.</summary>
    static string Pile(Form[] notes, bool pinned)
    {
        var seen = new List<string>();
        EnumWindows((h, d) =>
        {
            var at = Array.FindIndex(notes, f => f.Handle == h);
            if (IsWindowVisible(h) && ReallyOnTop(h) == pinned && (at >= 0 || !pinned)) seen.Add(at >= 0 ? at.ToString() : "?");
            return true;
        }, IntPtr.Zero);
        return string.Join(" ", seen.Take(seen.FindLastIndex(s => s != "?") + 1));
    }

    static void Shuts()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-shut-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 4; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "secret" + i + "\r\nbody");
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"X\":" + (20 + i * 120) + ",\"Y\":" + (20 + i * 40) + ",\"Width\":300,\"Height\":260,\"Hidden\":" + (i == 3 ? "true" : "false") + "}");
        }
        File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"Hotkey\":\"Ctrl+Alt+N\",\"HotkeyShowAll\":\"Ctrl+Alt+A\",\"HotkeyHideAll\":\"Ctrl+Alt+H\",\"HotkeyPinAll\":\"Ctrl+Alt+P\",\"HotkeyList\":\"Ctrl+Alt+L\",\"HotkeyLock\":\"Ctrl+Alt+K\"}");
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            using (var app = new TrayApp(store, signal))
            {
                Pump(600);
                var forms = Forms(app).OrderBy(f => f.Note.Id).ToArray();
                var settings = Field<Settings>(app, "settings");
                var tray = Field<NotifyIcon>(app, "tray");
                var menu = tray.ContextMenuStrip;
                Func<string> items = () => string.Join(",", menu.Items.Cast<ToolStripItem>().Where(i => i.Available).Select(i => i.Text));
                Action<string> choose = text => menu.Items.Cast<ToolStripItem>().Single(i => i.Text == text).PerformClick();
                Action open = () => Asked(Enter, () => Call(app, "UnlockApp"));
                Action lockApp = () => Call(app, "LockApp");
                Action hotkey = () => Keys2(Keys.ControlKey, Keys.Menu, Keys.K);

                // 처음: 암호를 정한다
                Asked(Cancel, () => choose("쪽핀 잠그기"));
                Check("no password yet, cancelled: not locked", !app.AppLocked && !app.Vault.HasPassword && IsWindowVisible(forms[0].Handle));
                var told = "";
                forms[1].BringUp();
                forms[0].BringUp();
                Pump(200);
                var before = forms.Select(f => f.Bounds).ToArray();
                Asked(p => { told = string.Join(" ", p.Controls.OfType<Label>().Select(l => l.Text)); First(p); }, () => choose("쪽핀 잠그기"));
                Check("first password: says it only covers the screen", told.Contains("화면을 가리는") && told.Contains("전체 잠그기"), told);
                Check("locked: nothing on the screen", app.AppLocked && Open() == "", Open());
                Check("locked: no note was encrypted, the way is ‘chosen notes’", app.Vault.Mode == LockMode.Selected && forms.All(f => !f.Note.Encrypted));
                Check("tray while locked", items() == "쪽핀 · 잠김,쪽핀 풀기…,종료" && tray.Text == "쪽핀 · 잠김", items());
                Check("state is on the disk", new NoteStore(dir).LoadSettings().AppLocked);

                // 잠긴 동안 부르는 길
                foreach (var way in new Dictionary<string, Action>
                {
                    { "hotkey: new note", () => Keys2(Keys.ControlKey, Keys.Menu, Keys.N) },
                    { "hotkey: show all", () => Keys2(Keys.ControlKey, Keys.Menu, Keys.A) },
                    { "hotkey: hide all", () => Keys2(Keys.ControlKey, Keys.Menu, Keys.H) },
                    { "hotkey: pin all", () => Keys2(Keys.ControlKey, Keys.Menu, Keys.P) },
                    { "hotkey: list", () => Keys2(Keys.ControlKey, Keys.Menu, Keys.L) },
                    { "hotkey: lock", hotkey },
                    { "tray double click", () => typeof(NotifyIcon).GetMethod("OnMouseDoubleClick", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(tray, new object[] { new MouseEventArgs(MouseButtons.Left, 2, 0, 0, 0) }) },
                    { "started again", () => signal.Set() },
                    { "tray menu: open", () => choose("쪽핀 풀기…") },
                })
                {
                    var asked = 0;
                    var words = "";
                    var leaks = Leaks(() => asked = Asked(p => { words = string.Join(" ", p.Controls.OfType<Label>().Select(l => l.Text)) + p.Text; Cancel(p); }, way.Value));
                    Check(way.Key + ": only the password window", asked == 1 && leaks == "" && app.AppLocked && forms.Length == Forms(app).Count, "asked " + asked + ", seen: " + leaks);
                    if (way.Key == "tray menu: open") Check("the password window names no note and no number", !words.Contains("secret") && !words.Any(char.IsDigit), words);
                }
                Check("hide all and pin all while locked changed nothing", !forms[0].Note.Meta.Hidden && !forms.Any(f => f.Note.Meta.TopMost));

                var wrong = "";
                var seen = Leaks(() => Asked(p => { Type("nope"); Key(Keys.Enter); wrong = Field<Label>(p, "error").Text; Cancel(p); }, () => Call(app, "UnlockApp")));
                Check("wrong password: said, still locked, nothing shown", wrong.Contains("맞지 않") && app.AppLocked && seen == "", wrong + seen);

                // 화면 배율·해상도가 바뀌었다는 알림, 창을 켜라는 부탁
                seen = Leaks(() =>
                {
                    foreach (var f in forms.Take(3))
                    {
                        PostMessage(f.Handle, 0x7E, (IntPtr)32, (IntPtr)(1080 << 16 | 1920)); // WM_DISPLAYCHANGE
                        PostMessage(f.Handle, 0x1A, IntPtr.Zero, IntPtr.Zero); // WM_SETTINGCHANGE
                        PostMessage(f.Handle, 0x112, (IntPtr)0xF120, IntPtr.Zero); // SC_RESTORE
                        f.Show();
                        f.BringUp();
                    }
                    Asked(Cancel, app.NewNote);
                });
                Check("display changed, or asked to show: nothing", seen == "" && app.AppLocked, seen);

                // 풀기
                open();
                Check("opened: the same notes at the same place, hidden stays hidden", !app.AppLocked && forms.Take(3).All(f => IsWindowVisible(f.Handle)) && !forms[3].Visible && forms.Take(3).Select(f => f.Bounds).SequenceEqual(before.Take(3)), Open());
                Check("opened: the note used last is in front", GetForegroundWindow() == forms[0].Handle && Above(forms[0], forms[1]) && Above(forms[0], forms[2]), Open());
                Check("tray after opening", items().Contains("새 메모") && items().Contains("쪽핀 잠그기") && !items().Contains("풀기"), items());
                Click(Middle(Field<Control>(forms[0], "box")));
                Key(Keys.End);
                Type("abc");
                foreach (var i in new[] { 2, 1, 0 }) { forms[i].BringUp(); forms[i].BringToFront(); }
                Pump(200);
                Check("before: the notes are piled 0 1 2", Pile(forms, false) == "0 1 2", Pile(forms, false));
                hotkey();
                Pump(300);
                Check("locked by the hotkey right after typing", app.AppLocked && Open() == "", Open());
                Check("what was typed is saved", File.ReadAllText(Path.Combine(dir, "notes", "n0.md")).Contains("abc"));
                open();
                Check("opened: every note is before other programs, piled as before", Pile(forms, false) == "0 1 2", Pile(forms, false));
                Type("d");
                Check("opened: the caret is where it was", GetForegroundWindow() == forms[0].Handle && Field<NoteEditor>(forms[0], "box").Text.Contains("abcd"), Field<NoteEditor>(forms[0], "box").Text);

                // 고정한 메모는 고정한 채 앞에, 마지막에 쓴 고정하지 않은 메모에 커서
                Key(Keys.Back);
                foreach (var i in new[] { 2, 1 }) { forms[i].BringUp(); forms[i].SetTopMost(true); }
                forms[0].BringUp();
                Pump(200);
                var pinned = Pile(forms, true);
                lockApp();
                open();
                Check("opened: pinned notes stay pinned and piled as before", pinned == "1 2" && Pile(forms, true) == pinned && Pile(forms, false) == "0" && forms.Take(3).Select(f => f.Note.Meta.TopMost).SequenceEqual(new[] { false, true, true }) && GetForegroundWindow() == forms[0].Handle, pinned + " -> " + Pile(forms, true) + " / " + Pile(forms, false));
                foreach (var i in new[] { 2, 1 }) forms[i].SetTopMost(false);
                forms[0].BringUp();
                Pump(200);

                // 처음 알림이 떠 있을 때 단축키를 또 눌러도 하나만 뜬다
                settings.AppLockTold = false;
                var questions = 0;
                using (var again = new System.Windows.Forms.Timer { Interval = 500 })
                {
                    again.Tick += (s, e) => { again.Stop(); hotkey(); Pump(300); questions = Visible(GetCurrentThreadId()).Count(t => t == "쪽핀"); lockApp(); };
                    again.Start();
                    Call(app, "LockAppByHand");
                }
                Check("the first question is asked once, even if the hotkey is pressed again", questions == 1 && app.AppLocked && Open() == "", "seen " + questions);
                open();
                settings.AppLockTold = true;

                Console.WriteLine("NOTE opened again [front: " + Front() + "]" + Order());

                // 메모별로 잠근 것. 다른 프로그램이 메모를 덮고 있을 수 있으므로 앞으로 꺼내고 누른다
                foreach (var f in new[] { forms[1], forms[2] })
                    Check("a note locked by its menu", Asked(Enter, () => { f.BringUp(); f.BringToFront(); Pump(100); Menu(f, "이 메모 잠그기"); }) == 1 && f.Note.Sealed);
                Asked(Enter, () => { forms[1].BringUp(); forms[1].BringToFront(); Pump(100); var cover = Field<Control>(forms[1], "locked"); if (cover.Visible) Click(Middle(cover)); });
                Check("one of two is open", !forms[1].Note.Sealed && forms[2].Note.Sealed);
                lockApp();
                open();
                Check("locked notes stay locked after opening the app", forms[1].Note.Sealed && forms[2].Note.Sealed && IsWindowVisible(forms[1].Handle));

                // 창이 떠 있을 때 잠근다. 대화창은 안쪽에서 돌고 있으므로 타이머로 잠근다
                Action<string, Action, Func<bool>> during = (name, show, up) =>
                {
                    var was = false;
                    var leak = "not locked";
                    using (var later = new System.Windows.Forms.Timer { Interval = 700 })
                    {
                        later.Tick += (s, e) => { later.Stop(); was = up(); lockApp(); leak = ""; };
                        later.Start();
                        show();
                        Pump(900);
                        if (leak == "") leak = Leaks(() => { });
                    }
                    Check("locked over " + name, was && app.AppLocked && leak == "" && Open() == "", "was up " + was + ", seen: " + leak);
                    open();
                    Check("  opened again, nothing stuck", !app.AppLocked && forms[0].Enabled && Application.OpenForms.Cast<Form>().All(f => f is NoteForm) && forms[0].Note.Text.Length > 0, Open());
                };
                Func<string, bool> box = text => { var h = FindWindow("#32770", "쪽핀"); if (h == IntPtr.Zero) return false; var t = new StringBuilder(500); GetDlgItemText(h, 0xFFFF, t, 500); return t.ToString().Contains(text); };
                during("the list", () => Call(app, "OpenList"), () => Open().Contains("노트 목록"));
                during("a row menu in the list", () => { Call(app, "OpenList"); Pump(200); Key(Keys.Tab); Key(Keys.Apps); }, () => Open().Contains("노트 목록"));
                during("a note menu", () => { forms[0].BringUp(); forms[0].BringToFront(); Pump(100); Click(Middle(Field<Control>(forms[0], "more"))); }, () => Field<ContextMenuStrip>(forms[0], "menu").Visible);
                during("settings", () => Call(app, "OpenSettings", SettingsTab.General), () => Open().Contains("쪽핀 설정"));
                during("the password window over settings", () => forms[0].BeginInvoke((Action)(() => { forms[0].BeginInvoke((Action)(() => Call(app, "ChangePassword", Application.OpenForms.OfType<SettingsForm>().First()))); Call(app, "OpenSettings", SettingsTab.Lock); })), () => Open().Contains("암호 바꾸기"));
                during("a title window", () => app.AskTitle(forms[0]), () => Open().Contains("제목 바꾸기"));
                during("a nickname window", () => app.AskAlias(forms[1]), () => Open().Contains("별명"));
                during("a password window", () => app.UnlockNote(forms[1]), () => Open().Contains("메모 잠금 풀기"));
                during("the delete question", () => forms[0].AskDelete(forms[0], true), () => box("secret0"));
                Check("the note is not deleted", Forms(app).Contains(forms[0]) && File.Exists(Path.Combine(dir, "notes", "n0.md")));
                during("a notice", () => app.AskTitle(forms[1], true), () => Told != null);

                // 저절로 잠글 때: 켜야만 쪽핀까지 잠근다
                Action windows = () => { Call(app, "OnSessionSwitch", null, new SessionSwitchEventArgs(SessionSwitchReason.SessionLock)); Pump(200); };
                windows();
                Check("windows lock, option off: not locked", !app.AppLocked && IsWindowVisible(forms[0].Handle));
                settings.AutoLockApp = true;
                windows();
                Check("windows lock, option on: locked", app.AppLocked && Open() == "", Open());
                open();
                Call(app, "OnPowerMode", null, new PowerModeChangedEventArgs(PowerModes.Suspend));
                Pump(200);
                Check("sleep, option on: locked", app.AppLocked && Open() == "", Open());
                open();
                settings.AutoLockMinutes = 0;
                Call(app, "LockIdle");
                settings.AutoLockMinutes = 600;
                Check("not used for a while, option on: locked", app.AppLocked && Open() == "", Open());
                open();

                // 저장하지 못한 글
                store.BeforeDisk = s => { if (s.Contains("n0")) throw new IOException("disk is full"); };
                Field<NoteEditor>(forms[0], "box").AppendText(" unsaved");
                lockApp();
                Check("cannot save: still covered", app.AppLocked && Open() == "", Open());
                open();
                Check("cannot save: the text is there, and says so", Field<NoteEditor>(forms[0], "box").Text.EndsWith(" unsaved") && Told != null && Told.AccessibleDescription.Contains("disk is full"), Told?.Text);
                Told?.Close();
                store.BeforeDisk = null;
                Check("saved later", forms[0].Save() && File.ReadAllText(Path.Combine(dir, "notes", "n0.md")).EndsWith(" unsaved"));
                lockApp();
            }

            // 잠긴 채 끝났다
            TrayApp next = null;
            var asks = 0;
            var first = Leaks(() => asks = Asked(Cancel, () => next = new TrayApp(new NoteStore(dir), signal)));
            Check("started again while locked: not one note was seen", next.AppLocked && asks == 1 && first == "", "asked " + asks + ", seen: " + first);
            Asked(Enter, () => Call(next, "UnlockApp"));
            Check("then opened: notes are there, before other programs, one is ready to write in", !Pile(Forms(next).ToArray(), false).Contains("?") && Forms(next).Any(f => f.Handle == GetForegroundWindow()) && Forms(next).Count(f => f.Visible) == 3 && Forms(next).All(f => f.Note.Meta.Hidden || IsWindowVisible(f.Handle)), Open());

            // 전체 잠금: 암호 한 번
            Asked(Enter, () => Forms(next)[0].BeginInvoke((Action)(() => Call(next, "SetMode", Forms(next)[0], LockMode.All))));
            Call(next, "LockApp");
            Check("all: locked, every note sealed", Open() == "" && Forms(next).All(f => f.Note.Sealed), Open());
            next.Dispose();
            first = Leaks(() => asks = Asked(Cancel, () => next = new TrayApp(new NoteStore(dir), signal)));
            Check("all, started again: only the password window, once", asks == 1 && first == "", "asked " + asks + ", seen: " + first);
            asks = Asked(Enter, () => Call(next, "UnlockApp"));
            Check("all: one password opens both", asks == 1 && !next.AppLocked && Forms(next).All(f => !f.Note.Sealed) && Forms(next).Count(f => IsWindowVisible(f.Handle)) == 3, "asked " + asks);
            next.Dispose();

            // 확인할 것이 없으면 가둬 두지 않는다. 설정 파일이 깨졌으면 잠긴 쪽으로
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"AppLoc");
            Asked(Cancel, () => next = new TrayApp(new NoteStore(dir), signal));
            Check("broken settings file: starts locked", next.AppLocked && Open() == "", Open());
            next.Dispose();
            foreach (var f in Directory.GetFiles(Path.Combine(dir, "notes"))) File.Delete(f);
            File.Delete(Path.Combine(dir, "lock.key"));
            File.WriteAllText(Path.Combine(dir, "notes", "p.md"), "plain");
            File.WriteAllText(Path.Combine(dir, "settings.json"), "{\"AppLocked\":true}");
            next = new TrayApp(new NoteStore(dir), signal);
            Pump(400);
            Check("no password file to check against: opened, not stuck", !next.AppLocked && Forms(next).Single().Visible);
            next.Dispose();
        }
        Directory.Delete(dir, true);
    }
}
