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

/// <summary>
/// 실제 메뉴를 마우스로 눌러 잠근 뒤, 글을 칠 수 있는 창이 하나도 보이지 않는지 본다. 글과 암호는 모두 지어낸 것이다.
/// 윈폼이 아는 상태(Visible)가 아니라 윈도우가 아는 상태를 본다. 둘이 달라서 잠긴 메모에 빈 글 상자가 떴던 적이 있다.
/// </summary>
static partial class WindowCheck
{
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hWnd);
    [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int how);
    [DllImport("user32.dll")] static extern bool EnableWindow(IntPtr hWnd, bool on);
    [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(Point at);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, string lParam);
    [DllImport("user32.dll")] static extern void mouse_event(int flags, int x, int y, int data, IntPtr extra);

    const string Password = "abcd12345";

    static void Click(Point at, bool right = false)
    {
        GetWindowThreadProcessId(WindowFromPoint(at), out var process);
        if (process != System.Diagnostics.Process.GetCurrentProcess().Id) { Check("the place to click is ours", false, at.ToString()); return; }
        Cursor.Position = at;
        Pump(120);
        mouse_event(right ? 8 : 2, 0, 0, 0, IntPtr.Zero);
        Pump(30);
        mouse_event(right ? 16 : 4, 0, 0, 0, IntPtr.Zero);
        Pump(250);
    }

    static Point Middle(Control c) => c.PointToScreen(new Point(c.Width / 2, c.Height / 2));

    static void Type(string text) { foreach (var c in text) { keybd_event((byte)char.ToUpperInvariant(c), 0, 0, IntPtr.Zero); keybd_event((byte)char.ToUpperInvariant(c), 0, 2, IntPtr.Zero); Pump(15); } }

    // 암호나 제목을 묻는 창이 뜨면 대신 답한다. 그 창은 닫힐 때까지 Pump 안에서 돌아오지 않는다
    static int stucks;
    static int Asked(Action<PromptForm> answer, Action act)
    {
        var count = 0;
        var stuck = 0;
        var busy = false;
        using (var wait = new System.Windows.Forms.Timer { Interval = 80 })
        {
            wait.Tick += (s, e) =>
            {
                var prompt = Application.OpenForms.OfType<PromptForm>().FirstOrDefault();
                if (busy || prompt == null || !prompt.Visible) return;
                busy = true;
                count++;
                Pump(150);
                answer(prompt);
                Pump(100);
                // 답이 창에 닿지 않으면 끝없이 되풀이된다. 세 번째에는 적고, 화면을 찍고, 닫는다
                if (prompt.Visible && ++stuck == 3)
                {
                    Check("the answer reached the window", false, "'" + prompt.Text + "', says '" + Field<Label>(prompt, "error").Text + "'");
                    Screenshot("stuck-" + ++stucks);
                    prompt.DialogResult = DialogResult.Cancel;
                    stuck = 0;
                }
                busy = false;
            };
            wait.Start();
            act();
            Pump(900); // 입력이 멈춘 뒤 0.25초에 다시 꾸미는 것까지 지나간다
        }
        return count;
    }

    // 화면 전체. out 폴더가 있을 때만(러너)
    static void Screenshot(string name)
    {
        if (!Directory.Exists("out")) return;
        var area = Screen.PrimaryScreen.Bounds;
        using (var shot = new Bitmap(area.Width, area.Height))
        {
            using (var g = Graphics.FromImage(shot)) g.CopyFromScreen(area.Location, Point.Empty, area.Size);
            shot.Save(Path.Combine("out", name + ".png"));
        }
    }

    static void Enter(PromptForm prompt) { Type(Password); Key(Keys.Enter); }
    static void First(PromptForm prompt) { Type(Password); Key(Keys.Tab); Type(Password); Key(Keys.Tab); Key(Keys.Space); Key(Keys.Enter); }
    static void Cancel(PromptForm prompt) => Key(Keys.Escape);

    static void Menu(NoteForm form, string name, string sub = null)
    {
        Click(Middle(Field<Control>(form, "more")));
        ToolStrip menu = Field<ContextMenuStrip>(form, "menu");
        if (!menu.Visible) { Check("the note menu opened", false, form.Text); return; }
        foreach (var text in new[] { name, sub }.Where(t => t != null))
        {
            var item = menu.Items.Cast<ToolStripItem>().Single(i => i.Available && i.Text.StartsWith(text));
            var at = item.Bounds;
            Click(menu.PointToScreen(new Point(at.X + at.Width / 3, at.Y + at.Height / 2)));
            menu = (item as ToolStripMenuItem)?.DropDown;
        }
    }

    static void Shut(string name, NoteForm form)
    {
        Pump(500);
        var box = Field<NoteEditor>(form, "box");
        var locked = Field<Control>(form, "locked");
        var at = Middle(locked);
        var top = WindowFromPoint(at);
        var ok = form.Note.Sealed && !IsWindowVisible(box.Handle) && IsWindowVisible(locked.Handle) && top == locked.Handle && box.TextLength == 0;
        // 눌러 보면 암호를 묻고, 그만둔 뒤 글자를 쳐도 들어갈 곳이 없다
        var asked = Asked(Cancel, () => Click(at));
        Type("lost");
        Pump(400);
        Check(name, ok && asked == 1 && box.TextLength == 0 && !IsWindowVisible(box.Handle),
            "sealed " + form.Note.Sealed + ", box shown " + IsWindowVisible(box.Handle) + ", asked " + asked + ", typed in " + box.TextLength);
    }

    static object Call(object of, string name, params object[] args) => of.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance).Invoke(of, args);

    static void Locks()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-lock-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 3; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "# note **" + i + "**\r\nsecond *line*");
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"X\":" + (20 + i * 330) + ",\"Y\":20,\"Width\":300,\"Height\":260}");
        }
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(600);
            var forms = Forms(app).OrderBy(f => f.Note.Id).ToList();
            var form = forms[0];
            var box = Field<NoteEditor>(form, "box");
            var settings = Field<Settings>(app, "settings");
            Action<NoteForm> open = f => { Asked(Enter, () => Click(Middle(Field<Control>(f, "locked")))); };
            Action lockIt = () => Menu(form, app.Vault.Mode == LockMode.All ? "모든 메모 다시 잠그기" : "이 메모 다시 잠그기");

            // 고른 메모만
            Click(Middle(box));
            Asked(First, () => Menu(form, "이 메모 잠그기"));
            Shut("menu, first password: locked", form);
            Click(Middle(Field<Control>(forms[1], "box")));
            Asked(Enter, () => Menu(forms[1], "이 메모 잠그기"));
            Asked(Enter, () => Menu(forms[2], "이 메모 잠그기"));
            Shut("menu, two in a row: second", forms[1]);
            Shut("menu, two in a row: third", forms[2]);
            Shut("menu, two in a row: first is still locked", form);

            Menu(form, "글자 크게");
            Shut("locked, bigger letters", form);
            Menu(form, "색", "분홍");
            Shut("locked, other colour", form);
            foreach (var dark in new[] { true, false })
            {
                Theme.Dark = dark;
                foreach (var f in forms) f.ApplyLook();
                Shut("locked, theme " + (dark ? "dark" : "light"), form);
            }
            form.HideNote();
            Pump(400);
            form.BringUp();
            Shut("locked, hidden and shown again", form);
            Asked(p => { Type("nick"); Key(Keys.Enter); }, () => Menu(form, "별명"));
            Shut("locked, nickname given", form);

            open(form);
            Check("opened: text is back and the box shows", !form.Note.Sealed && box.Text == "# note **0**\nsecond *line*" && IsWindowVisible(box.Handle) && box.Enabled, box.Text);
            Click(Middle(box));
            Key(Keys.End);
            Type("more");
            lockIt();
            Shut("lock now, right after typing", form);
            open(form);
            Check("what was typed before locking is kept", box.Text.Contains("more"), box.Text);
            Asked(p => { Type("title"); Key(Keys.Enter); }, () => Menu(form, "제목 바꾸기"));
            lockIt();
            Shut("lock now, right after the title window", form);
            open(form);
            Click(Middle(box));
            Type("x");
            app.LockNow();
            Shut("lock now from the tray, right after typing", form);
            open(form);
            Click(Middle(box));
            Type("y");
            settings.AutoLockMinutes = 0;
            Call(app, "LockIdle");
            settings.AutoLockMinutes = 600;
            Shut("locked by itself, right after typing", form);
            open(form);
            form.HideNote();
            form.BringUp();
            Shut("hidden while open, shown again", form);

            // 방식 바꾸기: 전체로, 다시 고른 메모만으로
            open(form);
            Asked(Enter, () => form.BeginInvoke((Action)(() => Call(app, "SetMode", form, LockMode.All))));
            Check("all: every note is open", forms.All(f => !f.Note.Sealed && IsWindowVisible(Field<Control>(f, "box").Handle)));
            Click(Middle(box));
            Type("z");
            lockIt();
            foreach (var f in forms) Shut("all, lock now: " + f.Note.Id, f);
            Menu(forms[1], "글자 크게");
            Shut("all, locked, bigger letters", forms[1]);
            open(form);
            Check("all: one password opens every note", forms.All(f => !f.Note.Sealed && IsWindowVisible(Field<Control>(f, "box").Handle)));
            app.LockNow();
            foreach (var f in forms) Shut("all, lock now from the tray: " + f.Note.Id, f);

            // 글 상자가 어떻게든 다시 보여도 글이 들어가지 않는다
            ShowWindow(box.Handle, 5);
            EnableWindow(box.Handle, true);
            foreach (var c in "lost") SendMessage(box.Handle, 0x102, (IntPtr)c, IntPtr.Zero); // WM_CHAR
            SendMessage(box.Handle, 0xC2, IntPtr.Zero, "lost"); // EM_REPLACESEL
            box.SelectedText = "lost";
            box.PastePlain();
            Pump(300);
            Check("box forced up: takes no text", box.TextLength == 0, box.TextLength + "");
            // 막지 못한 길(다른 프로그램이 글을 통째로 넣기)로 들어오면 알리고, 자물쇠를 다시 보인다
            var told = 0;
            using (var watch = new System.Windows.Forms.Timer { Interval = 100 })
            {
                watch.Tick += (s, e) => { var note = FindWindow("#32770", "쪽핀"); if (note == IntPtr.Zero) return; told++; SendMessage(note, 0x10, IntPtr.Zero, IntPtr.Zero); };
                watch.Start();
                SendMessage(box.Handle, 0xC, IntPtr.Zero, "lost"); // WM_SETTEXT
                Pump(1200);
            }
            Check("text from outside: told, not dropped silently", told > 0, told + "");
            Shut("text from outside: locked again", form);

            open(form);
            Check("nothing else got in", box.Text.Contains("more") && !box.Text.Contains("lost"), box.Text);
            Check("no typed text in plain files", !Directory.GetFiles(Path.Combine(dir, "notes")).Any(f => File.ReadAllText(f).Contains("second")));
        }
        Directory.Delete(dir, true);
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string type, string name);
}
