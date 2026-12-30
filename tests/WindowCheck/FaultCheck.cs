using System;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows.Forms;
using JjokPin;
using JjokPin.Core;

/// <summary>다른 프로그램이 잡고 있는 파일, 저장하지 못한 설정, 암호를 확인하는 사이의 잠금, 작은 화면의 노트 목록. 글과 암호는 모두 지어낸 것이다.</summary>
static partial class WindowCheck
{
    static FileStream Hold(string path) => new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);

    static void Faults()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-fault-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 3; i++)
        {
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
            File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".json"), "{\"X\":" + (20 + i * 330) + ",\"Y\":20,\"Width\":300,\"Height\":260}");
        }
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            using (Hold(Path.Combine(dir, "notes", "n1.md")))
                try
                {
                    using (var app = new TrayApp(store, signal))
                    {
                        Pump(500);
                        Check("one file in use: the other notes open, and it says so", Forms(app).Count == 2 && Told?.AccessibleDescription.Contains("n1.md") == true, Forms(app).Count + " " + Told?.AccessibleDescription);
                        Told?.Close();
                    }
                }
                catch (IOException e) { Check("one file in use: the other notes open, and it says so", false, e.GetType().Name); }

            using (var app = new TrayApp(store, signal))
            {
                Pump(500);
                Check("free again: all three, nothing to say", Forms(app).Count == 3 && Told == null && Forms(app)[1].Note.Text == "note1");

                // 잠긴 파일을 다른 프로그램이 쓰는 중
                var note = Forms(app)[0];
                Asked(First, () => app.LockNote(note, note));
                var says = "";
                using (Hold(Path.Combine(dir, "notes", "n0.locked")))
                    Asked(p => { Enter(p); says = Field<Label>(p, "error").Text; Cancel(p); }, () => app.UnlockNote(note));
                Check("locked file in use: does not say it is damaged", note.Note.Sealed && says.Length > 0 && !says.Contains("깨져"), says);
                Asked(Enter, () => app.UnlockNote(note));
                Check("free again: it opens", !note.Note.Sealed && note.Note.Text == "note0");

                // 설정을 저장하지 못했다
                var settings = Field<Settings>(app, "settings");
                using (var once = new System.Windows.Forms.Timer { Interval = 300 })
                {
                    once.Tick += (s, e) =>
                    {
                        var form = Application.OpenForms.OfType<SettingsForm>().FirstOrDefault();
                        if (form == null) return;
                        once.Stop();
                        try
                        {
                            Field<ComboBox>(form.Look, "size").SelectedIndex = 6;
                            store.BeforeDisk = what => { if (what.Contains("settings.json")) throw new IOException("disk is full"); };
                            question = "";
                            var told = Confirm(true, () => Key(Keys.Enter));
                            Check("settings not saved: says why, the window stays", told == 1 && question.Contains("disk is full") && form.Visible && form.DialogResult == DialogResult.None, told + " " + form.DialogResult + " " + question);
                            store.BeforeDisk = null;
                            if (!form.Visible) return;
                            Key(Keys.Enter);
                            Check("saved the next time: closes", form.DialogResult == DialogResult.OK && new NoteStore(dir).LoadSettings().FontSize == 21f);
                        }
                        finally { store.BeforeDisk = null; if (!form.IsDisposed && form.DialogResult == DialogResult.None) form.DialogResult = DialogResult.Cancel; }
                    };
                    once.Start();
                    Call(app, "OpenSettings", SettingsTab.Look);
                }

                // 암호를 확인한 바로 뒤, 창이 다 닫히기 전에 윈도우가 잠긴다: 잠긴 채여야 한다
                Action<PromptForm> late = p =>
                {
                    p.Controls.OfType<RoundButton>().Single(b => b.Text == "확인" || b.Text == "풀기").Click += (s, e) => note.BeginInvoke((Action)(() => Call(app, "LockAway")));
                    Enter(p);
                };
                app.LockNow();
                Asked(late, () => app.UnlockNote(note));
                Check("one note, locked right after the password was checked: stays locked", note.Note.Sealed && Field<NoteEditor>(note, "box").Text == "");
                Asked(Enter, () => app.UnlockNote(note));
                Check("one note: opens again", Field<NoteEditor>(note, "box").Text == "note0");
                app.LockNow();
                settings.AutoLockApp = settings.AppLockTold = true;
                Call(app, "LockApp");
                Asked(late, () => Call(app, "UnlockApp"));
                Check("the app itself, the same: stays locked", app.AppLocked && !Forms(app).Any(f => IsWindowVisible(f.Handle)));
                Asked(Enter, () => Call(app, "UnlockApp"));
                Check("the app opens again", !app.AppLocked && Forms(app).All(f => IsWindowVisible(f.Handle)));
                settings.AutoLockApp = false;
                Asked(Enter, () => note.BeginInvoke((Action)(() => Call(app, "SetMode", note, LockMode.All))));
                app.LockNow();
                Func<bool> shut = () => Forms(app).All(f => f.Note.Sealed) && Field<LockSession>(app, "session").Ring == null;
                Check("all locked", shut());
                Asked(late, () => app.UnlockNote(note));
                Check("locked right after the password was checked: stays locked", shut());
                Asked(p => { app.LockNow(); Enter(p); }, () => app.UnlockNote(note));
                Check("and opens again when the password comes after the lock", !shut() && Forms(app).All(f => !f.Note.Sealed));
            }
        }
        Directory.Delete(dir, true);
        BrokenChange();
        UnreadAndLeftover();
    }

    // 전체 잠금에서 메모 하나는 다른 프로그램이 쓰고, 잠긴 메모 옆에는 저장하다 남은 다른 글이 있다
    static void UnreadAndLeftover()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-unread-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 2; i++) File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
        var vault = new Vault(store);
        vault.Finish(vault.Create(Password, LockMode.All), store.LoadAll());
        File.WriteAllText(Path.Combine(dir, "notes", "n9.md"), "plain nine");
        File.WriteAllText(Path.Combine(dir, "notes", "n0.md.tmp"), "other text");
        var thrown = "";
        ThreadExceptionEventHandler caught = (s, e) => thrown = e.Exception.GetType().Name;
        Application.ThreadException += caught;
        using (Hold(Path.Combine(dir, "notes", "n9.md")))
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            try { Asked(Enter, () => Pump(800)); } catch (IOException e) { thrown = e.GetType().Name; }
            Pump(300);
            var seen = string.Join(",", Forms(app).Select(f => Field<NoteEditor>(f, "box").Text).OrderBy(t => t, StringComparer.Ordinal));
            Check("a file in use and a leftover: the password opens the rest", thrown == "" && seen == "note0,note1,other text", thrown + " " + seen);
        }
        Application.ThreadException -= caught;
        Directory.Delete(dir, true);
    }

    // 전체 잠금에서 암호를 바꾸다 꺼졌고 그 기록의 옛 암호 쪽 반이 깨졌다
    static void BrokenChange()
    {
        const string fresh = "zxcv67890";
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-change-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 3; i++) File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "note" + i);
        var vault = new Vault(store);
        var keys = vault.Create(Password, LockMode.All);
        vault.Finish(keys, store.LoadAll());
        var left = 2;
        store.BeforeDisk = what => { if (what.StartsWith("write ") && what.Contains(".locked") && left-- == 0) throw new IOException("power cut"); };
        try { vault.ChangePassword(keys, fresh, new Note[0], out _); } catch (IOException) { }
        store.BeforeDisk = null;
        var file = Path.Combine(dir, "lock.next");
        var data = File.ReadAllBytes(file);
        data[data.Length / 2 + 60] ^= 1;
        File.WriteAllBytes(file, data);
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        {
            using (var app = new TrayApp(store, signal))
            {
                question = "";
                var told = Confirm(true, () => Asked(Enter, () => Pump(500)));
                Check("broken change record: opens with the old password, says two notes are left", told == 1 && question.Contains("2개") && question.Contains("다른 암호") && Forms(app).Count(f => f.Note.Sealed) == 2, told + " " + question);
                var note = Forms(app).First(f => f.Note.Sealed);
                Asked(p => { Type(fresh); Key(Keys.Enter); }, () => app.UnlockNote(note));
                Check("the new password finishes the change", !note.Note.Sealed && !File.Exists(file));
                app.NewNote();
                Field<NoteEditor>(Forms(app).Last(), "box").Text = "made after";
                Forms(app).Last().Save();
            }
            var again = new NoteStore(dir);
            var lockAgain = new Vault(again);
            var ring = lockAgain.Unlock(fresh);
            var notes = again.LoadAll();
            Check("every note, the one made after too, opens with the new password only", ring != null && notes.Count == 4 && notes.All(n => lockAgain.Open(n, ring) == OpenResult.Ok) && notes.Any(n => n.Text == "made after") && lockAgain.Unlock(Password) == null, notes.Count + "");
        }
        Directory.Delete(dir, true);
    }

    /// <summary>작은 화면이나 큰 배율에서도 노트 목록에 한 줄은 보이고 검색 칸에 글을 칠 수 있다.</summary>
    static void Small(string to)
    {
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-small-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        for (var i = 0; i < 3; i++) File.WriteAllText(Path.Combine(dir, "notes", "n" + i + ".md"), "장보기 " + i + "\n우유, 사과");
        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(300);
            Call(app, "OpenList");
            Pump(400);
            var form = Field<ListForm>(app, "list");
            var rows = Field<ListBox>(form, "list");
            var search = Field<TextBox>(form, "search");
            var hidden = Field<CheckBox>(form, "hidden");
            var where = form.ClientSize.Width + "x" + form.ClientSize.Height + " at " + (int)(Menus.Scale * 100) + "%: ";
            Check(where + "a whole row is seen", rows.ClientSize.Height >= Menus.S(68), "list " + rows.Height + ", row " + Menus.S(68));
            Check(where + "the search box can be typed in", search.Width >= Menus.S(60), "search " + search.Width);
            Check(where + "nothing covers another", search.Right <= (hidden.Visible ? hidden.Left : form.ClientSize.Width) && search.Bottom <= rows.Top && rows.Bottom <= form.Controls.OfType<RoundButton>().Min(b => b.Top),
                search.Bounds + " " + (hidden.Visible ? hidden.Bounds.ToString() : "-") + " " + rows.Bounds);
            search.Text = "장보기 2";
            Pump(100);
            Check(where + "search works", rows.Items.Count == 1);
            search.Text = "";
            Pump(200);
            if (to != null) Shot(form, Path.Combine(to, "list-" + form.ClientSize.Width + "x" + form.ClientSize.Height + "-" + (int)(Menus.Scale * 100) + ".png"));
        }
        Directory.Delete(dir, true);
    }
}
