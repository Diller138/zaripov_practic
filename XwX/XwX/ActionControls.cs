using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Небольшие векторные иконки (GDI+), общие для кнопок и таблиц.</summary>
    public static class Glyphs
    {
        private static Pen MakePen(Color c, float w)
        {
            return new Pen(c, w) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        }

        /// <summary>Круговая стрелка «обновить»; rot — угол поворота в градусах (для анимации).</summary>
        public static void Refresh(Graphics g, float cx, float cy, float r, Color c, float w, float rot)
        {
            var state = g.Save();
            g.TranslateTransform(cx, cy);
            g.RotateTransform(rot);
            using (var pen = MakePen(c, w))
            {
                g.DrawArc(pen, -r, -r, 2 * r, 2 * r, 20f, 280f);
                double a = 300 * Math.PI / 180;
                float ex = (float)(r * Math.Cos(a)), ey = (float)(r * Math.Sin(a));
                float tx = (float)-Math.Sin(a), ty = (float)Math.Cos(a);     // направление движения по дуге
                float nx = -ty, ny = tx;
                float L = r * 0.6f;
                g.DrawLines(pen, new[]
                {
                    new PointF(ex - tx * L + nx * L, ey - ty * L + ny * L),
                    new PointF(ex, ey),
                    new PointF(ex - tx * L - nx * L, ey - ty * L - ny * L)
                });
            }
            g.Restore(state);
        }

        /// <summary>Ключ в квадрате size×size с левым верхним углом (x, y).</summary>
        public static void Key(Graphics g, float x, float y, float size, Color c, float w)
        {
            float k = size / 18f;
            using (var pen = MakePen(c, w))
            {
                g.DrawEllipse(pen, x + 1f * k, y + 5f * k, 8f * k, 8f * k);
                g.DrawLine(pen, x + 9f * k, y + 9f * k, x + 17f * k, y + 9f * k);
                g.DrawLine(pen, x + 14f * k, y + 9f * k, x + 14f * k, y + 12.5f * k);
                g.DrawLine(pen, x + 17f * k, y + 9f * k, x + 17f * k, y + 12.5f * k);
            }
        }

        public static void Check(Graphics g, float cx, float cy, float s, Color c, float w)
        {
            using (var pen = MakePen(c, w))
                g.DrawLines(pen, new[]
                {
                    new PointF(cx - s * 0.42f, cy + s * 0.02f),
                    new PointF(cx - s * 0.1f, cy + s * 0.34f),
                    new PointF(cx + s * 0.45f, cy - s * 0.3f)
                });
        }

        public static void Cross(Graphics g, float cx, float cy, float s, Color c, float w)
        {
            float d = s * 0.32f;
            using (var pen = MakePen(c, w))
            {
                g.DrawLine(pen, cx - d, cy - d, cx + d, cy + d);
                g.DrawLine(pen, cx - d, cy + d, cx + d, cy - d);
            }
        }
    }

    /// <summary>Иконка «обновить» (круговая стрелка). По клику — анимация вращения.</summary>
    public class RefreshButton : Control
    {
        private bool _hover, _down;
        private float _angle, _spun;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private readonly ToolTip _tip = new ToolTip();

        public RefreshButton()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Size = new Size(40, 40);
            Cursor = Cursors.Hand;
            TabStop = false;

            _timer.Tick += (s, e) =>
            {
                float step = 7f + (float)Math.Sin(Math.PI * Math.Min(_spun, 359f) / 360.0) * 18f;   // разгон и торможение
                _spun += step;
                _angle += step;
                if (_spun >= 360f) { _angle = 0; _spun = 0; _timer.Stop(); }
                Invalidate();
            };
        }

        public string Hint { set { _tip.SetToolTip(this, value); } }

        public void Spin()
        {
            if (_timer.Enabled) return;
            _spun = 0;
            _timer.Start();
        }

        protected override void OnClick(EventArgs e) { Spin(); base.OnClick(e); }
        protected override void OnMouseEnter(EventArgs e) { _hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { _hover = false; _down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { _down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { _down = false; Invalidate(); base.OnMouseUp(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            if (_hover)
                using (var br = new SolidBrush(Color.FromArgb(_down ? 60 : 36, Theme.Accent)))
                using (var p = Theme.RoundRect(1f, 1f, Width - 2f, Height - 2f, 10f))
                    g.FillPath(br, p);
            Glyphs.Refresh(g, Width / 2f, Height / 2f, 8f, _hover ? Theme.Accent : Theme.Muted, 2f, _angle);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { _timer.Dispose(); _tip.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>Переключатель-«таблетка» из нескольких вариантов (Все / Новые / В работе).</summary>
    public class SegmentedControl : Control
    {
        private string[] _items = new string[0];
        private int[] _w = new int[0];
        private int _sel, _hover = -1;
        private static readonly Font ItemFont = new Font("Segoe UI Semibold", 10f);

        public event EventHandler SelectedIndexChanged;

        public SegmentedControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor |
                     ControlStyles.ResizeRedraw, true);
            BackColor = Color.Transparent;
            Height = 40;
            Cursor = Cursors.Hand;
        }

        public void SetItems(params string[] items)
        {
            _items = items;
            _w = new int[items.Length];
            int total = 8;
            for (int i = 0; i < items.Length; i++)
            {
                _w[i] = TextRenderer.MeasureText(items[i], ItemFont).Width + 28;
                total += _w[i];
            }
            Width = total;
            Invalidate();
        }

        public int SelectedIndex
        {
            get { return _sel; }
            set
            {
                if (value == _sel) return;
                _sel = value;
                Invalidate();
                if (SelectedIndexChanged != null) SelectedIndexChanged(this, EventArgs.Empty);
            }
        }

        private Rectangle ItemRect(int i)
        {
            int x = 4;
            for (int k = 0; k < i; k++) x += _w[k];
            return new Rectangle(x, 4, _w[i], Height - 8);
        }

        private int HitTest(Point p)
        {
            for (int i = 0; i < _items.Length; i++)
                if (ItemRect(i).Contains(p)) return i;
            return -1;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = HitTest(e.Location);
            if (h != _hover) { _hover = h; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e) { _hover = -1; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            int i = HitTest(e.Location);
            if (i >= 0) SelectedIndex = i;
            base.OnMouseClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            using (var p = Theme.RoundRect(0.5f, 0.5f, Width - 1f, Height - 1f, 10f))
            {
                using (var br = new SolidBrush(Theme.InputBg)) g.FillPath(br, p);
                using (var pen = new Pen(Theme.InputBorder)) g.DrawPath(pen, p);
            }

            for (int i = 0; i < _items.Length; i++)
            {
                Rectangle r = ItemRect(i);
                bool sel = i == _sel;
                if (sel || i == _hover)
                    using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 7f))
                    using (var br = new SolidBrush(sel ? Theme.Accent : Color.FromArgb(40, Theme.Accent)))
                        g.FillPath(br, p);
                TextRenderer.DrawText(g, _items[i], ItemFont, r, sel ? Color.White : Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            }
        }
    }

    public enum OrderAction { Accept, Issue, Reject }

    /// <summary>
    /// Колонка «Действия» в таблице заказов: маленькие круглые иконки прямо в строке.
    /// Набор кнопок зависит от статуса заказа. Клик → событие ActionClicked(orderId, action).
    /// </summary>
    public class OrderActionsColumn
    {
        public const string ColName = "Действия";
        private const int BtnSize = 28, BtnGap = 8, PadLeft = 10;

        private readonly DataGridView _dgv;
        private readonly ToolTip _tip = new ToolTip();
        private int _hotRow = -1, _hotIdx = -1;

        public string IdColumn = "id";
        public string StatusColumn = "Статус";
        public event Action<int, OrderAction> ActionClicked;

        public OrderActionsColumn(DataGridView dgv)
        {
            _dgv = dgv;
            dgv.CellPainting += OnPainting;
            dgv.CellMouseMove += OnMove;
            dgv.CellMouseLeave += (s, e) => ClearHot();
            dgv.MouseLeave += (s, e) => ClearHot();
            dgv.CellMouseClick += OnClick;
        }

        /// <summary>Добавить колонку, если её нет (вызывать после каждой привязки DataSource).</summary>
        public void Ensure()
        {
            if (_dgv.Columns[ColName] == null)
                _dgv.Columns.Add(new DataGridViewTextBoxColumn
                {
                    Name = ColName,
                    HeaderText = ColName,
                    ReadOnly = true,
                    SortMode = DataGridViewColumnSortMode.NotSortable,
                    AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                    Width = 150,
                    Resizable = DataGridViewTriState.False
                });
            _dgv.Columns[ColName].DisplayIndex = _dgv.Columns.Count - 1;
        }

        private static OrderAction[] ActionsFor(string status)
        {
            switch ((status ?? "").Trim().ToLowerInvariant())
            {
                case "создан": return new[] { OrderAction.Accept, OrderAction.Reject };
                case "принят": return new[] { OrderAction.Issue, OrderAction.Reject };
                default: return new OrderAction[0];
            }
        }

        private static string Hint(OrderAction a)
        {
            return a == OrderAction.Accept ? "Принять заказ" : a == OrderAction.Issue ? "Выдать аккаунт" : "Отклонить заказ";
        }

        private static Color ColorOf(OrderAction a)
        {
            return a == OrderAction.Accept ? Color.FromArgb(46, 160, 67)
                 : a == OrderAction.Issue ? Theme.Accent
                 : Color.FromArgb(220, 76, 60);
        }

        private string StatusOf(int row)
        {
            if (row < 0 || row >= _dgv.Rows.Count || _dgv.Columns[StatusColumn] == null) return "";
            return Convert.ToString(_dgv.Rows[row].Cells[StatusColumn].Value);
        }

        private bool IsActionsColumn(int col)
        {
            return col >= 0 && col < _dgv.Columns.Count && _dgv.Columns[col].Name == ColName;
        }

        private static Rectangle BtnRect(int cellHeight, int i)
        {
            return new Rectangle(PadLeft + i * (BtnSize + BtnGap), (cellHeight - BtnSize) / 2, BtnSize, BtnSize);
        }

        private void OnPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || !IsActionsColumn(e.ColumnIndex)) return;

            e.Paint(e.ClipBounds, DataGridViewPaintParts.Background | DataGridViewPaintParts.Border |
                                  DataGridViewPaintParts.SelectionBackground);

            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            OrderAction[] acts = ActionsFor(StatusOf(e.RowIndex));
            for (int i = 0; i < acts.Length; i++)
            {
                Rectangle rel = BtnRect(e.CellBounds.Height, i);
                var r = new Rectangle(e.CellBounds.X + rel.X, e.CellBounds.Y + rel.Y, rel.Width, rel.Height);
                bool hot = e.RowIndex == _hotRow && i == _hotIdx;
                Color c = ColorOf(acts[i]);

                using (var br = new SolidBrush(Color.FromArgb(hot ? 90 : 38, c)))
                    g.FillEllipse(br, r);

                float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
                if (acts[i] == OrderAction.Accept) Glyphs.Check(g, cx, cy, 16f, c, 2f);
                else if (acts[i] == OrderAction.Issue) Glyphs.Key(g, cx - 8f, cy - 8f, 16f, c, 1.8f);
                else Glyphs.Cross(g, cx, cy, 16f, c, 2f);
            }
            e.Handled = true;
        }

        private int HitTest(int row, int col, Point p)
        {
            if (row < 0 || !IsActionsColumn(col)) return -1;
            OrderAction[] acts = ActionsFor(StatusOf(row));
            int h = _dgv.Rows[row].Height;
            for (int i = 0; i < acts.Length; i++)
                if (BtnRect(h, i).Contains(p)) return i;
            return -1;
        }

        private void OnMove(object sender, DataGridViewCellMouseEventArgs e)
        {
            int idx = HitTest(e.RowIndex, e.ColumnIndex, e.Location);
            int row = idx >= 0 ? e.RowIndex : -1;
            if (idx == _hotIdx && row == _hotRow) return;

            int oldRow = _hotRow;
            _hotIdx = idx;
            _hotRow = row;
            if (oldRow >= 0 && oldRow < _dgv.Rows.Count) _dgv.InvalidateRow(oldRow);
            if (row >= 0) _dgv.InvalidateRow(row);

            _dgv.Cursor = idx >= 0 ? Cursors.Hand : Cursors.Default;
            if (idx >= 0)
            {
                Rectangle cell = _dgv.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false);
                Rectangle b = BtnRect(cell.Height, idx);
                _tip.Show(Hint(ActionsFor(StatusOf(e.RowIndex))[idx]), _dgv, cell.X + b.X, cell.Y + b.Bottom + 4, 2500);
            }
            else _tip.Hide(_dgv);
        }

        private void ClearHot()
        {
            if (_hotRow < 0) return;
            int old = _hotRow;
            _hotRow = -1; _hotIdx = -1;
            _dgv.Cursor = Cursors.Default;
            _tip.Hide(_dgv);
            if (old < _dgv.Rows.Count) _dgv.InvalidateRow(old);
        }

        private void OnClick(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Left) return;
            int idx = HitTest(e.RowIndex, e.ColumnIndex, e.Location);
            if (idx < 0) return;
            OrderAction action = ActionsFor(StatusOf(e.RowIndex))[idx];
            int id = Convert.ToInt32(_dgv.Rows[e.RowIndex].Cells[IdColumn].Value);
            if (ActionClicked != null) ActionClicked(id, action);
        }
    }

    /// <summary>Тонкий скруглённый прогресс-бар с подписью («15 / 95») в стиле приложения.</summary>
    public class ThemedProgressBar : Control
    {
        private int _max = 100, _value;
        private string _text = "";

        public ThemedProgressBar()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(260, 22);
            TabStop = false;
        }

        public int Maximum { get { return _max; } set { _max = Math.Max(1, value); Invalidate(); } }
        public int Value { get { return _value; } set { _value = Math.Max(0, Math.Min(_max, value)); Invalidate(); } }
        public string Caption { get { return _text; } set { _text = value ?? ""; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.EffectiveBack(this));

            float r = Height / 2f - 1f;
            using (var track = Theme.RoundRect(0.5f, 0.5f, Width - 1f, Height - 1f, r))
            {
                using (var br = new SolidBrush(Theme.InputBg)) g.FillPath(br, track);

                float frac = (float)_value / _max;
                if (frac > 0f)
                {
                    var state = g.Save();
                    g.SetClip(track, CombineMode.Intersect);
                    using (var br = new SolidBrush(Theme.Accent))
                        g.FillRectangle(br, 0, 0, Math.Max(Height, (Width - 1) * frac), Height);
                    g.Restore(state);
                }
                using (var pen = new Pen(Theme.InputBorder)) g.DrawPath(pen, track);
            }

            if (_text.Length > 0)
                using (var f = new Font("Segoe UI", 8.5f, FontStyle.Bold))
                    TextRenderer.DrawText(g, _text, f, ClientRectangle,
                        (float)_value / _max > 0.5f ? Color.White : Theme.Text,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
