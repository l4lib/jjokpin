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

static class WindowCheck
{
    [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, int flags, IntPtr extra);

    static int failed;
    static void Check(string name, bool ok, string more = "") { if (!ok) failed++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name + " " + more); }
    static void Pump(int ms) { for (var w = Stopwatch.StartNew(); w.ElapsedMilliseconds < ms; Thread.Sleep(5)) Application.DoEvents(); }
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
        app.Delete(form);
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

    [STAThread]
    static int Main()
    {
        Application.EnableVisualStyles();
        var dir = Path.Combine(Path.GetTempPath(), "jjokpin-window-" + Guid.NewGuid().ToString("N"));
        var store = new NoteStore(dir);
        store.EnsureWritable();
        var plain = Path.Combine(dir, "notes", "a.md");
        File.WriteAllText(plain, "글");
        File.WriteAllText(Path.Combine(dir, "notes", "a.json"), "{\"Color\":1,\"X\":"); // 쓰다가 잘린 모양 파일
        File.SetAttributes(plain, FileAttributes.ReadOnly);

        using (var signal = new EventWaitHandle(false, EventResetMode.AutoReset))
        using (var app = new TrayApp(store, signal))
        {
            Pump(500);
            var form = Forms(app).Single();
            Check("starts with a cut .json", form.Note.Text == "글");
            var box = Field<NoteEditor>(form, "box");
            box.AppendText(" 더");
            Check("read-only file: not saved, and the note knows", !form.Save() && form.Note.Unwritable && File.ReadAllText(plain) == "글");
            File.SetAttributes(plain, FileAttributes.Normal);
            Check("writable again: saved", form.Save() && !form.Note.Unwritable && File.ReadAllText(plain) == "글 더");
            Check("cut .json kept aside", File.Exists(Path.Combine(dir, "notes", "a.json.broken1")));

            Arrows(form);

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
