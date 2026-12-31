using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using JjokPin.Core;

namespace JjokPin
{
    sealed class NoteForm : Form
    {
        readonly TrayApp app;
        public Note Note { get; }
        readonly NoteEditor box;
        readonly DarkScroll scroll;
        readonly PassThroughPanel header, body;
        readonly LockPanel locked = new LockPanel { Dock = DockStyle.Fill, Visible = false };
        readonly System.Diagnostics.Stopwatch sinceUse = System.Diagnostics.Stopwatch.StartNew();
        readonly GlyphButton pin, more, close;
        string family;
        ContextMenuStrip palette;
        Action showLockItems;
        Font titleFont;
        readonly float scale;
        Size opened; // 처음 띄운 크기. 사용자가 크기를 바꾸면 비운다
        readonly Font headerFont = new Font("Malgun Gothic", 9f);
        readonly ContextMenuStrip menu = new ContextMenuStrip(), edit = new ContextMenuStrip();
        readonly ToolTip tips = new ToolTip();
        readonly Timer saveTimer = new Timer { Interval = 1000 };
        readonly Timer zooming = new Timer { Interval = 1500 }; // 글자 크기를 바꾼 뒤 좁은 메모에서도 잠깐 보인다
        readonly Timer fading = new Timer { Interval = 1500 };  // 투명도를 바꾼 뒤 잠깐 보인다
        int turned; // Shift+휠이 한 칸(120)이 되기 전까지 구른 만큼. 터치패드는 조금씩 나누어 보낸다
        string heading = ""; // 위쪽 바의 제목
        bool ready, discarded, dirty, swapping;
        Font font;

