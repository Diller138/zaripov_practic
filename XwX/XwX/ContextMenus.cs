using System;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Контекстное меню в стиле приложения (цвета берутся из Theme, поэтому работает в обеих темах).</summary>
    public static class ThemedMenu
    {
        public static readonly Color DangerColor = Color.FromArgb(220, 76, 60);

        public static ContextMenuStrip Create()
        {
            return new ContextMenuStrip
            {
                Font = new Font("Segoe UI", 10f),
                ShowImageMargin = false,
                Renderer = new ThemedMenuRenderer(),
                Padding = new Padding(4)
            };
        }

        /// <summary>Пункт меню. danger = true — красный текст (удаление, отклонение).</summary>
        public static ToolStripMenuItem Item(string text, EventHandler click, bool danger = false)
        {
            var it = new ToolStripMenuItem(text) { Padding = new Padding(4, 6, 4, 6) };
            if (danger) it.Tag = DangerColor;
            if (click != null) it.Click += click;
            return it;
        }
    }

    internal class ThemedMenuRenderer : ToolStripProfessionalRenderer
    {
        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using (var br = new SolidBrush(Theme.Surface))
                e.Graphics.FillRectangle(br, e.AffectedBounds);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawRectangle(pen, 0, 0, e.ToolStrip.Width - 1, e.ToolStrip.Height - 1);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            var r = new Rectangle(2, 1, e.Item.Width - 4, e.Item.Height - 2);
            using (var p = Theme.RoundRect(r.X, r.Y, r.Width, r.Height, 6f))
            using (var br = new SolidBrush(Theme.GridSelection))
                e.Graphics.FillPath(br, p);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            Color c = Theme.Text;
            if (!e.Item.Enabled) c = Color.FromArgb(110, Theme.Muted);
            else if (e.Item.Tag is Color) c = (Color)e.Item.Tag;
            e.TextColor = c;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            using (var pen = new Pen(Theme.Border))
                e.Graphics.DrawLine(pen, 8, e.Item.Height / 2, e.Item.Width - 8, e.Item.Height / 2);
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
