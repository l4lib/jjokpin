using System;
using System.Drawing;
using System.Linq;
using JjokPin.Core;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JjokPin
{
    /// <summary>
    /// 메모 글 상자: 마크다운이 없는 첫 줄은 굵고 크게, 스크롤 막대는 필요할 때만. 붙여넣기는 글자만.
    /// 마크다운(굵게·제목·목록·체크 칸 등)은 글자를 그대로 둔 채 입력하는 자리에서 바로 꾸며 보여 준다(기호는 흐리게).
    /// </summary>
    sealed class NoteEditor : RichTextBox
    {
        Font bodyFont, titleFont;
        readonly Composition composition;
        bool styling;
        int lines = -1, linePixels;
        Color styledColor, styledBack;
        // 지난번에 꾸민 글과 꾸밈. null 이면 다음에 전부 다시 꾸민다
        string styledText;
        System.Collections.Generic.List<MdRun> styledRuns;
        // 그 뒤로 손대지 않은 글자 수(앞에서부터, 뒤에서부터)와, 지금 고른 곳의 앞뒤 글자 수
        int head = int.MaxValue, tail = int.MaxValue, caretHead, caretTail, editHead, editTail;
        int quiet;
        /// <summary>꾸미다 실패한 횟수(시험에서 본다).</summary>
        public int StyleErrors { get; private set; }
        /// <summary>참이면 복사한 글을 클립보드 기록에서 빼고 30초 뒤 지운다.</summary>
        public bool Secret;
        readonly Timer settle = new Timer { Interval = 250 };

        // 제목(#) 크기 배율. 줄 간격도 같은 배율로 키워 글자가 잘리지 않게 한다.
        static readonly float[] HeadingScale = { 1f, 1.45f, 1.25f, 1.1f };

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct CharFormat2
        {
            public int cbSize;
            public uint dwMask, dwEffects;
            public int yHeight, yOffset, crTextColor;
            public byte bCharSet, bPitchAndFamily;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szFaceName;
            public short wWeight, sSpacing;
            public int crBackColor, lcid, dwReserved;
            public short sStyle, wKerning;
            public byte bUnderlineType, bAnimation, bRevAuthor, bUnderlineColor;
        }

        const uint CfmBold = 1, CfmItalic = 2, CfmStrike = 8, CfmSize = 0x80000000, CfmFace = 0x20000000;
        const uint CfeBold = 1, CfeItalic = 2, CfeStrike = 8;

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
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref CharFormat2 lParam);

        [StructLayout(LayoutKind.Sequential)] struct Range { public int Min, Max; }
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, ref Range lParam);

        // 윈도우 ITextDocument. 쓰는 것은 Undo 뿐이라 앞의 15개는 자리만 맞춘다.
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface ITextDocument
        {
            void Name(); void Selection(); void StoryCount(); void StoryRanges(); void GetSaved(); void SetSaved();
            void GetTabStop(); void SetTabStop(); void New(); void Open(); void Save(); void Freeze(); void Unfreeze();
            void BeginEdit(); void EndEdit();
            [PreserveSig] int Undo(int count, IntPtr done);
        }

        [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hWnd);
        [DllImport("imm32.dll")] static extern bool ImmReleaseContext(IntPtr hWnd, IntPtr context);
        [DllImport("imm32.dll", CharSet = CharSet.Unicode)] static extern int ImmGetCompositionStringW(IntPtr context, int index, IntPtr buffer, int length);

        // 지금 조합 중인 글자가 있는지 입력기에 묻는다
        Composition.Answer AskIme()
        {
            if (!IsHandleCreated) return Composition.Answer.None; // 없어진 창에 물으면 Handle 이 창을 다시 만들려다 예외를 낸다
            var context = ImmGetContext(Handle);
            if (context == IntPtr.Zero) return Composition.Answer.None; // 입력기가 붙어 있지 않은 창에는 조합하는 글자가 있을 수 없다
            try { return Composition.FromLength(ImmGetCompositionStringW(context, 8, IntPtr.Zero, 0)); } // GCS_COMPSTR
            finally { ImmReleaseContext(Handle, context); }
        }

        public NoteEditor()
        {
            composition = new Composition(AskIme, () => Focused);
            BorderStyle = BorderStyle.None;
            ScrollBars = RichTextBoxScrollBars.Vertical; // 넘칠 때만 나타난다
            AcceptsTab = true;
            DetectUrls = false;
            AccessibleName = "메모 내용";
            ShortcutsEnabled = true;
            // 입력이 잠시 멈추면 마크다운 꾸밈을 다시 입힌다(한글을 조합하는 중이나 고르는 중에는 미룬다).
            // 꾸민 뒤에 고른 범위는 되돌려도 고른 방향은 못 되돌려서, 이어 누른 Shift+화살표가 반대쪽 끝을 움직인다
            settle.Tick += (o, e) =>
            {
                settle.Stop();
                if (composition.Active || MouseButtons != MouseButtons.None || Picking()) settle.Start();
                else Restyle();
            };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) settle.Dispose();
            base.Dispose(disposing);
        }

        public void SetFonts(Font body, Font title, int lineHeight)
        {
            bodyFont = body;
            titleFont = title;
            linePixels = lineHeight;
            Quietly(() => Font = body);
            RestyleAll();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            // 한글을 칠 때 윈도우가 글꼴을 마음대로 바꾸지 않게 한다 (IMF_AUTOFONT, IMF_DUALFONT 끔)
            var options = (long)SendMessage(Handle, 0x479, IntPtr.Zero, IntPtr.Zero);
            SendMessage(Handle, 0x478, IntPtr.Zero, (IntPtr)(options & ~0x82L));
            RestyleAll();
        }

        // 글을 통째로 바꾸면 꾸밈이 모두 사라진다. 앞뒤가 같은 글이어도 전부 다시 꾸민다
        public override string Text
        {
            get => base.Text;
            set { styledText = null; base.Text = value; }
        }

        protected override void OnTextChanged(EventArgs e)
        {
            if (styling) return;
            Touched(); // 고치기 전에 고른 곳
            NoteCaret();
            Touched(); // 고친 뒤의 커서
            editHead = caretHead;
            editTail = caretTail;
            base.OnTextChanged(e);
            if (TextLength == 0) { if (titleFont != null && !composition.Active) Try(() => Quietly(() => SelectionFont = titleFont)); lines = 0; styledText = null; /* 지운 비밀 글을 들고 있지 않는다 */ return; }
            // 줄 수가 바뀔 때만 다시 꾸민다(한글 조합 중에 선택을 건드리면 입력이 끊긴다)
            if (IsHandleCreated && Text.Count(c => c == '\n') != lines) BeginInvoke((Action)Restyle);
            else if (IsHandleCreated) { settle.Stop(); settle.Start(); }
        }

        void Touched() { head = Math.Min(head, caretHead); tail = Math.Min(tail, caretTail); }

        // 고친 뒤에 새로 고른 곳이 있는지. 되돌리기가 골라 놓은 글은 세지 않는다
        bool Picking()
        {
            if (IsDisposed || !IsHandleCreated || SelectionLength == 0) return false;
            NoteCaret();
            return caretHead != editHead || caretTail != editTail;
        }

        void NoteCaret()
        {
            if (styling || !IsHandleCreated) return;
            var at = new Range();
            SendMessage(Handle, 0x434, IntPtr.Zero, ref at); // EM_EXGETSEL
            caretHead = at.Min;
            caretTail = TextLength - at.Max;
        }

        /// <summary>글자색과 바탕색을 바꾸고, 바뀌었을 때만 다시 꾸민다.</summary>
        public void SetColors(Color fore, Color back)
        {
            Quietly(() =>
            {
                if (ForeColor != fore) ForeColor = fore;
                if (BackColor != back) BackColor = back;
            });
            if (ForeColor != styledColor || BackColor != styledBack) RestyleAll();
        }

        // 꾸밈은 실행 취소 기록에 남기지 않는다(Ctrl+Z 는 글만 되돌린다). Font 나 ForeColor 를 바꾸는 것도 글 전체의 꾸밈이라 기록에 남는다
        void Quietly(Action work)
        {
            var document = quiet++ == 0 && IsHandleCreated ? SuspendUndo() : null;
            var was = styling;
            styling = true;
            try { work(); }
            finally
            {
                styling = was;
                quiet--;
                if (document != null)
                {
                    document.Undo(-9999994, IntPtr.Zero); // tomResume
                    Marshal.ReleaseComObject(document);
                }
            }
        }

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

        void RestyleAll() { styledText = null; Restyle(); }

        // 꾸밈은 덤이다. 실패해도 오류 창으로 입력을 끊지 않고, 글과 되돌리기는 그대로 둔다
        bool Try(Action look)
        {
            try { look(); return true; }
            catch (Exception) { StyleErrors++; styledText = null; return false; }
        }

        /// <summary>지난번에 꾸민 뒤로 바뀐 줄만 다시 꾸민다.</summary>
        void Restyle()
        {
            if (bodyFont == null || !IsHandleCreated || IsDisposed) return;
            if (composition.Active) { settle.Start(); return; } // 조합이 끝난 뒤에 꾸민다
            var partial = styledText != null;
            if (!Try(RestyleNow) && partial) Try(RestyleNow); // 바뀐 줄만 꾸미다 실패했으면 전부 꾸며 본다
        }

        void RestyleNow()
        {
            var text = Text;
            var runs = Markdown.Parse(text);
            int from = 0, to = text.Length;
            var needed = styledText == null || Markdown.Changed(styledText, styledRuns, text, runs, head, tail, out from, out to);
            lines = text.Count(c => c == '\n');
            styledText = text;
            styledRuns = runs;
            head = tail = int.MaxValue;
            if (needed) Quietly(() => Restyle(text, runs, from, to));
        }

        void Restyle(string text, System.Collections.Generic.List<MdRun> runs, int from, int to)
        {
            var start = SelectionStart;
            var length = SelectionLength;
            var scroll = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref scroll); // EM_GETSCROLLPOS
            SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero); // WM_SETREDRAW 끔
            styledColor = ForeColor;
            styledBack = BackColor;
            try
            {
                Select(from, to - from);
                SelectionFont = bodyFont;
                SelectionColor = ForeColor; // 이미 있는 글에도 테마 글자색을 입힌다
                var format = new ParaFormat2 { dwMask = 0x100 | 0x80, /* 줄 간격, 문단 뒤 여백 */ rgxTabs = new int[32], bLineSpacingRule = 3 };
                format.cbSize = Marshal.SizeOf(typeof(ParaFormat2));
                using (var g = CreateGraphics()) format.dyLineSpacing = (int)(linePixels * 1440 / g.DpiY);
                SendMessage(Handle, 0x447, IntPtr.Zero, ref format); // EM_SETPARAFORMAT: 줄 간격
                if (from == 0 && runs.Count > 0 && (runs[0].Style & MdStyle.Title) != 0)
                {
                    Select(0, runs[0].Length);
                    SelectionFont = titleFont;
                    format.dwMask = 0x80; // 제목 아래를 조금 더 띄운다
                    format.dySpaceAfter = 75;
                    SendMessage(Handle, 0x447, IntPtr.Zero, ref format);
                }
                ApplyMarkdown(text, runs.Where(r => r.Start >= from && r.Start < to), format);
            }
            finally
            {
                Select(start, length); // 꾸미다 실패해도 되돌린다. 꾸미던 줄이 골라진 채면 다음 글자가 그 줄을 덮는다
                SendMessage(Handle, 0x4DE, IntPtr.Zero, ref scroll); // EM_SETSCROLLPOS
                SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero);
                Invalidate();
            }
            if (text.Length == 0) SelectionFont = titleFont;
        }

        // 초점을 잃으면 입력기가 조합을 끝낸다. 바로 건드리지 않고, 마무리한 글자가 들어온 뒤에 확인한다
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (composition.Active) { settle.Stop(); settle.Start(); }
        }

        // 흐린 글자색: 글자색을 바탕 쪽으로 반쯤 섞는다
        Color Soft() => ForeColor.A == 0 ? ForeColor : Color.FromArgb(
            (ForeColor.R + BackColor.R) / 2, (ForeColor.G + BackColor.G) / 2, (ForeColor.B + BackColor.B) / 2);

        void SetEffects(int start, int length, uint mask, uint effects, int heightTwips = 0, string face = null)
        {
            Select(start, length);
            var f = new CharFormat2 { dwMask = mask, dwEffects = effects, yHeight = heightTwips, szFaceName = face ?? "", bCharSet = 1 };
            f.cbSize = Marshal.SizeOf(typeof(CharFormat2));
            if (face != null) f.bPitchAndFamily = 1; // FIXED_PITCH
            SendMessage(Handle, 0x444, (IntPtr)1, ref f); // EM_SETCHARFORMAT, SCF_SELECTION
        }

        static bool AsciiOnly(string text, int start, int length)
        {
            for (var i = start; i < start + length; i++) if (text[i] >= 128) return false;
            return true;
        }

        // 마크다운 구간마다 굵기·기울임·취소선·글꼴·크기·색을 입힌다. 글자는 건드리지 않는다.
        void ApplyMarkdown(string text, System.Collections.Generic.IEnumerable<MdRun> runs, ParaFormat2 format)
        {
            var soft = Soft();
            foreach (var run in runs)
            {
                var style = run.Style;
                uint mask = 0, effects = 0;
                var height = 0;
                string face = null;
                if ((style & MdStyle.Bold) != 0) { mask |= CfmBold; effects |= CfeBold; }
                if ((style & (MdStyle.Italic | MdStyle.Quote)) != 0) { mask |= CfmItalic; effects |= CfeItalic; }
                if ((style & (MdStyle.Strike | MdStyle.Done)) != 0) { mask |= CfmStrike; effects |= CfeStrike; }
                // 고정폭 글꼴(Consolas)에는 한글이 없으므로, 영문·숫자·기호뿐인 구간에만 쓴다
                if ((style & MdStyle.Code) != 0 && AsciiOnly(text, run.Start, run.Length)) { mask |= CfmFace; face = "Consolas"; }
                if (run.Heading > 0)
                {
                    mask |= CfmBold | CfmSize; effects |= CfeBold;
                    height = (int)Math.Round(bodyFont.SizeInPoints * 20f * HeadingScale[run.Heading]);
                }
                if (mask != 0) SetEffects(run.Start, run.Length, mask, effects, height, face);
                if ((style & (MdStyle.Marker | MdStyle.Done)) != 0)
                {
                    Select(run.Start, run.Length);
                    SelectionColor = soft;
                }
                if (run.Heading > 0)
                {
                    var heading = format;
                    heading.dwMask = 0x100;
                    using (var g = CreateGraphics()) heading.dyLineSpacing = (int)(linePixels * HeadingScale[run.Heading] * 1440 / g.DpiY);
                    Select(run.Start, run.Length);
                    SendMessage(Handle, 0x447, IntPtr.Zero, ref heading);
                }
            }
        }

        // 체크 칸을 누르면 [ ] ↔ [x]. 눌러서 생긴 글자 사이 커서 자리가 칸 안쪽([ 와 ] 사이)일 때만 바꾼다.
        // 글자의 화면 좌표를 묻지 않으므로 줄 끝 오른쪽 빈 곳이나 칸 바로 옆을 눌러도 바뀌지 않는다.
        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (ReadOnly || e.Button != MouseButtons.Left || SelectionLength != 0 || TextLength == 0) return;
            var caret = SelectionStart;
            var text = Text;
            var box = Markdown.CheckboxAt(text, caret);
            if (box < 0 || caret == box) return;
            Select(box + 1, 1);
            SelectedText = text[box + 1] == ' ' ? "x" : " ";
            Select(caret, 0);
        }

        /// <summary>복사하거나 잘라낸다. 잠금 메모에서는 비밀 글로 다룬다.</summary>
        public void CopyText(bool cut)
        {
            cut &= !ReadOnly;
            if (!Secret) { if (cut) Cut(); else Copy(); return; }
            if (SelectionLength > 0 && SecretClipboard.Copy(SelectedText) && cut) SelectedText = "";
        }

        /// <summary>스크롤 막대 값(픽셀)으로 옮긴다.</summary>
        public void ScrollTo(int y)
        {
            var at = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref at); // EM_GETSCROLLPOS
            at.Y = y;
            SendMessage(Handle, 0x4DE, IntPtr.Zero, ref at); // EM_SETSCROLLPOS
        }

        public void PastePlain()
        {
            if (!ReadOnly && Clipboard.ContainsText()) SelectedText = Clipboard.GetText().Replace("\r\n", "\n").Replace('\v', '\n');
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == (Keys.Control | Keys.V) || keyData == (Keys.Shift | Keys.Insert)) { PastePlain(); return true; }
            if (Secret && (keyData == (Keys.Control | Keys.C) || keyData == (Keys.Control | Keys.Insert))) { CopyText(false); return true; }
            if (Secret && (keyData == (Keys.Control | Keys.X) || keyData == (Keys.Shift | Keys.Delete))) { CopyText(true); return true; }
            if (ReadOnly && (keyData & Keys.KeyCode) == Keys.Enter) return true; // 아래의 SelectedText 는 읽기 전용이어도 글을 바꾼다
            // Shift+Enter 는 윈도우에서 줄바꿈이 아닌 문자(VT)를 넣어 저장할 때 줄이 합쳐진다
            if (keyData == (Keys.Shift | Keys.Enter)) { SelectedText = "\n"; return true; }
            // 목록(-, 1., - [ ]) 줄 끝에서 Enter 를 치면 다음 항목 기호를 넣고, 빈 항목에서 치면 목록을 끝낸다
            if (keyData == Keys.Enter && !composition.Active && SelectionLength == 0)
            {
                bool clear; int clearStart, clearLength;
                var marker = Markdown.ContinueList(Text, SelectionStart, out clear, out clearStart, out clearLength);
                if (marker != null)
                {
                    if (clear) { Select(clearStart, clearLength); SelectedText = ""; }
                    else SelectedText = "\n" + marker;
                    return true;
                }
            }
            // 글꼴 꾸밈 단축키(정렬, 줄 간격, 첨자)는 쓰지 않는다
            if (keyData == (Keys.Control | Keys.E) || keyData == (Keys.Control | Keys.R) || keyData == (Keys.Control | Keys.J) ||
                keyData == (Keys.Control | Keys.L) || keyData == (Keys.Control | Keys.D1) || keyData == (Keys.Control | Keys.D2) ||
                keyData == (Keys.Control | Keys.D5) || keyData == (Keys.Control | Keys.Oemplus) || keyData == (Keys.Control | Keys.Shift | Keys.Oemplus))
                return true;
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void WndProc(ref Message m)
        {
            if (Secret && (m.Msg == 0x300 || m.Msg == 0x301)) { CopyText(m.Msg == 0x300); return; } // WM_CUT, WM_COPY
            if (m.Msg == 0x10D) composition.Start();     // WM_IME_STARTCOMPOSITION
            // 조합하던 글자를 다 지우고 이어 치면 시작 신호 없이 이 신호만 올 수 있다. WM_IME_COMPOSITION, GCS_COMPSTR
            else if (m.Msg == 0x10F && ((long)m.LParam & 8) != 0) composition.Start();
            else if (m.Msg == 0x10E) composition.End();  // WM_IME_ENDCOMPOSITION
            base.WndProc(ref m);
            // 키, 한글 조합, 마우스 단추, 초점, 선택(EM_SETSEL, EM_EXSETSEL) 뒤에는 고른 곳이 달라졌을 수 있다
            if (m.Msg >= 0x100 && m.Msg <= 0x10F || m.Msg >= 0x201 && m.Msg <= 0x206 || m.Msg == 7 || m.Msg == 0xB1 || m.Msg == 0x437) NoteCaret();
        }
    }
}