        public NoteForm(TrayApp app, Note note)
        {
            this.app = app;
            Note = note;
            draft = new NoteDraft(note, app.Shut);
            var meta = note.Meta;

            using (var g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.None; // 크기는 아래에서 배율을 곱해 직접 정한다
            FormBorderStyle = FormBorderStyle.None;
            MaximizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            MinimumSize = new Size(Px(NoteMeta.MinWidth), Px(NoteMeta.MinHeight)); // 단추도 배율만큼 커진다
            Icon = app.AppIcon;

            box = new NoteEditor { Dock = DockStyle.Fill, Text = note.Text.Replace("\r\n", "\n"), ReadOnly = note.ReadOnly };
            header = new PassThroughPanel { Dock = DockStyle.Top, Height = Px(40) };
            body = new PassThroughPanel { Dock = DockStyle.Fill, Padding = new Padding(Px(21), Px(16), Px(10), Px(8)) };
            GlyphButton AddButton(Glyph glyph, string tip, Action click)
            {
                var b = new GlyphButton(glyph, tip) { Size = new Size(Px(30), Px(28)) };
                b.Click += (s, e) => { click(); if (!IsDisposed && Visible && !menu.Visible) FocusContent(); };
                tips.SetToolTip(b, tip);
                header.Controls.Add(b);
                return b;
            }
            pin = AddButton(Glyph.Pin, "항상 위에 고정", () => SetTopMost(!Note.Meta.TopMost));
            more = AddButton(Glyph.More, "메뉴 (F10): 새 메모, 제목, 고정, 색, 투명도, 글자 크기, 삭제", () => { FocusContent(); ShowMenu(); }); // 메뉴를 띄운 뒤에 초점을 옮기면 메모 창이 메뉴를 가린다
            close = AddButton(Glyph.Close, "숨기기 (삭제하지 않음)", HideNote);
            header.Resize += (s, e) => PlaceButtons();
            header.Paint += (s, e) =>
            {
                var left = Px(16);
                // 좁은 메모에서는 "읽기 전용 파일이…" 처럼 잘리지 않게 짧은 말로 바꾼다
                var captions = Note.ReadOnly ? new[] { "글자 형식을 몰라 고칠 수 없음", "읽기 전용" }
                    : Note.Unwritable ? new[] { "읽기 전용 파일이라 저장 안 됨", "저장 안 됨" } : null;
                Func<string, int> wide = text => TextRenderer.MeasureText(e.Graphics, text, headerFont, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width;
                // 점 때문에 짧은 알림도 못 들어가면 알림이 먼저다
                var crowded = captions != null && wide(captions[1]) > pin.Left - left - Px(15);
                if (header.Tag is Color dot && !crowded) // 어두운 테마: 바탕이 같으므로 작은 점으로 메모 색을 알린다
                {
                    e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    var circle = new Rectangle(left, (header.Height - Px(9)) / 2, Px(9), Px(9));
                    using (var brush = new SolidBrush(dot)) e.Graphics.FillEllipse(brush, circle);
                    using (var edge = new Pen(Theme.Rgb(0x1E2A44), Px(1))) e.Graphics.DrawEllipse(edge, circle);
                    left += Px(15);
                }
                const TextFormatFlags flags = TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix;
                var room = new Rectangle(left, 0, Math.Max(0, pin.Left - left), header.Height - 1);
                if (fading.Enabled)
                {
                    TextRenderer.DrawText(e.Graphics, "투명도 " + Percent, headerFont, room, pin.Soft, flags);
                    return;
                }
                if (captions == null)
                {
                    // 제목 · 글자 크기. 좁아서 제목이 거의 안 남으면 제목만 두고, 글자 크기는 바꿀 때 잠깐 보인다
                    var zoom = NoteMeta.Zoom(Note.Meta.FontSize, app.NormalFont) + "%";
                    int full = wide(heading), tail = wide(" · " + zoom), shown = Math.Min(full, room.Width - tail);
                    var both = shown >= Math.Min(full, Px(40));
                    var name = both ? heading : zooming.Enabled ? zoom : heading;
                    TextRenderer.DrawText(e.Graphics, name, headerFont, new Rectangle(room.X, 0, both ? shown : room.Width, room.Height), pin.Soft, flags);
                    if (both) TextRenderer.DrawText(e.Graphics, " · " + zoom, headerFont, new Rectangle(room.X + shown, 0, tail, room.Height), pin.Soft, flags & ~TextFormatFlags.EndEllipsis);
                    return;
                }
                foreach (var caption in captions)
                {
                    if (wide(caption) > room.Width) continue;
                    TextRenderer.DrawText(e.Graphics, caption, headerFont, room, pin.Soft, flags);
                    break;
                }
            };

            header.Paint += (s, e) =>
            {
                using (var line = new Pen(Color.FromArgb(23, 0x39, 0x44, 0x54))) e.Graphics.DrawLine(line, 0, header.Height - 1, header.Width, header.Height - 1);
            };

            body.Controls.Add(box);
            body.Controls.Add(locked);
            scroll = new DarkScroll(box, box.ScrollTo);
            locked.Click += (s, e) => app.UnlockNote(this);
            Controls.Add(body);
            Controls.Add(header);
            BuildMenu();

            // 화면 배율 적용을 먼저 끝낸 뒤 저장된 크기(실제 픽셀)를 넣어야 켤 때마다 커지지 않는다
            ResumeLayout(false);
            PerformLayout();
            PlaceButtons();
            var fit = FirstBounds(meta, (int)Math.Round(scale * 96));
            Bounds = new Rectangle(fit.X, fit.Y, fit.Width, fit.Height);
            opened = Size;
            ApplyLook();
            ShowContent();

            saveTimer.Tick += (s, e) => Save();
            zooming.Tick += (s, e) => { zooming.Stop(); header.Invalidate(); };
            fading.Tick += (s, e) => { fading.Stop(); header.Invalidate(); };
            box.TextChanged += (s, e) =>
            {
                sinceUse.Restart();
                TakeText();
            };
            box.KeyDown += (s, e) => sinceUse.Restart();
            box.MouseDown += (s, e) => sinceUse.Restart();
            box.MouseWheel += (s, e) => sinceUse.Restart();
            Activated += (s, e) => { sinceUse.Restart(); if (!app.AppLocked) app.Front = this; }; // 잠그며 감출 때 다음 창이 켜지는 것은 쓴 것이 아니다
            box.MouseWheel += OnWheel;
            ResizeEnd += (s, e) => { RememberBounds(); Touch(); };
            Move += (s, e) => { if (ready) { RememberBounds(); Touch(); } };
            SizeChanged += (s, e) => { if (ready) { RememberBounds(); Touch(); } };
            Deactivate += (s, e) => { if (dirty) Save(); };
            Shown += (s, e) => { opened = Size; ready = true; }; // 창이 생길 때 윈도우가 크기를 조금 바꿀 수 있다
        }

        int Px(int value) => (int)Math.Round(value * scale);

        void PlaceButtons()
        {
            var right = 21; // 단추 가운데가 오른쪽 끝에서 떨어진 거리(100% 기준 픽셀)
            foreach (var b in new[] { close, more, pin })
            {
                b.Location = new Point(header.Width - Px(right) - b.Width / 2, Px(6));
                right += 35;
            }
        }

        void ShowMenu()
        {
            // 보통 메모는 오른쪽에 77px 만 겹치고, 600px 이상 큰 메모에서는 안쪽에 더 들어온다
            var at = Width >= Px(600) ? new Point(Width - Px(186), Px(59)) : new Point(Width - Px(77), Px(50));
            showLockItems();
            Menus.Refit(menu);
            menu.Show(this, at);
        }

        // 위쪽 바를 오른쪽 클릭하면 색 견본만 바로 연다
        void ShowPalette() => palette.Show(this, new Point(Width - Px(194), Px(47)));

        // 단추는 Tab 으로 갈 수 없으므로 메뉴는 F10 으로도 연다(Tab 은 글에 쓴다)
        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData != Keys.F10) return base.ProcessCmdKey(ref msg, keyData);
            ShowMenu();
            if (menu.Items.Count > 0) menu.Items[0].Select();
            return true;
        }

