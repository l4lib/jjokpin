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
    /// 마크다운(굵게·제목·목록·체크 칸 등)은 글자를 그대로 둔 채 입력하는 자리에서 바로 꾸며 보여 준다.
    /// 기호는 커서가 있는 줄에서만 흐리게 보이고 다른 줄에서는 숨는다. 숨겨도 글자는 그대로라 저장, 복사, 검색은 달라지지 않는다.
    /// 체크 칸(- [ ])은 글자를 바탕색으로 칠해 자리만 두고 그 위에 네모를 그린다(EditorBoxes.cs).
    /// </summary>
    sealed partial class NoteEditor : RichTextBox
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
        // 기호를 보이고 있는 줄의 처음과 끝. 없으면(초점이 없으면) -1
        int openFrom = -1, openTo = -1;
        bool pending; // 글이 바뀌었는데 아직 다시 꾸미지 않았다
        bool all;     // 바뀐 줄만이 아니라 모두 다시 꾸민다
        bool loose;   // 바꾸려고 고른 글의 기호를 보이게 해 두었다. 다음에 꾸밀 때 모두 다시 숨긴다
        /// <summary>숨긴 글자가 글에서 빠지는 윈도우라서 기호를 숨기지 않기로 했다(시험에서 본다).</summary>
        public bool VeilOff { get; private set; }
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

        const uint CfmBold = 1, CfmItalic = 2, CfmStrike = 8, CfmHidden = 0x100, CfmColor = 0x40000000, CfmSize = 0x80000000, CfmFace = 0x20000000;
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

        // 윈도우 ITextDocument 와 그 안의 구간, 글꼴. 쓰지 않는 앞의 것들은 자리만 맞춘다.
        [ComImport, Guid("8CC497C0-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface ITextDocument
        {
            void Name(); void Selection(); void StoryCount(); void StoryRanges(); void GetSaved(); void SetSaved();
            void GetTabStop(); void SetTabStop(); void New(); void Open(); void Save(); void Freeze(); void Unfreeze();
            void BeginEdit(); void EndEdit();
            [PreserveSig] int Undo(int count, IntPtr done);
            [PreserveSig] int Redo(int count, IntPtr done);
            ITextRange Range(int start, int end);
        }

        [ComImport, Guid("8CC497C2-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface ITextRange
        {
            void GetText(); void SetText(); void GetChar(); void SetChar(); void Duplicate(); void GetFormattedText(); void SetFormattedText();
            void GetStart(); void SetStart(); void GetEnd(); void SetEnd();
            ITextFont GetFont();
            void SetFont(); void GetPara(); void SetPara(); void GetStoryLength(); void GetStoryType(); void Collapse(); void Expand(); void GetIndex(); void SetIndex();
            void SetRange(); void InRange(); void InStory(); void IsEqual(); void Select(); void StartOf(); void EndOf(); void Move(); void MoveStart(); void MoveEnd();
            void MoveWhile(); void MoveStartWhile(); void MoveEndWhile(); void MoveUntil(); void MoveStartUntil(); void MoveEndUntil(); void FindText(); void FindTextStart(); void FindTextEnd();
            void Delete(); void Cut(); void Copy(); void Paste(); void CanPaste(); void CanEdit(); void ChangeCase();
            [PreserveSig] int GetPoint(int type, out int x, out int y);
        }

        [ComImport, Guid("8CC497C3-A1DF-11CE-8098-00AA0047BE5D"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface ITextFont
        {
            void GetDuplicate(); void SetDuplicate(); void CanChange(); void IsEqual(); void Reset(); void GetStyle(); void SetStyle();
            void GetAllCaps(); void SetAllCaps(); void GetAnimation(); void SetAnimation(); void GetBackColor(); void SetBackColor();
            void GetBold(); void SetBold(); void GetEmboss(); void SetEmboss(); void GetForeColor(); void SetForeColor(int value); void GetHidden();
            void SetHidden(int value);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct GetTextEx { public int Bytes, Flags, CodePage; public IntPtr DefaultChar, UsedDefault; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr SendMessage(IntPtr hWnd, int msg, ref GetTextEx wParam, char[] lParam);

        [DllImport("imm32.dll")] static extern IntPtr ImmGetContext(IntPtr hWnd);
        [DllImport("imm32.dll")] static extern bool ImmNotifyIME(IntPtr context, int action, int index, int value);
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
                if (composition.Active || MouseButtons != MouseButtons.None) settle.Start();
                else if (Veiled && !pending && !loose) Follow(false); // 글은 그대로고 마우스로 줄만 옮겼다
                else if (Picking()) settle.Start();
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
            // base 가 저장된 글을 넣는다. 자동 글꼴이 켜진 채 들어간 한글에는 한글 문자 집합이 붙어 줄이 높아지므로 그 전에 끄고,
            // 진짜 윈도우에서는 base 가 끝나면 다시 켜져 있으므로 한 번 더 끈다
            AutoFontOff();
            base.OnHandleCreated(e);
            AutoFontOff();
            RestyleAll();
        }

        // 윈도우가 글꼴을 마음대로 바꾸지 않게 한다 (IMF_AUTOFONT, IMF_DUALFONT 끔)
        void AutoFontOff()
        {
            var options = (long)SendMessage(Handle, 0x479, IntPtr.Zero, IntPtr.Zero);
            SendMessage(Handle, 0x478, IntPtr.Zero, (IntPtr)(options & ~0x82L));
        }

        // 글을 통째로 바꾸면 꾸밈이 모두 사라진다. 앞뒤가 같은 글이어도 전부 다시 꾸민다
        public override string Text
        {
            get
            {
                var text = base.Text;
                return Veiled && text.Length != TextLength ? Raw() ?? text : text;
            }
            set { styledText = null; base.Text = value; }
        }

        // 고른 자리. 글을 읽어서 세는 SelectionLength 와 달리 글을 넣는 도중에 불러도 된다
        Range Selected()
        {
            var at = new Range();
            SendMessage(Handle, 0x434, IntPtr.Zero, ref at); // EM_EXGETSEL
            return at;
        }

        // 숨긴 글자가 있을 수 있는지
        bool Veiled => styledText != null && !VeilOff && IsHandleCreated;

        // 숨긴 글자까지 모두 읽는다(EM_GETTEXTEX 는 빼라고 할 때만 뺀다)
        string Raw()
        {
            var buffer = new char[TextLength + 2];
            var how = new GetTextEx { Bytes = buffer.Length * 2, CodePage = 1200 };
            var length = (int)SendMessage(Handle, 0x45E, ref how, buffer);
            return length <= 0 ? null : new string(buffer, 0, Math.Min(length, buffer.Length)).Replace('\r', '\n');
        }

        public override string SelectedText
        {
            get
            {
                if (!Veiled) return base.SelectedText;
                // SelectionLength 는 안에서 이 값을 부르므로 쓰면 안 된다
                var text = Text;
                var at = Selected();
                var start = Math.Min(at.Min, text.Length);
                return text.Substring(start, Math.Min(at.Max, text.Length) - start);
            }
            set { if (Closed) return; spaced = false; Ready(); base.SelectedText = value; } // 메뉴로 붙인 글은 친 글이 아니다
        }

        protected override void OnTextChanged(EventArgs e)
        {
            if (styling) return;
            pending = true;
            Touched(); // 고치기 전에 고른 곳
            NoteCaret();
            Touched(); // 고친 뒤의 커서
            editHead = caretHead;
            editTail = caretTail;
            editLength = TextLength;
            base.OnTextChanged(e);
            if (TextLength == 0) { if (titleFont != null && !composition.Active) Try(() => Quietly(() => SelectionFont = titleFont)); lines = 0; styledText = null; openFrom = openTo = -1; /* 지운 비밀 글을 들고 있지 않는다 */ return; }
            // 줄 수가 바뀔 때만 다시 꾸민다(한글 조합 중에 선택을 건드리면 입력이 끊긴다)
            var text = Text;
            if (IsHandleCreated && (text.Count(c => c == '\n') != lines || Broke())) BeginInvoke((Action)Restyle);
            else if (IsHandleCreated) { settle.Stop(); settle.Start(); }
            if (spaced && !composition.Active && Selected().Min == Selected().Max && Markdown.NewCheckbox(text, Selected().Min) != null) BeginInvoke((Action)MakeCheckbox);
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
            var at = Selected();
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
            try
            {
                var document = Document();
                document?.Undo(-9999995, IntPtr.Zero); // tomSuspend
                return document;
            }
            catch (Exception) { return null; } // 지원하지 않으면 그냥 꾸민다
        }

        void RestyleAll() { all = true; Restyle(); }

        // 꾸미는 동안 화면 갱신을 멈춘다. 숨은 창에 WM_SETREDRAW 켬을 보내면 윈도우가 그 창을 보이게 하므로, 보이는 창에서만 끄고 켠다
        bool StopPaint()
        {
            if (!Visible) return false;
            if (stopped++ == 0) SendMessage(Handle, 0x000B, IntPtr.Zero, IntPtr.Zero);
            return true;
        }

        void StartPaint() { if (--stopped == 0) SendMessage(Handle, 0x000B, (IntPtr)1, IntPtr.Zero); }
        int stopped; // 겹쳐 부르면 맨 바깥에서만 켠다

        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hWnd, int how);

        /// <summary>잠긴 메모라서 글을 받지 않는다. 글자, 붙여넣기, 한글 조합, 되돌리기를 모두 버린다.</summary>
        public bool Closed { get; private set; }

        /// <summary>글 상자를 숨기고 글이 들어가지 않게 하거나, 다시 보이고 글을 받는다.</summary>
        public void Open(bool on)
        {
            Closed = !on;
            if (on) Enabled = true;
            Visible = on;
            if (on) return;
            Enabled = false;
            if (IsHandleCreated) ShowWindow(Handle, 0); // 윈폼이 이미 숨겼다고 알고 있으면 Visible 은 아무 일도 하지 않는다
        }

        // ── 커서가 없는 줄의 기호 숨기기 ──

        ITextDocument Document()
        {
            var ole = IntPtr.Zero;
            SendMessage(Handle, 0x43C, IntPtr.Zero, ref ole); // EM_GETOLEINTERFACE
            if (ole == IntPtr.Zero) return null;
            try { return (ITextDocument)Marshal.GetObjectForIUnknown(ole); }
            finally { Marshal.Release(ole); }
        }

        // 기호를 보일 줄: 커서가 있는 줄. 여러 줄을 고르는 동안에는 글이 들썩이지 않게 그대로 둔다
        /// <param name="keep">글이 지난번에 꾸민 그대로라 openFrom~openTo 가 아직 맞다.</param>
        void Wanted(string text, bool keep, out int from, out int to)
        {
            from = to = -1;
            if (!Focused) return;
            var at = Selected();
            int last, end;
            Markdown.LinesAt(text, at.Min, at.Min, out from, out to);
            Markdown.LinesAt(text, at.Max, at.Max, out last, out end);
            if (keep && last != from && openFrom >= 0) { from = openFrom; to = openTo; }
        }

        /// <summary>커서가 다른 줄로 갔으면 떠난 줄의 기호를 숨기고 온 줄의 기호를 보인다.</summary>
        void Follow(bool scroll)
        {
            if (styling || !Veiled || bodyFont == null || IsDisposed || composition.Active) return;
            if (pending)
            {
                // 고친 줄에 그대로 있으면 입력이 멈춘 뒤에 꾸민다
                var at = Selected();
                if (at.Min == at.Max && (openFrom < 0 || at.Min < openFrom || at.Min > openTo + TextLength - styledText.Length)) Restyle();
                return;
            }
            int from, to, wasFrom = openFrom, wasTo = openTo;
            Wanted(styledText, true, out from, out to);
            if (from == wasFrom && to == wasTo) return;
            openFrom = from;
            openTo = to;
            Try(() => { Veil(r => r.Start >= wasFrom && r.Start < wasTo || r.Start >= from && r.Start < to, scroll); Verify(); });
        }

        // 고른 자리(which)의 기호를 숨기거나 보인다. 선택을 건드리지 않아 고르던 방향과 위아래 화살표의 칸이 그대로다
        void Veil(Func<MdRun, bool> which, bool scroll = false)
        {
            var see = (VeilOff ? 0 : MdStyle.Veil) | (bare ? MdStyle.Check : 0);
            var marks = styledRuns.Where(r => (r.Style & see) != 0 && which(r)).ToList();
            if (marks.Count == 0) return;
            var at = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref at); // EM_GETSCROLLPOS
            var paints = StopPaint();
            try
            {
                Quietly(() =>
                {
                    var document = Document();
                    if (document == null) { ShowMarks(); return; }
                    try
                    {
                        foreach (var r in marks)
                            if ((r.Style & MdStyle.Check) != 0) SetInk(document, r.Start, r.Start + r.Length, BackColor); else SetHidden(document, r.Start, r.Start + r.Length, Hides(r));
                    }
                    finally { Marshal.ReleaseComObject(document); }
                });
            }
            catch (Exception) { ShowMarks(); throw; }
            finally
            {
                SendMessage(Handle, 0x4DE, IntPtr.Zero, ref at); // EM_SETSCROLLPOS
                if (paints) StartPaint();
                if (scroll) SendMessage(Handle, 0xB7, IntPtr.Zero, IntPtr.Zero); // EM_SCROLLCARET: 줄이 길어져 커서가 밀려났을 때
                Invalidate();
            }
        }

        // 숨긴 글자가 글에서 빠지면 저장할 때 사라진다. 하나라도 다르면 다시 보이고 이 창에서는 숨기지 않는다
        void Verify()
        {
            if (!VeilOff && (TextLength != styledText.Length || Text != styledText)) ShowMarks();
        }

        bool Hides(MdRun r) => !VeilOff && (r.Style & MdStyle.Veil) != 0 && (r.Start < openFrom || r.Start >= openTo);

        static void SetHidden(ITextDocument document, int start, int end, bool hide)
        {
            var range = document.Range(start, end);
            var font = range.GetFont();
            font.SetHidden(hide ? -1 : 0);
            Marshal.ReleaseComObject(font);
            Marshal.ReleaseComObject(range);
        }

        void ShowMarks()
        {
            VeilOff = true;
            var f = new CharFormat2 { dwMask = CfmHidden, szFaceName = "" };
            f.cbSize = Marshal.SizeOf(typeof(CharFormat2));
            Quietly(() => SendMessage(Handle, 0x444, (IntPtr)4, ref f)); // SCF_ALL
        }

        /// <summary>고른 글의 숨은 기호를 보인다. 숨은 채 덮어 쓰면 새 글자가 숨은 모양을 물려받을 수 있다.</summary>
        void Reveal()
        {
            var at = Selected();
            if (styledText == null || !IsHandleCreated || at.Min == at.Max) return;
            loose = true;
            Bare(at.Min, at.Max);
            if (VeilOff) return;
            var f = new CharFormat2 { dwMask = CfmHidden, szFaceName = "" };
            f.cbSize = Marshal.SizeOf(typeof(CharFormat2));
            Quietly(() => SendMessage(Handle, 0x444, (IntPtr)1, ref f)); // SCF_SELECTION
        }

        // 글을 바꾸기 직전
        void Ready()
        {
            if (styling || flipping || ReadOnly || composition.Active) return;
            Follow(false); // 누른 뒤 잠깐 기다리던 줄이면 바로 보인다
            Reveal();
            Ink();
        }

        // 글을 바꾸는 신호: 글자, 지우기, 줄바꿈, 한글 조합, 잘라내기·붙여넣기·지우기, 바꿔 넣기. SelectedText 는 거기서 직접 부른다
        static bool Edits(ref Message m)
        {
            var key = (int)((long)m.WParam & 0xFFFF);
            if (m.Msg == 0x100) return key == 8 || key == 13 || key == 46;
            if (m.Msg == 0x102) return key >= 32 || key == 8 || key == 9 || key == 13;
            return m.Msg == 0x10D || m.Msg == 0x10F || m.Msg == 0x300 || m.Msg == 0x302 || m.Msg == 0x303 || m.Msg == 0xC2;
        }

        // 되돌리기와 다시 하기: EM_UNDO, EM_REDO, WM_UNDO, Ctrl+Z, Ctrl+Y, Alt+백스페이스
        static bool Undoes(ref Message m)
        {
            var key = (int)((long)m.WParam & 0xFFFF);
            return m.Msg == 0xC7 || m.Msg == 0x454 || m.Msg == 0x304 || m.Msg == 0x104 && key == 8 || m.Msg == 0x100 && (key == 'Z' || key == 'Y') && (ModifierKeys & Keys.Control) != 0;
        }

        // ── 글 꾸미기 단축키 ──

        /// <summary>고른 글에 기호를 씌우거나 벗긴다. 조합하던 한글은 먼저 끝내서 글에 넣는다.</summary>
        void Format(MdStyle style) => Composed(() =>
        {
            var text = Text;
            var start = Math.Min(SelectionStart, text.Length);
            var edit = Markdown.Toggle(text, start, Math.Min(SelectionLength, text.Length - start), style);
            if (edit == null) return;
            if (edit.Length > 0 || edit.Text.Length > 0)
            {
                Select(edit.Start, edit.Length);
                SelectedText = edit.Text;
            }
            Select(edit.SelectStart, edit.SelectLength);
            Restyle(); // 고른 채로 두므로 기다리지 않고 바로 보여 준다
        });

        // 조합하던 한글을 먼저 끝내고 글을 고친다
        void Composed(Action edit, int tries = 0)
        {
            if (IsDisposed || !IsHandleCreated || ReadOnly || Closed) return;
            if (composition.Active)
            {
                var context = ImmGetContext(Handle);
                if (context != IntPtr.Zero)
                    try { ImmNotifyIME(context, 0x15, 1, 0); } // NI_COMPOSITIONSTR, CPS_COMPLETE
                    finally { ImmReleaseContext(Handle, context); }
                if (composition.Active)
                {
                    // 끝났다는 신호가 뒤에 오는 입력기도 있다. 끝내지 못하면 글을 건드리지 않는다
                    if (tries < 5) BeginInvoke((Action)(() => Composed(edit, tries + 1)));
                    return;
                }
            }
            edit();
        }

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
            var partial = styledText != null && !all;
            if (!Try(RestyleNow) && partial) Try(RestyleNow); // 바뀐 줄만 꾸미다 실패했으면 전부 꾸며 본다
        }

        void RestyleNow()
        {
            var text = Text;
            var runs = Markdown.Parse(text);
            int from = 0, to = text.Length;
            var anew = all || styledText == null;
            var whole = anew || loose;
            var needed = anew || Markdown.Changed(styledText, styledRuns, text, runs, head, tail, out from, out to);
            if (!needed) from = to = 0;
            int wasFrom = openFrom, wasTo = openTo, was = styledText == null ? 0 : styledText.Length;
            lines = text.Count(c => c == '\n');
            int wantFrom, wantTo;
            Wanted(text, text == styledText, out wantFrom, out wantTo);
            openFrom = wantFrom;
            openTo = wantTo;
            if (needed) Quietly(() => Restyle(text, runs, from, to));
            styledText = text;
            styledRuns = runs;
            FindBoxes();
            head = tail = int.MaxValue;
            pending = loose = all = false;
            // 기호를 보이던 줄이 글을 고친 뒤 어디로 갔는지 찾아, 그 줄과 커서가 있는 줄만 맞춘다
            if (!whole && needed)
            {
                if (wasFrom > from) wasFrom = Math.Max(from, wasFrom + text.Length - was);
                if (was - wasTo <= text.Length - to) wasTo = wasTo + text.Length - was;
            }
            // 다시 꾸민 줄(from~to)은 꾸미면서 이미 맞췄다
            Veil(r => (r.Start < from || r.Start >= to) && (whole || r.Start >= wasFrom && r.Start < wasTo || r.Start >= openFrom && r.Start < openTo));
            bare = false;
            Verify();
        }

        void Restyle(string text, System.Collections.Generic.List<MdRun> runs, int from, int to)
        {
            var start = SelectionStart;
            var length = SelectionLength;
            var scroll = Point.Empty;
            SendMessage(Handle, 0x4DD, IntPtr.Zero, ref scroll); // EM_GETSCROLLPOS
            var paints = StopPaint();
            styledColor = ForeColor;
            styledBack = BackColor;
            try
            {
                Select(from, to - from);
                SelectionFont = bodyFont;
                SetEffects(from, to - from, CfmHidden, 0);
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
                if (paints) StartPaint();
                Invalidate();
            }
            if (text.Length == 0) SelectionFont = titleFont;
        }

        // 초점을 잃으면 입력기가 조합을 끝낸다. 바로 건드리지 않고, 마무리한 글자가 들어온 뒤에 확인한다
        protected override void OnLostFocus(EventArgs e)
        {
            base.OnLostFocus(e);
            if (composition.Active || pending) { settle.Stop(); settle.Start(); }
            else Follow(false);
        }

        // 흐린 글자색: 글자색을 바탕 쪽으로 반쯤 섞는다
        Color Soft() => ForeColor.A == 0 ? ForeColor : Color.FromArgb(
            (ForeColor.R + BackColor.R) / 2, (ForeColor.G + BackColor.G) / 2, (ForeColor.B + BackColor.B) / 2);

        void SetEffects(int start, int length, uint mask, uint effects, int heightTwips = 0, string face = null, int color = 0)
        {
            Select(start, length);
            var f = new CharFormat2 { dwMask = mask, dwEffects = effects, yHeight = heightTwips, szFaceName = face ?? "", bCharSet = 1, crTextColor = color };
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
            var soft = ColorTranslator.ToWin32(Soft());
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
                if ((style & (MdStyle.Marker | MdStyle.Done)) != 0) mask |= CfmColor;
                if (Hides(run)) { mask |= CfmHidden; effects |= CfmHidden; }
                var ink = soft;
                if ((style & MdStyle.Check) != 0 && !BoxesOff) { mask |= CfmColor; ink = ColorTranslator.ToWin32(BackColor); }
                if (mask != 0) SetEffects(run.Start, run.Length, mask, effects, height, face, ink);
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

        /// <summary>복사하거나 잘라낸다. 잠금 메모에서는 비밀 글로 다룬다.</summary>
        public void CopyText(bool cut)
        {
            cut &= !ReadOnly;
            if (!Secret) { if (cut) Cut(); else Copy(); return; } // WM_CUT, WM_COPY 로 간다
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
            if (keyData == (Keys.Control | Keys.B)) { Format(MdStyle.Bold); return true; }
            if (keyData == (Keys.Control | Keys.I)) { Format(MdStyle.Italic); return true; }
            if (keyData == (Keys.Control | Keys.Shift | Keys.X)) { Format(MdStyle.Strike); return true; }
            if ((keyData == (Keys.Control | Keys.C) || keyData == (Keys.Control | Keys.Insert))) { CopyText(false); return true; }
            if ((keyData == (Keys.Control | Keys.X) || keyData == (Keys.Shift | Keys.Delete))) { CopyText(true); return true; }
            if (ReadOnly && (keyData & Keys.KeyCode) == Keys.Enter) return true; // 아래의 SelectedText 는 읽기 전용이어도 글을 바꾼다
            if (keyData == (Keys.Control | Keys.Enter) && Markdown.CheckboxOn(Text, Selected().Min) >= 0)
            {
                Composed(() => Flip(Markdown.CheckboxOn(Text, Selected().Min))); // 커서가 있는 줄의 체크 칸
                return true;
            }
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
            if (MouseOnBox(ref m)) return;
            if (m.Msg == 0xF && boxes.Count > 0) { PaintWithBoxes(ref m); return; }
            if (m.Msg == 0x301 && !styling && styledText != null && Selected().Min != Selected().Max)
            {
                // 숨은 기호도 함께 복사되게 잠깐 보였다가 다시 숨긴다. 막 고친 글이면 다시 꾸밀 때 숨긴다
                if (pending || loose) { Reveal(); base.WndProc(ref m); settle.Start(); return; }
                var paints = StopPaint();
                Reveal();
                try { base.WndProc(ref m); }
                finally
                {
                    var at = Selected();
                    int start = at.Min, end = at.Max;
                    loose = false;
                    if (!Try(() => Veil(r => r.Start < end && r.Start + r.Length > start))) RestyleAll();
                    bare = false;
                    if (paints) StartPaint();
                    Invalidate();
                }
                return;
            }
            if (Closed && (Edits(ref m) || Undoes(ref m))) return;
            if (Edits(ref m)) Ready();
            var undoes = Undoes(ref m);
            if (undoes) loose = true; // 살아난 글은 지울 때의 모양(기호가 보이던 모양)으로 돌아온다
            // 띄어 쓰는 키인지. 한글 입력기가 받은 키는 229 로 오고 빈칸의 자리 번호(0x39)는 그대로다
            if (m.Msg == 0x100) spaced = ((int)m.WParam & 0xFFFF) == 32 || ((int)m.WParam & 0xFFFF) == 229 && ((long)m.LParam >> 16 & 0xFF) == 0x39;
            else if (m.Msg == 0x102) spaced = ((int)m.WParam & 0xFFFF) == 32;
            else if (m.Msg == 0x302 || m.Msg == 0x201 || m.Msg == 0x204 || undoes) spaced = false;
            if (m.Msg == 0x10D) composition.Start();     // WM_IME_STARTCOMPOSITION
            // 조합하던 글자를 다 지우고 이어 치면 시작 신호 없이 이 신호만 올 수 있다. WM_IME_COMPOSITION, GCS_COMPSTR
            else if (m.Msg == 0x10F && ((long)m.LParam & 8) != 0) composition.Start();
            else if (m.Msg == 0x10E) composition.End();  // WM_IME_ENDCOMPOSITION
            base.WndProc(ref m);
            if (undoes) LetGo();
            // 키, 한글 조합, 마우스 단추, 초점, 선택(EM_SETSEL, EM_EXSETSEL) 뒤에는 고른 곳이 달라졌을 수 있다
            if (m.Msg >= 0x100 && m.Msg <= 0x10F || m.Msg >= 0x201 && m.Msg <= 0x206 || m.Msg == 7 || m.Msg == 0xB1 || m.Msg == 0x437) NoteCaret();
            if (styling) return;
            if (loose && !settle.Enabled) settle.Start(); // 글이 안 바뀌었어도 보이게 한 기호는 다시 숨긴다
            if (m.Msg == 0x100 || m.Msg == 0xB1 || m.Msg == 0x437) { if (MouseButtons == MouseButtons.None) Follow(m.Msg == 0x100); }
            // 마우스로 누른 줄은 조금 뒤에 보인다. 바로 보이면 글이 밀려 두 번 누르기와 끌어 고르기가 다른 글자에 걸린다
            else if ((m.Msg == 0x202 || m.Msg == 7) && Veiled) { settle.Stop(); settle.Start(); }
        }
    }
}
