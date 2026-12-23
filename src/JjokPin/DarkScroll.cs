using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace JjokPin
{
    /// <summary>
    /// 어두운 테마의 스크롤 막대. 시스템 막대는 윈도우 버전에 따라 흰색으로 남으므로, 같은 자리에 겹쳐 직접 그린다.
    /// 시스템 막대는 밑에서 그대로 일하고, 이것은 그 값을 읽어 보여 주고 누른 것을 전해 준다. 밝은 테마와 고대비에서는 숨는다.
    /// </summary>
    sealed class DarkScroll : Control
    {
        [StructLayout(LayoutKind.Sequential)]
        struct ScrollInfo { public int cbSize, fMask, nMin, nMax, nPage, nPos, nTrackPos; }

        [DllImport("user32.dll")] static extern bool GetScrollInfo(IntPtr hWnd, int bar, ref ScrollInfo info);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr hWnd, int index);
        [DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        /// <summary>대상이 다시 그려지거나 크기가 바뀔 때를 엿듣는다. 목록 상자에는 스크롤 이벤트가 없다.</summary>
        sealed class Spy : NativeWindow
        {
            public Action Changed;

            protected override void WndProc(ref Message m)
            {
                base.WndProc(ref m);
                if (m.Msg == 0xF || m.Msg == 0x85 || m.Msg == 0x7D || m.Msg == 0x47) Changed(); // WM_PAINT, WM_NCPAINT, WM_STYLECHANGED, WM_WINDOWPOSCHANGED
            }
        }

        readonly Control target;
        readonly Action<int> scrollTo;
        readonly Spy spy = new Spy();
        ScrollInfo info;
        bool hover;
        int grab = -1; // 손잡이를 잡은 자리(손잡이 위끝에서)

        /// <param name="scrollTo">스크롤 값(GetScrollInfo 의 nPos)으로 옮긴다.</param>
        public DarkScroll(Control target, Action<int> scrollTo)
        {
            this.target = target;
            this.scrollTo = scrollTo;
            SetStyle(ControlStyles.Selectable, false); // 눌러도 글 상자의 초점을 빼앗지 않는다
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
            TabStop = false;
            Visible = false;
            AccessibleRole = AccessibleRole.None; // 화면 낭독기에는 밑의 시스템 막대가 있다
            spy.Changed = Sync;
            target.HandleCreated += (s, e) => spy.AssignHandle(target.Handle);
            target.HandleDestroyed += (s, e) => spy.ReleaseHandle();
            target.VisibleChanged += (s, e) => Sync();
            target.Parent.Controls.Add(this);
            BringToFront();
            if (target.IsHandleCreated) spy.AssignHandle(target.Handle);
        }

        /// <summary>시스템 막대의 자리와 값에 맞춘다.</summary>
        public void Sync()
        {
            if (IsDisposed || target.IsDisposed || !target.IsHandleCreated) return;
            var show = Theme.Dark && !SystemInformation.HighContrast && target.Visible && (GetWindowLong(target.Handle, -16) & 0x200000) != 0; // WS_VSCROLL
            if (show)
            {
                var width = SystemInformation.VerticalScrollBarWidth;
                var place = new Rectangle(target.Right - width, target.Top, width, target.Height);
                if (Bounds != place) Bounds = place;
                if (BackColor != target.BackColor) BackColor = target.BackColor;
                var now = Read();
                if (now.nMax != info.nMax || now.nPage != info.nPage || now.nPos != info.nPos || now.nMin != info.nMin) { info = now; Invalidate(); }
            }
            if (Visible != show) Visible = show;
        }

        ScrollInfo Read()
        {
            var now = new ScrollInfo { fMask = 0x17 }; // SIF_ALL
            now.cbSize = Marshal.SizeOf(typeof(ScrollInfo));
            GetScrollInfo(target.Handle, 1, ref now); // SB_VERT
            return now;
        }

        int Last => Math.Max(info.nMin, info.nMax - Math.Max(1, info.nPage) + 1);

        Rectangle Thumb()
        {
            var range = Math.Max(1L, (long)info.nMax - info.nMin + 1);
            var size = Math.Min(Height, Math.Max(Menus.S(28), (int)((long)Height * info.nPage / range)));
            var top = Last == info.nMin ? 0 : (int)((long)(Height - size) * (Math.Min(info.nPos, Last) - info.nMin) / (Last - info.nMin));
            return new Rectangle(0, top, Width, size);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var thumb = Thumb();
            var gap = Math.Max(2, Width / 4);
            thumb.Inflate(-gap, -2);
            if (thumb.Width < 2 || thumb.Height < 2) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var brush = new SolidBrush(Color.FromArgb(hover || grab >= 0 ? 170 : 110, Theme.Rgb(Theme.P.Muted))))
            using (var path = Shapes.Rounded(thumb, Math.Max(1f, thumb.Width / 2f - 0.5f)))
                e.Graphics.FillPath(brush, path);
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            var thumb = Thumb();
            if (thumb.Contains(e.Location)) { grab = e.Y - thumb.Top; Invalidate(); return; }
            SendMessage(target.Handle, 0x115, (IntPtr)(e.Y < thumb.Top ? 2 : 3), IntPtr.Zero); // WM_VSCROLL: 한 쪽씩
            Sync();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (grab < 0) return;
            var room = Height - Thumb().Height;
            if (room <= 0) return;
            var top = Math.Max(0, Math.Min(room, e.Y - grab));
            scrollTo(info.nMin + (int)((long)top * (Last - info.nMin) / room));
            Sync();
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); grab = -1; Invalidate(); }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x20A && target.IsHandleCreated) { SendMessage(target.Handle, m.Msg, m.WParam, m.LParam); return; } // 막대 위에서 굴린 휠
            base.WndProc(ref m);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) spy.ReleaseHandle();
            base.Dispose(disposing);
        }
    }
}
