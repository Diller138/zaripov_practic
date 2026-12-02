using System;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    // =====================================================================
    //  Затемнение родительского окна под диалогом (как в веб-приложениях)
    // =====================================================================

    /// <summary>Безрамочная чёрная полупрозрачная форма поверх родителя.</summary>
    internal class DimOverlay : Form
    {
        private const double TargetOpacity = 0.55;
        private readonly Form _host;
        private readonly Timer _timer = new Timer { Interval = 15 };
        private double _goal = TargetOpacity;
        private bool _closing;

        public DimOverlay(Form host, Rectangle bounds)
        {
            _host = host;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Bounds = bounds;
            BackColor = Color.Black;
            Opacity = 0;
            Cursor = Cursors.Default;

            _timer.Tick += (s, e) =>
            {
                double d = _goal - Opacity;
                if (Math.Abs(d) < 0.03)
                {
                    Opacity = _goal;
                    _timer.Stop();
                    if (_closing) Close();
                }
                else Opacity += d * 0.4;
            };
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        public void FadeIn() { _goal = TargetOpacity; _timer.Start(); }

        public void FadeOutAndClose()
        {
            if (_closing) return;
            _closing = true;
            _goal = 0;
            _timer.Start();
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            _timer.Stop();
            _timer.Dispose();
            base.OnFormClosed(e);
            if (_host != null && !_host.IsDisposed && _host.Visible) _host.Activate();
        }
    }

    public static class Dialogs
    {
        /// <summary>
        /// true — затемнять родителя и для небольших диалогов; false (по умолчанию) — затемнение только
        /// когда и родитель, и сам диалог полноэкранные (Каталог → Личный кабинет / Информация об аккаунте).
        /// </summary>
        public static bool DimSmallDialogs = false;

        /// <summary>
        /// Показывает диалог модально, затемняя окно-владельца полупрозрачным чёрным слоем.
        /// Использовать вместо dlg.ShowDialog(this).
        /// </summary>
        public static DialogResult ShowDimmed(Form dlg, IWin32Window owner)
        {
            Control c = owner as Control;
            Form host = c != null ? c.FindForm() : null;

            // Маленькие формы (вход, регистрация, редактирование, подтверждения) — обычный модальный диалог без оверлея
            if (host == null || !host.Visible || host.WindowState != FormWindowState.Maximized ||
                (!DimSmallDialogs && dlg.WindowState != FormWindowState.Maximized))
                return dlg.ShowDialog(owner);

            Rectangle r = host.WindowState == FormWindowState.Maximized
                ? Screen.FromControl(host).WorkingArea
                : host.Bounds;

            var dim = new DimOverlay(host, r);
            dim.Show(host);
            dim.FadeIn();
            try
            {
                return dlg.ShowDialog(dim);   // владелец диалога — затемнение, значит диалог всегда выше него
            }
            finally
            {
                dim.FadeOutAndClose();
            }
        }

        /// <summary>Окно с полем ввода. Возвращает введённый текст или null, если нажали «Отмена».</summary>
        public static string PromptText(IWin32Window owner, string title, string label, string placeholder, bool required = true)
        {
            if (owner == null) owner = Form.ActiveForm;
            using (var f = new FormPrompt(title, label, placeholder, required))
                return ShowDimmed(f, owner) == DialogResult.OK ? f.Value : null;
        }

        /// <summary>Замена MessageBox.Show: стилизованное окно.</summary>
        public static DialogResult Message(IWin32Window owner, string text, string caption,
                                           MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            if (owner == null) owner = Form.ActiveForm;
            using (var f = new FormMessage(text, caption, buttons, icon))
                return ShowDimmed(f, owner);
        }
    }

    // =====================================================================
    //  Плавное появление формы (Opacity 0 -> 1)
    // =====================================================================
    public static class FormFx
    {
        public static void FadeIn(Form f, int ms = 350)
        {
            f.Opacity = 0;
            f.Shown += (s, e) =>
            {
                var t = new Timer { Interval = 15 };
                t.Tick += (s2, e2) =>
                {
                    double v = f.Opacity + 15.0 / ms;
                    if (v >= 1) { f.Opacity = 1; t.Stop(); t.Dispose(); Theme.EnableComposited(f); }
                    else f.Opacity = v;
                };
                t.Start();
            };
        }
    }

    // =====================================================================
    //  Стилизованное окно сообщения
    // =====================================================================
    internal class FormMessage : Form
    {
        private readonly MessageBoxIcon _icon;

        private struct Btn
        {
            public string Text; public DialogResult Result; public BtnKind Kind;
            public Btn(string t, DialogResult r, BtnKind k) { Text = t; Result = r; Kind = k; }
        }

        public FormMessage(string text, string caption, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            _icon = icon;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            text = text ?? "";

            const int W = 440, TextLeft = 84, TextW = W - TextLeft - 24;
            Size sz = TextRenderer.MeasureText(text, Font, new Size(TextW, 2000),
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            int textH = Math.Max(sz.Height, 22);

            var card = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            card.Paint += CardPaint;
            Controls.Add(card);

            card.Controls.Add(new Label
            {
                Text = caption,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                Left = TextLeft,
                Top = 22,
                Width = TextW,
                Height = 26,
                AutoSize = false
            });
            card.Controls.Add(new Label
            {
                Text = text,
                Left = TextLeft,
                Top = 54,
                Width = TextW,
                Height = textH + 4,
                AutoSize = false
            });

            Btn[] set;
            switch (buttons)
            {
                case MessageBoxButtons.OKCancel:
                    set = new[] { new Btn("Отмена", DialogResult.Cancel, BtnKind.Secondary), new Btn("OK", DialogResult.OK, BtnKind.Primary) }; break;
                case MessageBoxButtons.YesNo:
                    set = new[] { new Btn("Нет", DialogResult.No, BtnKind.Secondary), new Btn("Да", DialogResult.Yes, BtnKind.Primary) }; break;
                case MessageBoxButtons.YesNoCancel:
                    set = new[] { new Btn("Отмена", DialogResult.Cancel, BtnKind.Secondary), new Btn("Нет", DialogResult.No, BtnKind.Secondary), new Btn("Да", DialogResult.Yes, BtnKind.Primary) }; break;
                case MessageBoxButtons.RetryCancel:
                    set = new[] { new Btn("Отмена", DialogResult.Cancel, BtnKind.Secondary), new Btn("Повтор", DialogResult.Retry, BtnKind.Primary) }; break;
                default:
                    set = new[] { new Btn("OK", DialogResult.OK, BtnKind.Primary) }; break;
            }

            int btnTop = Math.Max(54 + textH + 4, 22 + 44) + 22;
            const int BW = 104, BH = 36, Gap = 10;
            int x = W - 24 - (BW * set.Length + Gap * (set.Length - 1));
            for (int i = 0; i < set.Length; i++)
            {
                var b = Theme.MakeButton(set[i].Text, set[i].Kind);
                b.SetBounds(x, btnTop, BW, BH);
                b.DialogResult = set[i].Result;
                card.Controls.Add(b);
                x += BW + Gap;

                if (i == set.Length - 1) AcceptButton = b;
                if (set[i].Result == DialogResult.Cancel || set[i].Result == DialogResult.No || set.Length == 1)
                    CancelButton = b;
            }

            ClientSize = new Size(W, btnTop + BH + 22);
            Theme.Apply(this);
        }

        private void CardPaint(object sender, PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

            Color c; string glyph;
            switch (_icon)
            {
                case MessageBoxIcon.Error: c = Color.FromArgb(220, 76, 60); glyph = "×"; break;
                case MessageBoxIcon.Warning: c = Color.FromArgb(240, 170, 40); glyph = "!"; break;
                case MessageBoxIcon.Question: c = Theme.Accent; glyph = "?"; break;
                default: c = Theme.Accent; glyph = "i"; break;
            }
            var circle = new Rectangle(24, 22, 44, 44);
            using (var br = new SolidBrush(Color.FromArgb(46, c)))
                g.FillEllipse(br, circle);
            using (var f = new Font("Segoe UI", 18f, FontStyle.Bold))
                TextRenderer.DrawText(g, glyph, f, circle, c,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);

            using (var pen = new Pen(Theme.Border))
                g.DrawRectangle(pen, 0, 0, ((Control)sender).Width - 1, ((Control)sender).Height - 1);
        }
    }

    // =====================================================================
    //  Небольшое окно с вводом текста (например, причина блокировки)
    // =====================================================================
    internal class FormPrompt : Form
    {
        private readonly ModernTextBox _txt;
        private readonly bool _required;

        public string Value { get { return _txt.Text.Trim(); } }

        public FormPrompt(string title, string label, string placeholder, bool required)
        {
            _required = required;
            Font = new Font("Segoe UI", 10f);
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            ShowInTaskbar = false;
            ClientSize = new Size(460, 216);

            var card = new Panel { Dock = DockStyle.Fill, Tag = Skin.Surface };
            card.Paint += (s, e) =>
            {
                using (var pen = new Pen(Theme.Border))
                    e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
            };
            Controls.Add(card);

            card.Controls.Add(new Label
            {
                Text = title,
                Font = new Font("Segoe UI", 12f, FontStyle.Bold),
                Left = 24,
                Top = 20,
                Width = 412,
                Height = 26
            });
            card.Controls.Add(Theme.Mark(new Label
            {
                Text = label,
                Left = 24,
                Top = 50,
                Width = 412,
                Height = 40
            }, Skin.Muted));

            _txt = new ModernTextBox { Icon = FieldIcon.Message };
            Theme.SetPlaceholder(_txt, placeholder);
            _txt.SetBounds(24, 96, 412, 42);
            card.Controls.Add(_txt);

            var btnCancel = Theme.MakeButton("Отмена", BtnKind.Secondary);
            btnCancel.SetBounds(460 - 24 - 104 - 10 - 120, 156, 104, 36);
            btnCancel.DialogResult = DialogResult.Cancel;
            var btnOk = Theme.MakeButton("Продолжить", BtnKind.Primary);
            btnOk.SetBounds(460 - 24 - 120, 156, 120, 36);
            btnOk.Click += (s, e) =>
            {
                if (_required && Value.Length == 0)
                {
                    Theme.Warn("Это поле нужно заполнить.");
                    return;
                }
                DialogResult = DialogResult.OK;
            };
            card.Controls.Add(btnCancel);
            card.Controls.Add(btnOk);

            AcceptButton = btnOk;
            CancelButton = btnCancel;
            Theme.Apply(this);
            Shown += (s, e) => _txt.Focus();
        }
    }
}
