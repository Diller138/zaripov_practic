using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.Windows.Forms;

namespace GameAccountRental
{
    // =====================================================================
    //  ComboBox в стиле ModernTextBox: скруглённая плоская «плашка»,
    //  аккуратная стрелка-шеврон, подсветка рамки при фокусе/наведении.
    //  Работает и в режиме DropDownList, и в режиме DropDown (с вводом текста).
    // =====================================================================
    public class ModernComboBox : ComboBox
    {
        private bool _hover;

        public ModernComboBox()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            DrawMode = DrawMode.OwnerDrawFixed;
            DropDownStyle = ComboBoxStyle.DropDownList;
            FlatStyle = FlatStyle.Flat;
            ItemHeight = 34;
            Font = new Font("Segoe UI", 11f);
            BackColor = Theme.InputBg;
            ForeColor = Theme.Text;
        }

        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
        protected override void OnDropDown(EventArgs e) { Invalidate(); base.OnDropDown(e); }
        protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
        protected override void OnSelectedIndexChanged(EventArgs e) { Invalidate(); base.OnSelectedIndexChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(this));

            bool active = Focused || DroppedDown;
            Color field = Enabled ? Theme.InputBg : Theme.Bg;
            float t = active ? 1f : (_hover ? 0.35f : 0f);

            using (var path = Theme.RoundRect(1f, 1f, Width - 3f, Height - 3f, 9f))
            {
                using (var br = new SolidBrush(field)) g.FillPath(br, path);
                using (var pen = new Pen(Theme.Lerp(Theme.InputBorder, Theme.Accent, t), 1.25f)) g.DrawPath(pen, path);
            }

