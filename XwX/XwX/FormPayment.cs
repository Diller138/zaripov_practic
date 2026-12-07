using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>
    /// ИМИТАЦИЯ оплаты для демонстрации: реальные деньги не списываются, в БД ничего не пишется.
    /// Pay(...) возвращает true, если пользователь «оплатил» — только после этого создаётся заказ.
    /// </summary>
    public static class PaymentDialog
    {
        public static bool Pay(IWin32Window owner, decimal pricePerDay, int days)
        {
            using (var f = new FormPayment(pricePerDay, days))
                return Dialogs.ShowDimmed(f, owner) == DialogResult.OK;
        }
    }

    /// <summary>Анимация внутри окна оплаты: спиннер «Обработка платежа...» и галочка «Оплата прошла успешно!».</summary>
    internal class PaymentStatusView : Control
    {
        private static readonly Color Green = Color.FromArgb(46, 160, 67);
        private readonly Timer _timer = new Timer { Interval = 16 };
        private bool _success;
        private string _text = "";
        private string _sub = "";
        private float _angle;
        private int _tick;

        public PaymentStatusView()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            _timer.Tick += (s, e) => { _angle = (_angle + 9f) % 360f; _tick++; Invalidate(); };
        }

        public void ShowProcessing(string text, string sub)
        {
            _success = false; _text = text; _sub = sub; _tick = 0;
            _timer.Start();
            Invalidate();
        }

        public void ShowSuccess(string text)
        {
            _success = true; _text = text; _sub = ""; _tick = 0;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Theme.Surface);

            int cx = Width / 2, cy = Math.Max(70, Height / 2 - 40);

            if (!_success)
            {
                var ring = new RectangleF(cx - 32, cy - 32, 64, 64);
                using (var pen = new Pen(Theme.InputBorder, 5f))
                    g.DrawEllipse(pen, ring);
                using (var pen = new Pen(Theme.Accent, 5f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
                    g.DrawArc(pen, ring, _angle, 100f);
            }
            else
            {
                float k = Math.Min(1f, _tick / 10f);                 // «вырастающий» круг с галочкой
                float r = 36f * (0.6f + 0.4f * k);
                using (var br = new SolidBrush(Color.FromArgb((int)(45 * k + 20), Green)))
                    g.FillEllipse(br, cx - r, cy - r, 2 * r, 2 * r);
                using (var pen = new Pen(Green, 3f))
                    g.DrawEllipse(pen, cx - r, cy - r, 2 * r, 2 * r);
                Glyphs.Check(g, cx, cy, 40f * k, Green, 4f);
            }

            using (var f = new Font("Segoe UI Semibold", 15f))
                TextRenderer.DrawText(g, _text, f, new Rectangle(16, cy + 54, Width - 32, 34),
                    _success ? Green : Theme.Text,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (_sub.Length > 0)
                using (var f = new Font("Segoe UI", 9.5f))
                    TextRenderer.DrawText(g, _sub, f, new Rectangle(16, cy + 90, Width - 32, 26), Theme.Muted,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _timer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal class FormPayment : Form
    {
        private readonly Panel review;
        private readonly PaymentStatusView status;
        private bool busy;

        public FormPayment(decimal pricePerDay, int days)
        {
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(440, 392);

            var card = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            card.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            Controls.Add(card);

            // ---------- экран с суммой ----------
            review = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            review.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawLine(pen, 24, 176, review.Width - 24, 176);
            };
            card.Controls.Add(review);

            review.Controls.Add(new Label
            {
                Text = "Оплата аренды",
                Font = new Font("Segoe UI", 15f, FontStyle.Bold),
                Left = 24,
                Top = 22,
                Width = 392,
                Height = 32
            });
            review.Controls.Add(Theme.Mark(new Label
            {
                Text = "Тестовый режим: реальные средства не списываются.",
                Font = new Font("Segoe UI", 9f),
                Left = 24,
                Top = 58,
                Width = 392,
                Height = 22
            }, Skin.Muted));

            AddRow(review, "Срок аренды", days + " дн.", 104);
            AddRow(review, "Цена за сутки", pricePerDay.ToString("N2") + " ₽", 136);

            review.Controls.Add(Theme.Mark(new Label
            {
                Text = "К оплате",
                Font = new Font("Segoe UI", 11f),
                Left = 24,
                Top = 192,
                Width = 392,
                Height = 24
            }, Skin.Muted));
            review.Controls.Add(Theme.Mark(new Label
            {
                Text = (pricePerDay * days).ToString("N2") + " ₽",
                Font = new Font("Segoe UI", 26f, FontStyle.Bold),
                Left = 24,
                Top = 218,
                Width = 392,
                Height = 52
            }, Skin.Accent));

            var btnCancel = Theme.MakeButton("Отмена", BtnKind.Secondary);
            btnCancel.SetBounds(24, 316, 170, 46);
            btnCancel.DialogResult = DialogResult.Cancel;
            var btnPay = Theme.MakeButton("Оплатить", BtnKind.Primary);
            btnPay.SetBounds(206, 316, 210, 46);
            btnPay.Click += (s, e) => StartPayment();
            review.Controls.Add(btnCancel);
            review.Controls.Add(btnPay);

            AcceptButton = btnPay;
            CancelButton = btnCancel;

            // ---------- экран «Обработка платежа...» / «Оплата прошла успешно!» ----------
            status = new PaymentStatusView { Dock = DockStyle.Fill, Visible = false };
            card.Controls.Add(status);

            // во время обработки закрыть окно нельзя
            FormClosing += (s, e) => { if (busy && DialogResult != DialogResult.OK) e.Cancel = true; };

            Theme.Apply(this);
        }

        private static void AddRow(Panel host, string caption, string value, int top)
        {
            host.Controls.Add(Theme.Mark(new Label { Text = caption, Left = 24, Top = top, Width = 200, Height = 24 }, Skin.Muted));
            host.Controls.Add(new Label
            {
                Text = value,
                TextAlign = ContentAlignment.MiddleRight,
                Font = new Font("Segoe UI", 10.5f, FontStyle.Bold),
                Left = 216,
                Top = top,
                Width = 200,
                Height = 24
            });
        }

        private void StartPayment()
        {
            if (busy) return;
            busy = true;
            CancelButton = null;
            review.Visible = false;
            status.Visible = true;
            status.ShowProcessing("Обработка платежа...", "Пожалуйста, не закрывайте окно");

            var t1 = new Timer { Interval = 1800 };            // имитация обработки: 1.8 c
            t1.Tick += (s, e) =>
            {
                t1.Stop(); t1.Dispose();
                status.ShowSuccess("Оплата прошла успешно!");

                var t2 = new Timer { Interval = 1300 };        // показываем успех и закрываем окно
                t2.Tick += (s2, e2) =>
                {
                    t2.Stop(); t2.Dispose();
                    DialogResult = DialogResult.OK;
                };
                t2.Start();
            };
            t1.Start();
        }
    }
}
