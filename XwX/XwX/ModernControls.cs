using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    // =====================================================================
    //  Кнопка без системных рамок: скруглённая, с hover/pressed
    // =====================================================================
    public enum ButtonIcon { None, Key, Plus }

    public class ModernButton : Button
    {
        private bool _hover, _down;
        private ButtonIcon _icon = ButtonIcon.None;

        /// <summary>Иконка слева от текста (рисуется векторно).</summary>
        public ButtonIcon Icon { get { return _icon; } set { _icon = value; Invalidate(); } }

        public ModernButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
        }

        // кнопка по умолчанию (AcceptButton) не рисует белую рамку
        public override void NotifyDefault(bool value) { base.NotifyDefault(false); }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { _down = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color outer = Theme.EffectiveBack(this);
            g.Clear(outer);

            Color fill = BackColor;
            if (!Enabled) fill = Theme.Lerp(BackColor, outer, 0.6f);
            else if (_down) fill = Theme.Lerp(FlatAppearance.MouseOverBackColor, Color.Black, 0.15f);
            else if (_hover) fill = FlatAppearance.MouseOverBackColor;

            float r = Math.Min(8f, Height / 2f - 1f);
            using (var path = Theme.RoundRect(0.5f, 0.5f, Width - 1f, Height - 1f, r))
            using (var br = new SolidBrush(fill))
                g.FillPath(br, path);

            // только при навигации с клавиатуры — тонкая акцентная обводка
            if (Focused && ShowFocusCues)
                using (var path = Theme.RoundRect(1.5f, 1.5f, Width - 3f, Height - 3f, r))
                using (var pen = new Pen(Color.FromArgb(160, Theme.Accent), 1.5f))
                    g.DrawPath(pen, path);

            Color fore = Enabled ? ForeColor : Theme.Lerp(ForeColor, fill, 0.5f);
            if (_icon == ButtonIcon.Plus && string.IsNullOrEmpty(Text))
            {
                // компактная кнопка только с иконкой «+»
                float pcx = Width / 2f, pcy = Height / 2f;
                using (var pen = new Pen(fore, 2.4f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                {
                    g.DrawLine(pen, pcx - 6.5f, pcy, pcx + 6.5f, pcy);
                    g.DrawLine(pen, pcx, pcy - 6.5f, pcx, pcy + 6.5f);
                }
                return;
            }

            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis |
                        TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
            Rectangle tr = ClientRectangle;
            if (_icon != ButtonIcon.Key)
                flags |= TextFormatFlags.HorizontalCenter;
            else
            {
                const int isz = 18, gap = 8;
                int tw = TextRenderer.MeasureText(g, Text, Font).Width;
                int x0 = Math.Max(10, (Width - (isz + gap + tw)) / 2);
                Glyphs.Key(g, x0, (Height - isz) / 2f, isz, fore, 1.9f);
                tr = new Rectangle(x0 + isz + gap, 0, Math.Max(10, Width - (x0 + isz + gap) - 8), Height);
                flags |= TextFormatFlags.Left;
            }
            TextRenderer.DrawText(g, Text, Font, tr, fore, flags);
        }
    }

    // =====================================================================
    //  Кастомное поле ввода: скруглённые углы, плавная подсветка при фокусе,
    //  иконка слева, нормальный (светлый) плейсхолдер, внутренние отступы.
    //  API совместим с TextBox: Text, ReadOnly, MaxLength, UseSystemPasswordChar,
    //  TextAlign, Clear(), SelectAll(), Focus(), события TextChanged/KeyDown/KeyPress/Leave.
    // =====================================================================
    public enum FieldIcon { None, User, Lock, Search, Mail, Message }

    /// <summary>Внутренний TextBox, который сам рисует плейсхолдер нужным цветом.</summary>
    public class CueTextBox : TextBox
    {
        public string Cue = "";
        public Color CueColor = Color.Gray;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == 0x000F && Text.Length == 0 && !string.IsNullOrEmpty(Cue))   // WM_PAINT
            {
                using (var g = Graphics.FromHwnd(Handle))
                    TextRenderer.DrawText(g, Cue, Font, new Point(1, 0), CueColor, BackColor,
                        TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            }
        }
    }

    public class ModernTextBox : Panel
    {
        private readonly CueTextBox _tb = new CueTextBox();
        private readonly Timer _anim = new Timer { Interval = 15 };
        private float _focusT;
        private FieldIcon _icon = FieldIcon.None;
        private int _rightReserve;
        private bool _multiline, _display;

        public ModernTextBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(240, 42);
            Padding = new Padding(14, 0, 12, 0);       // внутренние отступы
            Font = new Font("Segoe UI", 11f);
            Cursor = Cursors.IBeam;

            _tb.BorderStyle = BorderStyle.None;
            _tb.Font = Font;
            _tb.TextChanged += (s, e) => { _tb.Invalidate(); OnTextChanged(e); };
            _tb.GotFocus += (s, e) => _anim.Start();
            _tb.LostFocus += (s, e) => _anim.Start();
            Controls.Add(_tb);

            _anim.Tick += (s, e) =>
            {
                float goal = _tb.Focused ? 1f : 0f;
                float d = goal - _focusT;
                if (Math.Abs(d) < 0.04f) { _focusT = goal; _anim.Stop(); }
                else _focusT += d * 0.35f;
                Invalidate();
            };

            ApplyColors();
            LayoutInner();
        }

        // ---------- API, совместимое с TextBox ----------
        public override string Text
        {
            get { return _tb.Text; }
            set { _tb.Text = _multiline && value != null ? value.Replace("\r\n", "\n").Replace("\n", "\r\n") : value; }
        }
        public bool ReadOnly { get { return _tb.ReadOnly; } set { _tb.ReadOnly = value; ApplyColors(); } }
        public int MaxLength { get { return _tb.MaxLength; } set { _tb.MaxLength = value; } }
        public bool UseSystemPasswordChar { get { return _tb.UseSystemPasswordChar; } set { _tb.UseSystemPasswordChar = value; } }
        public HorizontalAlignment TextAlign { get { return _tb.TextAlign; } set { _tb.TextAlign = value; } }
        public string Placeholder { get { return _tb.Cue; } set { _tb.Cue = value ?? ""; _tb.Invalidate(); } }
        public FieldIcon Icon { get { return _icon; } set { _icon = value; LayoutInner(); Invalidate(); } }

        /// <summary>Многострочное поле (описание): перенос слов, вертикальная прокрутка. Высоту задаёт Height.</summary>
        public bool Multiline
        {
            get { return _multiline; }
            set
            {
                _multiline = value;
                _tb.Multiline = value;
                _tb.WordWrap = value;
                _tb.AcceptsReturn = value;
                _tb.ScrollBars = value ? ScrollBars.Vertical : ScrollBars.None;
                LayoutInner();
                Invalidate();
            }
        }

        /// <summary>true — ReadOnly-поле выглядит как обычное (читаемый текст), а не как серое неактивное.</summary>
        public bool ReadOnlyKeepsStyle { get { return _display; } set { _display = value; ApplyColors(); } }

        public void Clear() { _tb.Clear(); }
        public void SelectAll() { _tb.SelectAll(); }
        public new bool Focus() { return _tb.Focus(); }

        public new event KeyPressEventHandler KeyPress { add { _tb.KeyPress += value; } remove { _tb.KeyPress -= value; } }
        public new event KeyEventHandler KeyDown { add { _tb.KeyDown += value; } remove { _tb.KeyDown -= value; } }
        public new event EventHandler Leave { add { _tb.Leave += value; } remove { _tb.Leave -= value; } }

        // ---------- тема ----------
        private bool Active { get { return Enabled && (!_tb.ReadOnly || _display); } }
        private Color FieldColor { get { return Active ? Theme.InputBg : Theme.Bg; } }

        public void ApplyColors()
        {
            _tb.BackColor = FieldColor;
            _tb.ForeColor = Active ? Theme.Text : Theme.Muted;
            _tb.CueColor = Theme.PlaceholderColor;
            Invalidate();
        }

        // ---------- раскладка ----------
        /// <summary>Внутренний TextBox (для наследников).</summary>
        protected CueTextBox Inner { get { return _tb; } }

        /// <summary>Место справа, зарезервированное под элементы наследника (например, стрелки).</summary>
        protected int RightReserve
        {
            get { return _rightReserve; }
            set { _rightReserve = value; LayoutInner(); }
        }

        protected virtual void PaintExtra(Graphics g) { }

        protected void LayoutInner()
        {
            if (_tb == null) return;
            int left = _icon == FieldIcon.None ? Padding.Left : 12 + 16 + 10;
            int w = Math.Max(10, Width - left - Padding.Right - _rightReserve);
            if (_multiline)
            {
                _tb.SetBounds(left, 10, w, Math.Max(20, Height - 20));
                return;
            }
            int h = _tb.PreferredHeight;
            _tb.SetBounds(left, Math.Max(0, (Height - h) / 2), w, h);
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); LayoutInner(); }
        protected override void OnPaddingChanged(EventArgs e) { base.OnPaddingChanged(e); LayoutInner(); }
        protected override void OnFontChanged(EventArgs e) { base.OnFontChanged(e); if (_tb != null) { _tb.Font = Font; LayoutInner(); } }
        protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); ApplyColors(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); _tb.Focus(); }

        // ---------- отрисовка ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(this));

            using (var path = Theme.RoundRect(2.5f, 2.5f, Width - 6f, Height - 6f, 9f))
            {
                if (_focusT > 0.01f)       // мягкое свечение
                    using (var glow = new Pen(Color.FromArgb((int)(70 * _focusT), Theme.Accent), 4f))
                        g.DrawPath(glow, path);

                using (var br = new SolidBrush(FieldColor))
                    g.FillPath(br, path);

                using (var pen = new Pen(Theme.Lerp(Theme.InputBorder, Theme.Accent, _focusT), 1.25f))
                    g.DrawPath(pen, path);
            }

            if (_icon != FieldIcon.None)
                DrawIcon(g, _icon, 12f, _multiline ? 14f : (Height - 16f) / 2f, Theme.Lerp(Theme.Muted, Theme.Accent, _focusT));

            PaintExtra(g);
        }

        private static void DrawIcon(Graphics g, FieldIcon kind, float x, float y, Color color)
        {
            using (var pen = new Pen(color, 1.6f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (kind)
                {
                    case FieldIcon.User:
                        g.DrawEllipse(pen, x + 4.5f, y + 0.5f, 7f, 7f);
                        g.DrawArc(pen, x + 1.5f, y + 9f, 13f, 12f, 180, 180);
                        break;
                    case FieldIcon.Lock:
                        using (var body = Theme.RoundRect(x + 2f, y + 7f, 12f, 8f, 2f))
                            g.DrawPath(pen, body);
                        g.DrawArc(pen, x + 4.5f, y + 1f, 7f, 9f, 180, 180);
                        break;
                    case FieldIcon.Search:
                        g.DrawEllipse(pen, x + 1f, y + 1f, 9f, 9f);
                        g.DrawLine(pen, x + 9f, y + 9f, x + 14.5f, y + 14.5f);
                        break;
                    case FieldIcon.Mail:
                        g.DrawRectangle(pen, x + 1f, y + 3f, 14f, 10f);
                        g.DrawLines(pen, new[] { new PointF(x + 1f, y + 3f), new PointF(x + 8f, y + 9f), new PointF(x + 15f, y + 3f) });
                        break;
                    case FieldIcon.Message:
                        using (var bubble = Theme.RoundRect(x + 1f, y + 2f, 14f, 9f, 3f))
                            g.DrawPath(pen, bubble);
                        g.DrawLines(pen, new[] { new PointF(x + 5f, y + 11f), new PointF(x + 5f, y + 14.5f), new PointF(x + 8.5f, y + 11f) });
                        break;
                }
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }
}