            // в режиме DropDown текст рисует встроенное поле ввода
            if (DropDownStyle == ComboBoxStyle.DropDownList)
            {
                string text = SelectedIndex >= 0 ? GetItemText(SelectedItem) : Text;
                TextRenderer.DrawText(g, text, Font, new Rectangle(14, 0, Math.Max(10, Width - 14 - 34), Height),
                    Enabled ? Theme.Text : Theme.Muted,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
            }

            // стрелка-шеврон
            float cx = Width - 20f, cy = Height / 2f;
            using (var pen = new Pen(Theme.Lerp(Theme.Muted, Theme.Accent, active ? 1f : 0f), 1.8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - 4.5f, cy - 2f), new PointF(cx, cy + 3f), new PointF(cx + 4.5f, cy - 2f) });
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || (e.State & DrawItemState.ComboBoxEdit) != 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var br = new SolidBrush(sel ? Theme.GridSelection : Theme.InputBg))
                e.Graphics.FillRectangle(br, e.Bounds);
            TextRenderer.DrawText(e.Graphics, GetItemText(Items[e.Index]), Font,
                new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 16, e.Bounds.Height),
                Theme.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    // =====================================================================
    //  Числовое поле: ModernTextBox + компактные стрелки ▲▼ справа.
    //  API как у NumericUpDown: Value, Minimum, Maximum, Increment,
    //  DecimalPlaces, ThousandsSeparator, ValueChanged.
    // =====================================================================
    public class ModernNumeric : ModernTextBox
    {
        private decimal _value, _min = 0m, _max = 100m, _inc = 1m;
        private int _dec;
        private bool _thousands, _dirty, _setting;
        private int _hot, _dir;
        private readonly Timer _rep = new Timer { Interval = 400 };

        public event EventHandler ValueChanged;

        public ModernNumeric()
        {
            RightReserve = 34;
            Inner.TextChanged += (s, e) => { if (!_setting) _dirty = true; };
            Inner.Leave += (s, e) => Commit();
            Inner.KeyDown += InnerKeyDown;
            Inner.KeyPress += InnerKeyPress;
            Inner.MouseWheel += (s, e) =>
            {
                if (!Inner.Focused) return;
                Step(e.Delta > 0 ? 1 : -1);
                var h = e as HandledMouseEventArgs;
                if (h != null) h.Handled = true;
            };
            _rep.Tick += (s, e) => { _rep.Interval = 60; Step(_dir); };
            ShowValue();
        }

        // ---------- свойства ----------
        public decimal Value { get { if (_dirty) Commit(); return _value; } set { SetValue(value); } }
        public decimal Minimum { get { return _min; } set { _min = value; if (_max < _min) _max = _min; SetValue(_value); } }
        public decimal Maximum { get { return _max; } set { _max = value; if (_min > _max) _min = _max; SetValue(_value); } }
        public decimal Increment { get { return _inc; } set { _inc = value; } }
        public int DecimalPlaces { get { return _dec; } set { _dec = Math.Max(0, Math.Min(10, value)); SetValue(_value); ShowValue(); } }
        public bool ThousandsSeparator { get { return _thousands; } set { _thousands = value; ShowValue(); } }

        // ---------- логика ----------
        private void SetValue(decimal v)
        {
            v = Math.Max(_min, Math.Min(_max, v));
            v = Math.Round(v, _dec);
            bool changed = v != _value;
            _value = v;
            ShowValue();
            if (changed && ValueChanged != null) ValueChanged(this, EventArgs.Empty);
        }

        private void ShowValue()
        {
            _setting = true;
            try { Text = _value.ToString((_thousands ? "N" : "F") + _dec, CultureInfo.CurrentCulture); }
            finally { _setting = false; _dirty = false; }
        }

        private void Commit()
        {
            string s = Text.Replace(" ", "").Replace("\u00A0", "").Replace("\u202F", "");
            char sep = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator[0];
            s = s.Replace('.', sep).Replace(',', sep);
            decimal d;
            if (decimal.TryParse(s, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                                 CultureInfo.CurrentCulture, out d))
                SetValue(d);
            else
                ShowValue();
            _dirty = false;
        }

        private void Step(int dir)
        {
            if (_dirty) Commit();
            SetValue(_value + dir * _inc);
        }

        private void InnerKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Up) { Step(1); e.Handled = true; e.SuppressKeyPress = true; }
            else if (e.KeyCode == Keys.Down) { Step(-1); e.Handled = true; e.SuppressKeyPress = true; }
        }

        private void InnerKeyPress(object sender, KeyPressEventArgs e)
        {
            if (char.IsControl(e.KeyChar) || char.IsDigit(e.KeyChar)) return;
            bool sep = e.KeyChar == '.' || e.KeyChar == ',';
            if (sep && _dec > 0) return;
            if (e.KeyChar == '-' && _min < 0) return;
            e.Handled = true;
        }

        // ---------- стрелки ----------
        private Rectangle UpRect { get { int h = (Height - 12) / 2; return new Rectangle(Width - 34, 6, 26, h); } }
        private Rectangle DownRect { get { int h = (Height - 12) / 2; return new Rectangle(Width - 34, 6 + h, 26, h); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int hot = UpRect.Contains(e.Location) ? 1 : DownRect.Contains(e.Location) ? 2 : 0;
            if (hot != _hot) { _hot = hot; Cursor = hot != 0 ? Cursors.Default : Cursors.IBeam; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = 0; Cursor = Cursors.IBeam; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _hot != 0)
            {
                _dir = _hot == 1 ? 1 : -1;
                Step(_dir);
                _rep.Interval = 400;
                _rep.Start();
                return;
            }
            base.OnMouseDown(e);
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            _rep.Stop();
            base.OnMouseUp(e);
        }

        protected override void PaintExtra(Graphics g)
        {
            if (_hot != 0)
            {
                Rectangle r = _hot == 1 ? UpRect : DownRect;
                using (var br = new SolidBrush(Color.FromArgb(46, Theme.Accent)))
                using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 6f))
                    g.FillPath(br, p);
            }

            DrawChevron(g, UpRect, true, _hot == 1);
            DrawChevron(g, DownRect, false, _hot == 2);
        }

        private static void DrawChevron(Graphics g, Rectangle r, bool up, bool hot)
        {
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            float d = up ? -1f : 1f;
            using (var pen = new Pen(hot ? Theme.Accent : Theme.Muted, 1.6f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - 3.5f, cy - d * 1.5f), new PointF(cx, cy + d * 1.5f), new PointF(cx + 3.5f, cy - d * 1.5f) });
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _rep.Dispose();
            base.Dispose(disposing);
        }
    }

    // =====================================================================
    //  Поле ввода со списком подсказок (например, жанр): можно вписать своё значение
    //  или выбрать из выпадающего меню по стрелке справа.
    // =====================================================================
    public class ModernComboText : ModernTextBox
    {
        private readonly List<string> _items = new List<string>();
        private bool _hot;

        public List<string> Items { get { return _items; } }

        public ModernComboText()
        {
            RightReserve = 34;
        }

        private Rectangle ArrowRect { get { return new Rectangle(Width - 34, 4, 28, Math.Max(10, Height - 8)); } }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hot = ArrowRect.Contains(e.Location);
            if (hot != _hot) { _hot = hot; Cursor = hot ? Cursors.Hand : Cursors.IBeam; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hot = false; Cursor = Cursors.IBeam; Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && ArrowRect.Contains(e.Location)) { ShowList(); return; }
            base.OnMouseDown(e);
        }

        private void ShowList()
        {
            if (_items.Count == 0) return;
            var menu = ThemedMenu.Create();
            menu.MinimumSize = new Size(Width, 0);
            foreach (string item in _items)
            {
                string value = item;
                menu.Items.Add(ThemedMenu.Item(value, (s, e) => { Text = value; Inner.Focus(); Inner.SelectionStart = Inner.Text.Length; }));
            }
            menu.Closed += (s, e) => BeginInvoke(new Action(menu.Dispose));
            menu.Show(this, new Point(0, Height));
        }

        protected override void PaintExtra(Graphics g)
        {
            Rectangle r = ArrowRect;
            if (_hot)
                using (var br = new SolidBrush(Color.FromArgb(46, Theme.Accent)))
                using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 6f))
                    g.FillPath(br, p);

            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            using (var pen = new Pen(_hot ? Theme.Accent : Theme.Muted, 1.8f)
            { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, new[] { new PointF(cx - 4.5f, cy - 2f), new PointF(cx, cy + 3f), new PointF(cx + 4.5f, cy - 2f) });
        }
    }
}