        // 테두리 없는 창의 그림자
        protected override CreateParams CreateParams
        {
            get { var p = base.CreateParams; p.ClassStyle |= 0x20000; if (Note?.Meta.TopMost == true) p.ExStyle |= 8; return p; } // 그림자, 항상 위(WS_EX_TOPMOST)
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Desktop.HideFromCapture(this, app.HideLocked && Note.Encrypted && !Note.Sealed);
            Shapes.Round(this, Px(8));
        }

        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (IsHandleCreated) Shapes.Round(this, Px(8));
        }

        // 테두리가 없으므로 끌어 옮기기(위쪽 바)와 크기 바꾸기(가장자리)를 직접 알려 준다
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0xA3) // 위쪽 바를 두 번 누르면 최대화하지 않고 제목을 바꾼다
            {
                if ((int)m.WParam == 2) BeginInvoke((Action)(() => app.AskTitle(this))); // HTCAPTION
                return;
            }
            if (m.Msg == 0x46 && app.AppLocked) // WM_WINDOWPOSCHANGING
            {
                var at = 2 * IntPtr.Size + 16; // WINDOWPOS 의 flags 자리
                var flags = System.Runtime.InteropServices.Marshal.ReadInt32(m.LParam, at);
                flags &= ~0x40; // 다른 프로그램이 창을 켜라고 해도 켜지 않는다(SWP_SHOWWINDOW 를 뺀다)
                System.Runtime.InteropServices.Marshal.WriteInt32(m.LParam, at, flags);
            }
            if (m.Msg == 0xA4) return; // 위쪽 바 오른쪽 단추: 창 시스템 메뉴 대신 색 견본
            if (m.Msg == 0xA5) { BeginInvoke((Action)ShowPalette); return; }
            base.WndProc(ref m);
            if (m.Msg != 0x84 || header == null) return;
            var raw = unchecked((int)m.LParam.ToInt64());
            var p = PointToClient(new Point((short)(raw & 0xFFFF), (short)(raw >> 16)));
            var grip = Px(5);
            int col = p.X < grip ? 0 : p.X >= ClientSize.Width - grip ? 2 : 1;
            int row = p.Y < grip ? 0 : p.Y >= ClientSize.Height - grip ? 2 : 1;
            var hit = new[,] { { 13, 12, 14 }, { 10, 0, 11 }, { 16, 15, 17 } }[row, col];
            if (hit == 0) hit = p.Y < header.Height ? 2 : 1; // HTCAPTION : HTCLIENT
            m.Result = (IntPtr)hit;
        }

        // 처음 띄울 때: 그사이 화면 배율이 바뀌었으면 크기를 맞추고, 커진 메모가 화면 밖으로 나가지 않게 한다
        static Box FirstBounds(NoteMeta m, int dpi)
        {
            int width = m.Width, height = m.Height, from = m.Dpi;
            if (!m.FitDpi(dpi)) return FitToScreens(m);
            var fit = FitToScreens(m, Geometry.Refit);
            m.X = fit.X; m.Y = fit.Y;
            if (fit.Width != m.Width || fit.Height != m.Height)
            {
                // 화면보다 커서 줄여 띄운 메모는 원래 크기와 배율을 그대로 둔다. 원래 배율로 돌아가면 제 크기가 되고, 이 배율로 다시 켜면 또 맞춘다
                m.Width = width; m.Height = height; m.Dpi = from;
            }
            return fit;
        }

        static Box FitToScreens(NoteMeta m, Func<Box, IList<Box>, Box> how = null)
        {
            var areas = Screen.AllScreens.OrderByDescending(s => s.Primary)
                .Select(s => new Box(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height)).ToList();
            var p = areas[0];
            var x = m.X == int.MinValue ? p.X + 80 : m.X;
            var y = m.Y == int.MinValue ? p.Y + 80 : m.Y;
            return (how ?? Geometry.Fit)(new Box(x, y, m.Width, m.Height), areas);
        }

        void RememberBounds()
        {
            if (WindowState != FormWindowState.Normal) return;
            Note.Meta.X = Left; Note.Meta.Y = Top;
            if (Size == opened) return; // 크기를 바꿀 때까지 저장된 크기를 그대로 둔다. 배율을 모르는 옛 메모이거나 화면에 맞춰 줄여 띄운 메모일 수 있다
            opened = Size.Empty;
            Note.Meta.Width = Width; Note.Meta.Height = Height; Note.Meta.Dpi = (int)Math.Round(scale * 96);
        }

        void Touch()
        {
            dirty = true;
            saveTimer.Stop();
            saveTimer.Interval = 1000;
            saveTimer.Start();
        }

        public bool Save()
        {
            if (discarded) return true;
            saveTimer.Stop();
            saveTimer.Interval = 1000;
            var unwritable = Note.Unwritable;
            dirty = !app.Save(Note);
            if (Note.Unwritable != unwritable) header.Invalidate(); // 위쪽 바의 "저장 안 됨"
            if (dirty)
            {
                // 잠긴 파일·빠진 USB 처럼 잠깐의 문제일 수 있으니 5초 뒤 다시 저장한다
                saveTimer.Interval = 5000;
                saveTimer.Start();
            }
            return !dirty;
        }

        // ── 잠금 ──

        /// <summary>이 메모를 마지막으로 쓴 뒤 지난 시간.</summary>
        public TimeSpan Idle => sinceUse.Elapsed;

        readonly NoteDraft draft; // 창의 글은 이것을 거쳐서만 메모로 간다

        void TakeText()
        {
            if (swapping) return;
            if (draft.Take(box.Text)) { UpdateTitle(); Touch(); }
            else if (draft.Loaded) return;
            else if (!app.Shut(Note)) ShowContent(); // 창이 옛 글이면 메모의 글로 다시 채운다
            else if (box.TextLength > 0)
            {
                // 글 상자가 막혀 있어 여기로 올 일은 없다. 그래도 들어온 글이 있으면 말없이 버리지 않는다
                ShowContent();
                BeginInvoke((Action)(() => app.Refused(this)));
            }
        }

        /// <summary>메모가 잠겼는지, 풀렸는지에 맞춰 창을 다시 채운다. 실행 취소 기록도 비운다.</summary>
        public void ShowContent()
        {
            draft.Unload();
            var show = !app.Shut(Note);
            var text = show ? Note.Text.Replace("\r\n", "\n") : "";
            if (show != box.Visible || show == box.Closed || locked.Visible == show || box.Text != text)
            {
                var focused = ContainsFocus;
                swapping = true;
                if (box.Text != text) { box.Text = text; box.ClearUndo(); }
                box.Open(show);
                locked.Visible = !show;
                swapping = false;
                sinceUse.Restart();
                if (focused) FocusContent();
            }
            draft.Load(box.Text);
            box.Secret = Note.Encrypted;
            locked.SetTitle(NoteList.Cover(Note), Note.Encrypted ? null : NoteList.UnfinishedNotice);
            Desktop.HideFromCapture(this, app.HideLocked && Note.Encrypted && show);
            UpdateTitle();
        }

        /// <summary>저장한 뒤 글을 창과 메모리에서 지운다. 저장하지 못하면 잠그지 않는다(글을 잃지 않는 것이 먼저다).</summary>
        public void SealNote()
        {
            if (discarded || app.Shut(Note) && !draft.Loaded || !Note.Encrypted && app.Reveal != Reveal.None) return;
            if (draft.Seal(box.Text, Save, app.Vault)) ShowContent();
        }

        public void SetAlias(string alias)
        {
            Note.Meta.Alias = NoteMeta.CleanAlias(alias);
            ShowContent();
            Touch();
        }

        /// <summary>따로 정한 제목. 비우면 첫 줄로 돌아간다.</summary>
        public void SetTitle(string title)
        {
            if (app.Shut(Note)) return;
            Note.Title = NoteMeta.CleanTitle(title);
            UpdateTitle();
            Touch();
        }

        void FocusContent()
        {
            if (app.Shut(Note)) locked.Focus(); else box.Focus();
        }

        public void UpdateTitle()
        {
            Text = NoteList.WindowTitle(Note, app.Reveal);
            var now = NoteList.Heading(Note, app.Shut(Note));
            if (now == heading) return;
            heading = now;
            header.Invalidate();
        }

        public void ApplyLook()
        {
            var color = Note.Meta.Color;
            var high = SystemInformation.HighContrast;
            var back = high ? SystemColors.Window : Theme.Rgb(Theme.Dark ? Theme.P.DarkBody : Palette.NoteBody[color]);
            var bar = high ? SystemColors.Control : Theme.Rgb(Theme.Dark ? Theme.P.DarkBar : Palette.NoteBar[color]);
            var ink = high ? SystemColors.ControlText : Theme.Rgb(Theme.P.Text);
            var soft = high ? SystemColors.ControlText : Theme.Rgb(Theme.P.BarText);
            BackColor = body.BackColor = locked.BackColor = back;
            locked.ForeColor = high ? SystemColors.WindowText : Theme.Rgb(Theme.P.Text);
            box.SetColors(high ? SystemColors.WindowText : Theme.Rgb(Theme.P.Text), back);
            header.BackColor = bar;
            // 어두운 테마에서는 바탕이 같으므로 위쪽 줄로 메모 색을 알아볼 수 있게 한다
            header.Tag = Theme.Dark && !high ? (object)Theme.Rgb(Palette.NoteBody[color]) : null;
            if (font == null || font.Size != Note.Meta.FontSize || family != app.FontFamily)
            {
                var old = font;
                var oldTitle = titleFont;
                family = app.FontFamily;
                font = Fonts.Make(family, Note.Meta.FontSize, false);
                titleFont = Fonts.Make(family, Note.Meta.FontSize * 20f / 17f, true);
                box.SetFonts(font, titleFont, Px((int)Math.Round(Note.Meta.FontSize * 29f / 12.75f)));
                old?.Dispose();
                oldTitle?.Dispose();
            }
            Opacity = Note.Meta.Opacity;
            ShowPin();
            foreach (var b in new[] { pin, more, close }) { b.Ink = ink; b.Soft = soft; b.Invalidate(); }
            Theme.ScrollBars(box);
            scroll.Sync();
            header.Invalidate();
        }

        void ShowPin()
        {
            pin.Active = Note.Meta.TopMost;
            pin.AccessibleName = Note.Meta.TopMost ? "항상 위 고정 해제" : "항상 위에 고정";
            pin.Invalidate();
        }

        /// <param name="all">모두 고정할 때: 창을 활성화하지 않는다. 트레이 메뉴는 부른 쪽이 고친다.</param>
        public void SetTopMost(bool on, bool all = false)
        {
            if (Note.Meta.TopMost == on) return;
            Note.Meta.TopMost = on;
            if (IsHandleCreated) Desktop.OnTop(this, on, !all);
            ShowPin();
            Touch();
            if (!all) app.RefreshStatus();
        }

        void StepFont(int by)
        {
            Note.Meta.FontSize = NoteMeta.StepFont(Note.Meta.FontSize, by, app.NormalFont);
            fading.Stop();
            zooming.Stop();
            zooming.Start();
            ApplyLook();
            Touch();
        }

        void OnWheel(object sender, MouseEventArgs e)
        {
            // Ctrl+Shift+휠은 Ctrl+휠과 같다
            if ((ModifierKeys & Keys.Control) != 0 && e.Delta != 0)
            {
                ((HandledMouseEventArgs)e).Handled = true;
                StepFont(Math.Sign(e.Delta));
                return;
            }
            if ((ModifierKeys & Keys.Shift) == 0) { turned = 0; return; }
            ((HandledMouseEventArgs)e).Handled = true;
            if (Math.Sign(turned) != Math.Sign(e.Delta)) turned = 0;
            turned += e.Delta;
            var by = turned / 120; // 빨리 굴리면 여러 칸이 한 번에 온다
            if (by == 0) return;
            turned -= by * 120;
            SetOpacity(NoteMeta.StepOpacity(Note.Meta.Opacity, by));
            zooming.Stop();
            fading.Stop();
            fading.Start();
            header.Invalidate();
        }

        string Percent => Math.Round(Note.Meta.Opacity * 100) + "%";

        void SetOpacity(double value)
        {
            if (Note.Meta.Opacity == value) return;
            Note.Meta.Opacity = value;
            Opacity = value;
            Touch();
        }

        void BuildMenu()
        {
            var colorName = new MenuValue();
            var acts = new Acts(this, this, null);
            var colors = acts.Colors;
            colors.Tag = colorName;
            palette = new ContextMenuStrip(); // 위쪽 바 오른쪽 클릭으로 바로 여는 같은 견본
            FillColors(palette, null);

            // 하위 메뉴: 주 메뉴 오른쪽에 살짝 겹치고 위에서 50px 아래
            var percent = new MenuValue();
            var opacity = new PlacedMenuItem("투명도", () => new Point(menu.Right - Px(5), menu.Top + Px(50))) { Tag = percent };
            var levels = new[] { 100, 90, 80, 70, 60, 50, 40 };
            var radios = new ToolStripMenuItem[levels.Length];
            for (var i = 0; i < levels.Length; i++)
            {
                var value = levels[i] / 100.0;
                radios[i] = Menus.Item(levels[i] + "%", (s, e) => SetOpacity(value));
                radios[i].Font = Menus.Small;
                radios[i].ImageScaling = ToolStripItemImageScaling.None;
                opacity.DropDownItems.Add(radios[i]);
            }
            Menus.Style((ToolStripDropDownMenu)opacity.DropDown, Px(218), Px(28), images: true, new MenuLayout { Text = 35, Image = 12, Highlight = 6 });
            opacity.DropDownOpening += (s, e) =>
            {
                for (var i = 0; i < levels.Length; i++)
                {
                    var on = levels[i] == (int)Math.Round(Note.Meta.Opacity * 100);
                    SetImage(radios[i], Theme.Radio(Px(12), on));
                    radios[i].Tag = on ? "checked" : null;
                    radios[i].AccessibleName = levels[i] + "%" + (on ? " (선택됨)" : "");
                }
            };

            var top = Menus.Item("항상 위에 고정", (s, e) => SetTopMost(!Note.Meta.TopMost));
            showLockItems = acts.Refresh;

            menu.Items.AddRange(new ToolStripItem[]
            {
                Menus.Item("새 메모", (s, e) => app.NewNote()), acts.Title, new ToolStripSeparator(),
                colors, opacity, new ToolStripSeparator(),
                Menus.Item("글자 크게 (Ctrl+휠)", (s, e) => StepFont(1)),
                Menus.Item("글자 작게", (s, e) => StepFont(-1)),
                top, new ToolStripSeparator(),
                acts.Protect, acts.Unlock, acts.Relock, acts.Alias, acts.Unprotect, new ToolStripSeparator(), acts.Delete,
            });
            Menus.Style(menu, Px(243), Px(30), images: false, new MenuLayout { Text = 25, Mark = 225, Value = 206, Highlight = 6, Line = 12, Separator = 1 });
            menu.Opening += (s, e) =>
            {
                colorName.Text = Palette.ColorNames[Note.Meta.Color];
                percent.Text = Percent;
                colors.AccessibleName = "색, " + colorName.Text;
                opacity.AccessibleName = "투명도, " + percent.Text;
                top.ShortcutKeyDisplayString = Note.Meta.TopMost ? "✓" : null;
                top.AccessibleName = Note.Meta.TopMost ? "항상 위에 고정 (켜짐)" : "항상 위에 고정";
            };

            edit.Items.AddRange(new ToolStripItem[]
            {
                Menus.Item("잘라내기", (s, e) => box.CopyText(true)), Menus.Item("복사", (s, e) => box.CopyText(false)),
                Menus.Item("붙여넣기", (s, e) => box.PastePlain()), Menus.Item("모두 선택", (s, e) => box.SelectAll()),
            });
            Menus.Style(edit, Px(160), Px(28), images: false, new MenuLayout { Text = 22 });
            box.ContextMenuStrip = edit;
        }

        /// <summary>메모 창의 메뉴와 노트 목록의 메뉴가 함께 쓰는 항목. 할 수 있는 때와 하는 일이 같다.</summary>
        sealed class Acts
        {
            public readonly ToolStripMenuItem Colors, Title, Alias, Protect, Unlock, Relock, Unprotect, Delete;
            readonly NoteForm form;

            /// <param name="by">누른 창. 묻는 창이 닫히면 이 창으로 돌아간다.</param>
            /// <param name="after">목록에서 부를 때 끝나고 할 일. 이때는 메모 창을 앞으로 꺼내지 않는다.</param>
            public Acts(NoteForm form, Form by, Action after)
            {
                this.form = form;
                var app = form.app;
                var listed = after != null;
                // 창을 새로 띄우거나 메모를 없애는 항목은 메뉴가 닫힌 뒤에 한다
                ToolStripMenuItem Item(string text, Action act) => Menus.Item(text, (s, e) => by.BeginInvoke((Action)(() => { if (!form.IsDisposed) act(); after?.Invoke(); })));
                Colors = Menus.Item("색");
                form.FillColors((ToolStripDropDownMenu)Colors.DropDown, after);
                Protect = Item("이 메모 잠그기…", () => app.LockNote(form, by));
                Unlock = Item("잠금 풀기…", () => app.UnlockNote(form, listed));
                Relock = Item("이 메모 다시 잠그기", () => app.Relock(form));
                Title = Item("제목 바꾸기…", () => app.AskTitle(form, true)); // 메뉴를 연 사이에 저절로 잠겼으면 까닭을 알린다
                Alias = Item("별명…", () => app.AskAlias(form));
                Unprotect = Item("잠금 없애기…", () => app.UnprotectNote(form));
                Delete = Item("삭제", () => form.AskDelete(by, listed));
            }

            public void Refresh()
            {
                var note = form.Note;
                var app = form.app;
                Protect.Available = !note.Encrypted && app.Vault.Mode != LockMode.All;
                Unlock.Available = app.Shut(note);
                Relock.Available = note.Encrypted && !note.Sealed;
                Relock.Text = app.Vault.Mode == LockMode.All ? "모든 메모 다시 잠그기" : "이 메모 다시 잠그기";
                Alias.Available = note.Encrypted;
                Title.Available = !app.Shut(note);
                Unprotect.Available = note.Encrypted && !note.Sealed && app.Vault.Mode != LockMode.All;
            }
        }

        /// <summary>삭제할지 묻는다. 메모 창에서는 빈 메모를 묻지 않고 지운다. 목록에서는 다른 줄을 고른 것일 수 있어 늘 묻는다. 잠금 메모는 풀려 있어도 제목을 넣지 않는다(화면 캡처에서 가릴 수 없는 창이다).</summary>
        public void AskDelete(Form by, bool always)
        {
            if (app.AppLocked) return;
            if (!always && !app.Shut(Note) && Note.Text.Trim().Length == 0 ||
                Desktop.Message(by, "‘" + NoteList.WindowTitle(Note, app.Reveal) + "’ 메모를 삭제할까요?\n지운 메모는 trash 폴더에 남아요.", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes)
                if (!discarded) app.Delete(this, by);
        }

        /// <summary>노트 목록에서 이 메모의 줄을 오른쪽 클릭했을 때의 메뉴.</summary>
        public ContextMenuStrip ListMenu(Form list, Action after)
        {
            var acts = new Acts(this, list, after);
            acts.Refresh();
            acts.Title.Tag = new MenuValue { Text = "F2" };
            acts.Delete.Tag = new MenuValue { Text = "Delete" };
            acts.Title.AccessibleName = "제목 바꾸기, F2";
            acts.Delete.AccessibleName = "삭제, Delete";
            acts.Colors.Tag = new MenuValue { Text = Palette.ColorNames[Note.Meta.Color] };
            acts.Colors.AccessibleName = "색, " + Palette.ColorNames[Note.Meta.Color];
            var hide = Menus.Item(Note.Meta.Hidden ? "다시 보이기" : "숨기기", (s, e) => list.BeginInvoke((Action)(() =>
            {
                if (IsDisposed) return;
                if (Note.Meta.Hidden) ShowBehind(list); else HideNote();
                after();
            })));
            var row = new ContextMenuStrip();
            row.Items.AddRange(new ToolStripItem[]
            {
                acts.Title, acts.Alias, acts.Colors, new ToolStripSeparator(),
                acts.Protect, acts.Unlock, acts.Relock, new ToolStripSeparator(), hide, acts.Delete,
            });
            Menus.Style(row, Px(243), Px(30), images: false, new MenuLayout { Text = 25, Mark = 225, Value = 206, Highlight = 6, Line = 12, Separator = 1 });
            Menus.Refit(row);
            return row;
        }

        void FillColors(ToolStripDropDownMenu list, Action after)
        {
            list.Items.Add(Menus.Heading("색"));
            var swatches = new ToolStripMenuItem[Palette.ColorNames.Length];
            for (var i = 0; i < swatches.Length; i++)
            {
                var index = i;
                swatches[i] = Menus.Item(Palette.ColorNames[i], (s, e) => { Note.Meta.Color = index; ApplyLook(); Touch(); after?.Invoke(); });
                swatches[i].ImageScaling = ToolStripItemImageScaling.None;
                list.Items.Add(swatches[i]);
            }
            Menus.Style(list, Px(178), Px(31), images: true, new MenuLayout { Text = 50, Heading = 16, Image = 15 });
            list.ImageScalingSize = new Size(Px(25), Px(19));
            list.Opening += (s, e) =>
            {
                for (var i = 0; i < swatches.Length; i++)
                {
                    SetImage(swatches[i], Theme.Swatch(Px(25), Px(19), Palette.NoteBody[i], i == Note.Meta.Color));
                    swatches[i].AccessibleName = Palette.ColorNames[i] + (i == Note.Meta.Color ? " (선택됨)" : "");
                }
            };
        }

        static void SetImage(ToolStripItem item, Image image)
        {
            var old = item.Image;
            item.Image = image;
            old?.Dispose();
        }

        // 쪽핀이 잠긴 동안에는 어느 길로 불러도 창이 뜨지 않는다. 켤 때도 한 번도 보이지 않는다
        protected override void SetVisibleCore(bool value) => base.SetVisibleCore(value && !app.AppLocked);

        /// <summary>쪽핀을 잠글 때. 숨긴 메모로 적지 않으므로 풀면 다시 보인다.</summary>
        public void Cover()
        {
            foreach (var m in new[] { menu, palette, edit }) m.Close();
            tips.Active = false; // 떠 있던 단추 설명은 메모를 감춰도 남는다
            tips.Active = true;
            Hide();
        }

        /// <summary>쪽핀을 풀 때. 숨겨 둔 메모는 숨긴 채로 두고, 자리와 겹친 순서는 그대로다.</summary>
        public void Uncover()
        {
            if (Note.Meta.Hidden) return;
            behind = true;
            try { Show(); } finally { behind = false; }
        }

        bool behind;
        protected override bool ShowWithoutActivation => behind;

        /// <summary>숨긴 메모를 다시 보이되, 지금 쓰는 창(노트 목록)을 앞에 둔다.</summary>
        void ShowBehind(Form front)
        {
            Place();
            behind = true;
            try { Show(); } finally { behind = false; }
            front.BringToFront();
        }

        public void BringUp()
        {
            Place();
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
            FocusContent();
        }

        void Place()
        {
            if (Note.Meta.Hidden) { Note.Meta.Hidden = false; Touch(); app.RefreshStatus(); }
            var fit = FitToScreens(new NoteMeta { X = Note.Meta.X, Y = Note.Meta.Y, Width = Width, Height = Height }); // 저장된 크기는 화면보다 클 수 있다
            if (Size == opened) opened = new Size(fit.Width, fit.Height);
            Bounds = new Rectangle(fit.X, fit.Y, fit.Width, fit.Height);
        }

        public void HideNote()
        {
            Note.Meta.Hidden = true;
            app.RefreshStatus();
            Hide();
            Save();
            // 전체 잠금에서는 목록에서 찾아 다시 보일 수 있게 풀어 둔다
            if (app.Vault.Mode != LockMode.All) SealNote();
        }

        /// <summary>삭제했거나 프로그램을 끝낼 때: 더 저장하지 않고 닫는다.</summary>
        public void Discard()
        {
            discarded = true;
            saveTimer.Dispose();
            zooming.Dispose();
            fading.Dispose();
            menu.Dispose();
            palette.Dispose();
            edit.Dispose(); // 남겨 두면 Menus 의 목록이 이 메뉴를, 메뉴가 지운 메모의 창을 계속 붙잡는다
            tips.Dispose();
            Close();
            Dispose();
            font?.Dispose();
            titleFont?.Dispose();
            headerFont.Dispose();
        }

        // 닫기(X)와 외부의 닫기 요청은 삭제가 아니라 숨김. 윈도우 종료 때만 저장하고 닫히게 둔다
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!discarded)
            {
                if (e.CloseReason == CloseReason.WindowsShutDown) Save();
                else { e.Cancel = true; HideNote(); }
            }
            base.OnFormClosing(e);
        }
    }
}
