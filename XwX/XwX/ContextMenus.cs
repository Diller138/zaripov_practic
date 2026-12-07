using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    public enum MenuIcon { None, Plus, Pencil, Trash, Check, Key, Cross, Lock }

    /// <summary>Пункт меню с иконкой слева от текста.</summary>
    public class ThemedMenuItem : ToolStripMenuItem
    {
        public MenuIcon Icon { get; set; }
        public ThemedMenuItem(string text) : base(text) { }
    }

    /// <summary>
    /// Контекстное меню в стиле приложения. ToolStrip не имеет OwnerDraw — вся отрисовка идёт через
    /// собственный Renderer: фон Theme.Surface, текст Theme.Text, мягкая подсветка (Accent с прозрачностью),
    /// скруглённые углы (Region + скруглённая рамка), иконки слева, тонкий разделитель Theme.Border.
    /// Цвета берутся из Theme в момент отрисовки — меню корректно в обеих темах.
    /// </summary>
    public static class ThemedMenu
    {
        public static readonly Color DangerColor = Color.FromArgb(220, 76, 60);
        internal const float Radius = 10f;

        public static ContextMenuStrip Create()
        {
            var m = new ContextMenuStrip
            {
                Font = new Font("Segoe UI", 10f),
                ShowImageMargin = false,
                ShowCheckMargin = false,
                DropShadowEnabled = false,       // системная тень прямоугольная и ломает скругление
                Renderer = new ThemedMenuRenderer(),
                Padding = new Padding(5)
            };
            m.Opened += (s, e) => Round(m);
            m.SizeChanged += (s, e) => Round(m);
            return m;
        }

        private static void Round(ContextMenuStrip m)
        {
            if (m.Width < 20 || m.Height < 20) return;
            using (var p = Theme.RoundRect(0, 0, m.Width, m.Height, Radius))
                m.Region = new Region(p);
        }

        /// <summary>Пункт меню. danger = true — красный текст (удаление, отклонение).</summary>
        public static ToolStripMenuItem Item(string text, EventHandler click, bool danger = false, MenuIcon icon = MenuIcon.None)
        {
            var it = new ThemedMenuItem(text)
            {
                Icon = icon,
                // ИСПРАВЛЕНО: отступ слева увеличен с 28 до 40, чтобы текст не налезал на иконку
                Padding = new Padding(icon == MenuIcon.None ? 12 : 40, 7, 8, 7)
            };
            if (danger) it.Tag = DangerColor;
            if (click != null) it.Click += click;
            return it;
        }
    }

    internal class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        private static Color ItemColor(ToolStripItem item)
        {
            if (!item.Enabled) return Color.FromArgb(110, Theme.Muted);
            if (item.Tag is Color) return (Color)item.Tag;
            return Theme.Text;
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Surface))
                e.Graphics.FillRectangle(br, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (var p = Theme.RoundRect(0.5f, 0.5f, e.ToolStrip.Width - 1f, e.ToolStrip.Height - 1f, ThemedMenu.Radius))
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawPath(pen, p);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            ToolStripItem item = e.Item;

            if (item.Selected && item.Enabled)      // мягкая подсветка
            {
                using (var p = Theme.RoundRect(2, 1, item.Width - 4, item.Height - 2, 7f))
                using (var br = new SolidBrush(Color.FromArgb(Theme.IsDarkMode ? 70 : 42, Theme.Accent)))
                    g.FillPath(br, p);
            }

            var mi = item as ThemedMenuItem;
            if (mi != null && mi.Icon != MenuIcon.None)
            {
                // ИСПРАВЛЕНО: Опускаем иконку на 1 пиксель вниз для визуального центрирования
                MenuIcons.Draw(g, mi.Icon, new Rectangle(10, (item.Height - 16) / 2 + 1, 16, 16), ItemColor(item));
            }
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = ItemColor(e.Item);

            var mi = e.Item as ThemedMenuItem;
            if (mi != null && mi.Icon != MenuIcon.None)
            {
                // ИСПРАВЛЕНО: Сдвигаем текст вправо, расширяем его, И опускаем на 2 пикселя вниз (Y + 2)
                e.TextRectangle = new Rectangle(
                    e.TextRectangle.X + 28,
                    e.TextRectangle.Y + 6,
                    e.TextRectangle.Width + 28,
                    e.TextRectangle.Height
                );
            }

            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawLine(pen, 10, e.Item.Height / 2, e.Item.Width - 10, e.Item.Height / 2);
        }
    }

    /// <summary>Маленькие векторные иконки для пунктов меню (рисуются в квадрате 16×16).</summary>
    internal static class MenuIcons
    {
        public static void Draw(Graphics g, MenuIcon icon, Rectangle box, Color c)
        {
            float x = box.X, y = box.Y;
            using (var pen = new Pen(c, 1.7f) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                switch (icon)
                {
                    case MenuIcon.Plus:
                        g.DrawLine(pen, x + 3, y + 8, x + 13, y + 8);
                        g.DrawLine(pen, x + 8, y + 3, x + 8, y + 13);
                        break;

                    case MenuIcon.Pencil:
                        using (var thick = new Pen(c, 3.2f) { StartCap = LineCap.Flat, EndCap = LineCap.Flat })
                            g.DrawLine(thick, x + 5.5f, y + 10.5f, x + 11.5f, y + 4.5f);          // корпус
                        g.DrawLines(pen, new[] { new PointF(x + 2.5f, y + 13.5f), new PointF(x + 3.2f, y + 10.4f), new PointF(x + 5.6f, y + 12.8f), new PointF(x + 2.5f, y + 13.5f) });   // грифель
                        g.DrawLine(pen, x + 10.5f, y + 3.5f, x + 12.5f, y + 5.5f);               // ластик
                        break;

                    case MenuIcon.Trash:
                        g.DrawLine(pen, x + 2.5f, y + 4.5f, x + 13.5f, y + 4.5f);                 // крышка
                        g.DrawLines(pen, new[] { new PointF(x + 6, y + 4.5f), new PointF(x + 6, y + 2.5f), new PointF(x + 10, y + 2.5f), new PointF(x + 10, y + 4.5f) });
                        g.DrawLines(pen, new[] { new PointF(x + 4, y + 5), new PointF(x + 4.8f, y + 13.5f), new PointF(x + 11.2f, y + 13.5f), new PointF(x + 12, y + 5) });
                        g.DrawLine(pen, x + 6.8f, y + 7.5f, x + 6.8f, y + 11.5f);
                        g.DrawLine(pen, x + 9.2f, y + 7.5f, x + 9.2f, y + 11.5f);
                        break;

                    case MenuIcon.Check: Glyphs.Check(g, x + 8, y + 8, 14, c, 1.9f); break;
                    case MenuIcon.Cross: Glyphs.Cross(g, x + 8, y + 8, 15, c, 1.9f); break;
                    case MenuIcon.Key: Glyphs.Key(g, x, y, 16, c, 1.6f); break;

                    case MenuIcon.Lock:
                        using (var body = Theme.RoundRect(x + 2.5f, y + 7, 11, 7, 2f))
                            g.DrawPath(pen, body);
                        g.DrawArc(pen, x + 4.8f, y + 2, 6.4f, 8, 180, 180);
                        break;
                }
            }
        }
    }

    public static class GridMenu
    {
        /// <summary>
        /// Выделяет строку под курсором (для правого клика) и возвращает true, если курсор над строкой.
        /// Вызывать в начале ContextMenuStrip.Opening.
        /// </summary>
        public static bool SelectRowUnderCursor(DataGridView dgv)
        {
            Point p = dgv.PointToClient(Cursor.Position);
            DataGridView.HitTestInfo hit = dgv.HitTest(p.X, p.Y);
            if (hit.RowIndex < 0 || hit.RowIndex >= dgv.Rows.Count) return false;

            int col = -1;
            foreach (DataGridViewColumn c in dgv.Columns)
                if (c.Visible) { col = c.Index; break; }
            if (col < 0) return false;

            dgv.ClearSelection();
            dgv.CurrentCell = dgv.Rows[hit.RowIndex].Cells[col];
            dgv.Rows[hit.RowIndex].Selected = true;
            return true;
        }
    }
}