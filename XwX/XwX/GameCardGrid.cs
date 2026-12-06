using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// Сетка карточек игр с обложкой и чекбоксом (замена CheckedListBox).
    /// Рисуется целиком одним контролом, прокручивается колесиком.
    /// </summary>
    public class GameCardGrid : Panel
    {
        public class GameItem
        {
            public int Id;
            public string Name;
            public string CoverUrl;
            public bool Checked;
        }

        private const int CardW = 150, CardH = 146, Gap = 8, CoverH = 80;
        private static readonly Font NameFont = new Font("Segoe UI Semibold", 9.5f);

        private List<GameItem> _items = new List<GameItem>();
        private int _hover = -1;

        public event Action<GameItem> ItemToggled;

        public GameCardGrid()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                     ControlStyles.Selectable, true);
            AutoScroll = true;
            Tag = Skin.Surface;
            BackColor = Theme.Surface;
            ImageCache.Loaded += OnImageLoaded;
        }

        private void OnImageLoaded() { if (!IsDisposed) Invalidate(); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) ImageCache.Loaded -= OnImageLoaded;
            base.Dispose(disposing);
        }

        public IList<GameItem> Items { get { return _items; } }

        public void SetItems(List<GameItem> items)
        {
            _items = items ?? new List<GameItem>();
            _hover = -1;
            AutoScrollPosition = new Point(0, 0);
            UpdateScroll();
            Invalidate();
        }

        public void SetAllChecked(bool value)
        {
            foreach (var it in _items)
            {
                if (it.Checked == value) continue;
                it.Checked = value;
                if (ItemToggled != null) ItemToggled(it);
            }
            Invalidate();
        }

        // ---------- раскладка ----------
        private int Cols { get { return Math.Max(1, (ClientSize.Width - Gap) / (CardW + Gap)); } }

        private Rectangle CardRect(int i)
        {
            int c = Cols;
            int totalW = c * (CardW + Gap) - Gap;
            int x0 = Math.Max(Gap, (ClientSize.Width - totalW) / 2);
            return new Rectangle(x0 + (i % c) * (CardW + Gap), Gap + (i / c) * (CardH + Gap), CardW, CardH);
        }

        private void UpdateScroll()
        {
            int rows = (_items.Count + Cols - 1) / Cols;
            AutoScrollMinSize = new Size(0, rows == 0 ? 0 : Gap + rows * (CardH + Gap));
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            UpdateScroll();
            Invalidate();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        private int HitTest(Point p)
        {
            Point cp = new Point(p.X - AutoScrollPosition.X, p.Y - AutoScrollPosition.Y);
            for (int i = 0; i < _items.Count; i++)
                if (CardRect(i).Contains(cp)) return i;
            return -1;
        }

        // ---------- мышь ----------
        protected override void OnMouseEnter(EventArgs e)
        {
            base.OnMouseEnter(e);
            Form f = FindForm();
            if (f != null && !(f.ActiveControl is TextBox)) Focus();   // чтобы работало колесо
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = HitTest(e.Location);
            Cursor = h >= 0 ? Cursors.Hand : Cursors.Default;
            if (h != _hover) { _hover = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (_hover != -1) { _hover = -1; Invalidate(); }
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            int i = HitTest(e.Location);
            if (i < 0 || e.Button != MouseButtons.Left) return;
            _items[i].Checked = !_items[i].Checked;
            if (ItemToggled != null) ItemToggled(_items[i]);
            Invalidate();
        }

        // ---------- отрисовка ----------
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;

            if (_items.Count == 0)
            {
                TextRenderer.DrawText(g, "Игры не найдены", Font, ClientRectangle, Theme.Muted,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                return;
            }

            // ВАЖНО: TextRenderer игнорирует Graphics.Transform, поэтому смещение прокрутки применяем
            // к координатам карточек напрямую — иначе названия «слетают» при прокрутке.
            Point off = AutoScrollPosition;
            for (int i = 0; i < _items.Count; i++)
            {
                Rectangle r = CardRect(i);
                r.Offset(off.X, off.Y);
                if (!r.IntersectsWith(ClientRectangle)) continue;
                DrawCard(g, _items[i], r, i == _hover);
            }
        }

        private void DrawCard(Graphics g, GameItem it, Rectangle r, bool hover)
        {
            bool chk = it.Checked;
            Color bg = chk ? Theme.Lerp(Theme.InputBg, Theme.Accent, 0.14f) : Theme.InputBg;
            Color border = chk ? Theme.Accent
                         : hover ? Theme.Lerp(Theme.InputBorder, Theme.Accent, 0.5f)
                         : Theme.InputBorder;

            using (var p = Theme.RoundRect(r.X + 0.5f, r.Y + 0.5f, r.Width - 1f, r.Height - 1f, 10f))
            {
                using (var br = new SolidBrush(bg)) g.FillPath(br, p);
                using (var pen = new Pen(border, chk ? 2f : 1f)) g.DrawPath(pen, p);
            }

            // обложка со скруглёнными углами
            var cover = new Rectangle(r.X + 6, r.Y + 6, r.Width - 12, CoverH);
            Image img = ImageCache.Get(it.CoverUrl, cover.Size);   // TODO: заглушка из Theme.Placeholder, пока не загрузится
            var state = g.Save();
            using (var cp = Theme.RoundRect(cover.X, cover.Y, cover.Width, cover.Height, 7f))
                g.SetClip(cp, CombineMode.Intersect);
            g.DrawImage(img, cover);
            g.Restore(state);

            // чекбокс в правом верхнем углу обложки
            var bx = new Rectangle(cover.Right - 28, cover.Top + 6, 22, 22);
            using (var p = Theme.RoundRect(bx.X, bx.Y, bx.Width, bx.Height, 6f))
            {
                using (var br = new SolidBrush(chk ? Theme.Accent : Color.FromArgb(150, 0, 0, 0))) g.FillPath(br, p);
                using (var pen = new Pen(Color.FromArgb(chk ? 255 : 190, 255, 255, 255), 1.4f)) g.DrawPath(pen, p);
            }
            if (chk)
                using (var pen = new Pen(Color.White, 2.2f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                    g.DrawLines(pen, new[] { new Point(bx.X + 5, bx.Y + 11), new Point(bx.X + 9, bx.Y + 15), new Point(bx.X + 17, bx.Y + 7) });

            // название
            TextRenderer.DrawText(g, it.Name ?? "", NameFont,
                new Rectangle(r.X + 10, cover.Bottom + 8, r.Width - 20, r.Bottom - cover.Bottom - 12),
                Theme.Text, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.WordBreak |
                            TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>FlowLayoutPanel с двойной буферизацией (без мерцания картинок при прокрутке).</summary>
    public class BufferedFlowPanel : FlowLayoutPanel
    {
        public BufferedFlowPanel()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint, true);
            DoubleBuffered = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x02000000;   // WS_EX_COMPOSITED: дочерние окна рисуются через общий буфер
                return cp;
            }
        }
    }
}
