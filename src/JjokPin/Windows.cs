using System;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    /// <summary>전역 단축키를 받는 보이지 않는 창. 번호는 pressed 의 순서.</summary>
    sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        const int WmHotkey = 0x0312, First = 1, ModNoRepeat = 0x4000;
        readonly Action[] pressed;

        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr hWnd, int id, int modifiers, int key);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr hWnd, int id);

        public HotkeyWindow(params Action[] pressed)
        {
            this.pressed = pressed;
            CreateHandle(new CreateParams());
        }

        public bool Register(int index, HotkeyCombo combo) => RegisterHotKey(Handle, First + index, combo.Modifiers | ModNoRepeat, combo.Key);

        public void Unregister() { for (var i = 0; i < pressed.Length; i++) UnregisterHotKey(Handle, First + i); }

        /// <summary>다른 프로그램이나 윈도우가 쓰고 있지 않은 조합인지 잠깐 등록해 본다.</summary>
        public bool Free(HotkeyCombo combo)
        {
            var id = First + pressed.Length;
            return RegisterHotKey(Handle, id, combo.Modifiers | ModNoRepeat, combo.Key) && UnregisterHotKey(Handle, id);
        }

        protected override void WndProc(ref Message m)
        {
            var index = m.Msg == WmHotkey ? (int)m.WParam - First : -1;
            if (index >= 0 && index < pressed.Length) pressed[index]();
            base.WndProc(ref m);
        }

        public void Dispose()
        {
            Unregister();
            DestroyHandle();
        }
    }

    /// <summary>시작프로그램 폴더의 바로가기 하나. 쪽핀이 exe 폴더 밖에 만드는 유일한 파일이다.</summary>
    static class StartupShortcut
    {
        static string LinkPath => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "JjokPin.lnk");

        public static bool Exists() => File.Exists(LinkPath);

        public static void Set(bool on)
        {
            if (!on) { File.Delete(LinkPath); return; }
            var shellType = Type.GetTypeFromProgID("WScript.Shell", true);
            var shell = Activator.CreateInstance(shellType);
            var link = shellType.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { LinkPath });
            var linkType = link.GetType();
            linkType.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Application.ExecutablePath });
            linkType.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Path.GetDirectoryName(Application.ExecutablePath) });
            linkType.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }
    }
}
