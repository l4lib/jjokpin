using System;
using System.Drawing;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JjokPin
{
    /// <summary>메모 글 상자: 첫 줄은 굵고 크게, 스크롤 막대는 필요할 때만. 붙여넣기는 글자만.</summary>
    sealed class NoteEditor : RichTextBox
    {
        Font bodyFont, titleFont;
        bool composing, styling;
        int lines = -1, linePixels;
        Color styledColor;

        [StructLayout(LayoutKind.Sequential)]
        struct ParaFormat2
        {
            public int cbSize;
            public uint dwMask;
            public short wNumbering, wReserved;
            public int dxStartIndent, dxRightIndent, dxOffset;
            public short wAlignment, cTabCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public int[] rgxTabs;
            public int dySpaceBefore, dySpaceAfter, dyLineSpacing;
            public short sStyle;
            public byte bLineSpacingRule, bOutlineLevel;
            public short wShadingWeight, wShadingStyle, wNumberingStart, wNumberingStyle, wNumberingTab,
                wBorderSpace, wBorderWidth, wBorders;
        }

        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref ParaFormat2 lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref IntPtr lParam);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Point lParam);

        // 윈도우 ITextDocument. 쓰는 것은 Undo 뿐이라 앞의 15개는 자리만 맞춘다.
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface ITextDocument
        {
            void Name(); void Selection(); void StoryCount(); void StoryRanges(); void GetSaved(); void SetSaved();
            void GetTabStop(); void SetTabStop(); void New(); void Open(); void Save(); void Freeze(); void Unfreeze();
            void BeginEdit(); void EndEdit();
            [PreserveSig] int Undo(int count, IntPtr done);
        }

        public NoteEditor()
        {
            BorderStyle = BorderStyle.None;
            ScrollBars = RichTextBoxScrollBars.Vertical; // 넘칠 때만 나타난다
            AcceptsTab = true;
            DetectUrls = false;
            AccessibleName = "메모 내용";
            ShortcutsEnabled = true;
        }

        public void SetFonts(Font body, Font title, int lineHeight)
        {
            bodyFont = body;
            titleFont = title;
            linePixels = lineHeight;
            Font = body;
            Restyle();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 한글을 칠 때 윈도우가 글꼴을 마음대로 바꾸지 않게 한다 (IMF_AUTOFONT, IMF_DUALFONT 끔)
            var options = (long)SendMessage(Handle, 0x479, IntPtr.Zero, IntPtr.Zero);
            SendMessage(Handle, 0x478, IntPtr.Zero, (IntPtr)(options & ~0x82L));
            Restyle();
        }

        protected override void OnTextChanged(EventArgs e)
        {
            if (styling) return;
            base.OnTextChanged(e);
            if (TextLength == 0) { if (titleFont != null && !composing) SelectionFont = titleFont; lines = 0; return; }
            // 줄 수가 바뀔 때만 다시 꾸민다(한글 조합 중에 선택을 건드리면 입력이 끊긴다)
            if (IsHandleCreated && Text.Count(c => c == '\n') != lines) BeginInvoke((Action)Restyle);
        }

        /// <summary>글자색이 바뀌었을 때만 다시 꾸민다.</summary>
        public void Recolor()
        {
            if (ForeColor != styledColor) Restyle();
        }

        // 꾸밈은 실행 취소 기록에 남기지 않는다(Ctrl+Z 는 글만 되돌린다)
        ITextDocument SuspendUndo()
        {
            var ole = IntPtr.Zero;
            SendMessage(Handle, 0x43C, IntPtr.Zero, ref ole); // EM_GETOLEINTERFACE
            if (ole == IntPtr.Zero) return null;
            try
            {
                var document = (ITextDocument)Marshal.GetObjectForIUnknown(ole);
                document.Undo(-9999995, IntPtr.Zero); // tomSuspend
                return document;
            }
            catch (Exception) { return null; } // 지원하지 않으면 그냥 꾸민다
            finally { Marshal.Release(ole); }
        }

        public void Restyle()
        {
            if (bodyFont == null || !IsHandleCreated || composing || IsDisposed) return;
            styling = true;
            var start = SelectionStart;
            var length = SelectionLength;
            var scroll = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref scroll); // EM_GETSCROLLPOS
            SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW 끔
            var document = SuspendUndo();
            styledColor = ForeColor;
            try
            {
                var text = Text;
                lines = text.Count(c => c == '\n');
                var first = text.IndexOf('\n');
                SelectAll();
                SelectionFont = bodyFont;
                SelectionColor = ForeColor; // 이미 있는 글에도 테마 글자색을 입힌다
                var format = new ParaFormat2 { dwMask = 0x100 | 0x80, /* 줄 간격, 문단 뒤 여백 */ rgxTabs = new int[32], bLineSpacingRule = 3 };
                format.cbSize = Marshal.SizeOf(typeof(ParaFormat2));
                using (var g = CreateGraphics()) format.dyLineSpacing = (int)(linePixels * 1440 / g.DpiY);
                SendMessage(Handle, 0x447, IntPtr.Zero, ref format); // EM_SETPARAFORMAT: 줄 간격
                Select(0, first < 0 ? text.Length : first);
                SelectionFont = titleFont;
                format.dwMask = 0x80; // 제목 아래를 조금 더 띄운다
                format.dySpaceAfter = 75;
                SendMessage(Handle, 0x447, IntPtr.Zero, ref format);
                Select(start, length);
                if (text.Length == 0) SelectionFont = titleFont;
            }
            finally
            {
                if (document != null)
                {
                    document.Undo(-9999994, IntPtr.Zero); // tomResume
                    Marshal.ReleaseComObject(document);
                }
                SendMessage(Handle, 0x4DE, IntPtr.Zero, ref scroll); // EM_SETSCROLLPOS
                SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                styling = false;
                Invalidate();
            }
        }

        public void PastePlain()
        {
            if (Clipboard.ContainsText()) SelectedText = Clipboard.GetText().Replace("\r\n", "\n").Replace('\v', '\n');
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert)) { PastePlain(); return true; }
            // Shift+Enter 는 윈도우에서 줄바꿈이 아닌 문자(VT)를 넣어 저장할 때 줄이 합쳐진다
            if (keyData == (Keys.Shift | Keys.Enter)) { SelectedText = "\n"; return true; }
            // 글꼴 꾸밈 단축키(정렬, 줄 간격, 첨자)는 쓰지 않는다
            if (keyData == (Keys.Control | Keys.E) || keyData == (Keys.Control | Keys.R) || keyData == (Keys.Control | Keys.J) ||
                keyData == (Keys.Control | Keys.L) || keyData == (Keys.Control | Keys.D1) || keyData == (Keys.Control | Keys.D2) ||
                keyData == (Keys.Control | Keys.D5) || keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Shift | Keys.Oemplus))
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x10D) composing = true;          // WM_IME_STARTCOMPOSITION
            else if (m.Msg == 0x10E) composing = false;    // WM_IME_ENDCOMPOSITION
            base.WndProc(ref m);
        }
    }
}
