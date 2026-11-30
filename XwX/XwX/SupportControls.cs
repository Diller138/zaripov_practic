using Npgsql;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

namespace GameAccountRental
{
    // =====================================================================
    //  Модели и доступ к данным
    // =====================================================================

    public class ChatMessage
    {
        public int Id;
        public string Author;      // логин пользователя или «Поддержка»
        public bool FromAdmin;
        public DateTime At;
        public string Text;
    }

    public class ConversationInfo
    {
        public int UserId;
        public string Login;
        public DateTime LastAt;
        public bool AwaitingReply;   // последнее сообщение от пользователя — ждёт ответа

        public override string ToString() { return Login; }
    }

    public static class SupportRepo
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        /// <summary>Вся переписка одного пользователя (его сообщения и ответы поддержки).</summary>
        public static List<ChatMessage> LoadThread(int userId)
        {
            var list = new List<ChatMessage>();
            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand(
                "SELECT m.id, m.message, COALESCE(m.is_from_admin, false) AS is_from_admin, m.created_at, u.login " +
                "FROM support_messages m JOIN users u ON u.id = m.user_id " +
                "WHERE m.user_id = @uid ORDER BY m.created_at, m.id", conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@uid", userId));
                conn.Open();
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        bool fromAdmin = Convert.ToBoolean(r["is_from_admin"]);
                        list.Add(new ChatMessage
                        {
                            Id = Convert.ToInt32(r["id"]),
                            Text = Convert.ToString(r["message"]),
                            FromAdmin = fromAdmin,
                            At = Convert.ToDateTime(r["created_at"]),
                            Author = fromAdmin ? "Поддержка" : Convert.ToString(r["login"])
                        });
                    }
                }
            }
            return list;
        }

        /// <summary>Список диалогов (по одному на пользователя), свежие сверху.</summary>
        public static List<ConversationInfo> LoadConversations()
        {
            var list = new List<ConversationInfo>();
            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand(
                "SELECT u.id, u.login, MAX(m.created_at) AS last_at, " +
                "       COALESCE((SELECT m2.is_from_admin FROM support_messages m2 " +
                "                 WHERE m2.user_id = u.id ORDER BY m2.created_at DESC, m2.id DESC LIMIT 1), false) AS last_from_admin " +
                "FROM users u JOIN support_messages m ON m.user_id = u.id " +
                "GROUP BY u.id, u.login " +
                "ORDER BY last_at DESC", conn))
            {
                conn.Open();
                using (var r = cmd.ExecuteReader())
                {
                    while (r.Read())
                    {
                        list.Add(new ConversationInfo
                        {
                            UserId = Convert.ToInt32(r["id"]),
                            Login = Convert.ToString(r["login"]),
                            LastAt = Convert.ToDateTime(r["last_at"]),
                            AwaitingReply = !Convert.ToBoolean(r["last_from_admin"])
                        });
                    }
                }
            }
            return list;
        }

        /// <summary>
        /// Сообщение пользователя (fromAdmin = false) или ответ поддержки (true).
        /// В обоих случаях user_id — это пользователь, чей это диалог.
        /// </summary>
        public static void Send(int userId, string text, bool fromAdmin)
        {
            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand(
                "INSERT INTO support_messages (user_id, message, is_from_admin) VALUES (@uid, @msg, @adm)", conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@uid", userId));
                cmd.Parameters.Add(new NpgsqlParameter("@msg", text));
                cmd.Parameters.Add(new NpgsqlParameter("@adm", fromAdmin));
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }
    }

    // =====================================================================
    //  ListBox с «пузырями» сообщений
    // =====================================================================

    public class ChatListBox : ListBox
    {
        private static readonly Font TextFont = new Font("Segoe UI", 10f);
        private static readonly Font HeadFont = new Font("Segoe UI", 8.5f);

        private const int PadH = 12, PadV = 8, HeadH = 18, Gap = 10, SideMargin = 14;
        private const TextFormatFlags TextFlags =
            TextFormatFlags.WordBreak | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix |
            TextFormatFlags.Left | TextFormatFlags.Top;
        private const TextFormatFlags LineFlags =
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.Left;

        private readonly Timer _resizeTimer = new Timer { Interval = 150 };
        private int _measuredWidth;

        /// <summary>true — «мои» сообщения это ответы поддержки (панель менеджера/админа); false — сообщения пользователя.</summary>
        public bool ViewerIsAdmin { get; set; }

        public ChatListBox()
        {
            DrawMode = DrawMode.OwnerDrawVariable;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            DoubleBuffered = true;

            _resizeTimer.Tick += (s, e) =>
            {
                _resizeTimer.Stop();
                if (Math.Abs(ClientSize.Width - _measuredWidth) > 2) Remeasure();
            };
        }

        public void SetMessages(IList<ChatMessage> messages, bool scrollToEnd)
        {
            BeginUpdate();
            Items.Clear();
            foreach (var m in messages) Items.Add(m);
            _measuredWidth = ClientSize.Width;
            EndUpdate();
            if (scrollToEnd) ScrollToEnd();
        }

        public void ScrollToEnd()
        {
            if (Items.Count == 0) return;
            SelectedIndex = Items.Count - 1;   // прокручивает к последнему элементу
            SelectedIndex = -1;                // и снимает выделение
        }

        private void Remeasure()
        {
            // При изменении ширины пересчитываем высоты строк (перекладываем элементы заново)
            var items = new object[Items.Count];
            Items.CopyTo(items, 0);
            BeginUpdate();
            Items.Clear();
            Items.AddRange(items);
            _measuredWidth = ClientSize.Width;
            EndUpdate();
            ScrollToEnd();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            _resizeTimer.Stop();
            _resizeTimer.Start();
        }

        private int MaxTextWidth()
        {
            int avail = Math.Max(200, ClientSize.Width - SideMargin * 2);
            return Math.Max(120, (int)(avail * 0.75) - PadH * 2);
        }

        private Size MeasureBody(ChatMessage m)
        {
            string text = string.IsNullOrEmpty(m.Text) ? " " : m.Text;
            return TextRenderer.MeasureText(text, TextFont, new Size(MaxTextWidth(), int.MaxValue), TextFlags);
        }

        protected override void OnMeasureItem(MeasureItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            var m = (ChatMessage)Items[e.Index];
            e.ItemHeight = HeadH + MeasureBody(m).Height + PadV * 2 + Gap;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var g = e.Graphics;
            using (var bg = new SolidBrush(BackColor))
                g.FillRectangle(bg, e.Bounds);

            if (e.Index < 0 || e.Index >= Items.Count) return;
            var m = (ChatMessage)Items[e.Index];
            bool mine = ViewerIsAdmin ? m.FromAdmin : !m.FromAdmin;

            string head = m.Author + "  ·  " + m.At.ToString("dd.MM HH:mm");
            Size body = MeasureBody(m);
            Size hs = TextRenderer.MeasureText(head, HeadFont, new Size(int.MaxValue, HeadH), LineFlags);

            int contentW = Math.Max(body.Width, hs.Width);
            int bw = contentW + PadH * 2;
            int bh = HeadH + body.Height + PadV * 2;
            int x = mine ? ClientSize.Width - bw - SideMargin : SideMargin;
            int y = e.Bounds.Top + Gap / 2;
            var rect = new Rectangle(x, y, bw, bh);

            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var path = RoundRect(rect, 12))
            {
                using (var br = new SolidBrush(mine ? Theme.Accent : Theme.Surface))
                    g.FillPath(br, path);
                if (!mine)
                    using (var pen = new Pen(Theme.Border))
                        g.DrawPath(pen, path);
            }

            Color headColor = mine ? Color.FromArgb(215, 235, 250) : Theme.Muted;
            Color textColor = mine ? Color.White : Theme.Text;

            TextRenderer.DrawText(g, head, HeadFont,
                new Rectangle(x + PadH, y + PadV, contentW, HeadH), headColor, LineFlags);
            TextRenderer.DrawText(g, m.Text ?? "", TextFont,
                new Rectangle(x + PadH, y + PadV + HeadH, contentW, body.Height), textColor, TextFlags);
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _resizeTimer.Dispose();
            base.Dispose(disposing);
        }
    }

    // =====================================================================
    //  ListBox со списком диалогов (панель менеджера/админа)
    // =====================================================================

    public class ConversationListBox : ListBox
    {
        private static readonly Font NameFont = new Font("Segoe UI", 10.5f, FontStyle.Bold);
        private static readonly Font SubFont = new Font("Segoe UI", 8.5f);
        private const TextFormatFlags Flags =
            TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine |
            TextFormatFlags.EndEllipsis | TextFormatFlags.Left | TextFormatFlags.VerticalCenter;

        public ConversationListBox()
        {
            DrawMode = DrawMode.OwnerDrawFixed;
            ItemHeight = 58;
            BorderStyle = BorderStyle.None;
            IntegralHeight = false;
            DoubleBuffered = true;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            var g = e.Graphics;
            bool sel = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

            using (var br = new SolidBrush(sel ? Theme.GridSelection : BackColor))
                g.FillRectangle(br, e.Bounds);

            if (e.Index < 0 || e.Index >= Items.Count) return;
            var c = (ConversationInfo)Items[e.Index];
            Rectangle b = e.Bounds;

            // Индикатор: оранжевая точка — ждёт ответа, зелёная — отвечено
            Color dot = sel ? Color.White
                      : c.AwaitingReply ? Color.FromArgb(240, 170, 50)
                      : Color.FromArgb(70, 180, 100);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (var br = new SolidBrush(dot))
                g.FillEllipse(br, b.Left + 14, b.Top + (b.Height - 10) / 2, 10, 10);

            TextRenderer.DrawText(g, c.Login, NameFont,
                new Rectangle(b.Left + 36, b.Top + 8, b.Width - 46, 22),
                sel ? Color.White : Theme.Text, Flags);

            string sub = (c.AwaitingReply ? "Ждёт ответа" : "Отвечено") + "  ·  " + c.LastAt.ToString("dd.MM HH:mm");
            TextRenderer.DrawText(g, sub, SubFont,
                new Rectangle(b.Left + 36, b.Top + 30, b.Width - 46, 20),
                sel ? Color.FromArgb(225, 238, 250) : Theme.Muted, Flags);

            if (!sel)
                using (var pen = new Pen(Theme.Border))
                    g.DrawLine(pen, b.Left + 12, b.Bottom - 1, b.Right - 12, b.Bottom - 1);
        }
    }

    // =====================================================================
    //  Чат поддержки для пользователя (вкладка «Поддержка» в личном кабинете)
    // =====================================================================

    public class SupportChatPanel : Panel
    {
        private readonly int _userId;
        private readonly ChatListBox chat;
        private readonly ModernTextBox txtMessage;
        private readonly Button btnSend;
        private readonly Timer _poll = new Timer { Interval = 5000 };
        private int _lastCount = -1, _lastId = -1;

        public SupportChatPanel(int userId)
        {
            _userId = userId;
            Dock = DockStyle.Fill;

            // Fill -> Bottom -> Top
            chat = new ChatListBox { Dock = DockStyle.Fill, ViewerIsAdmin = false };
            Controls.Add(chat);

            var replyBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 0)
            };
            replyBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            replyBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            replyBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            txtMessage = new ModernTextBox { Icon = FieldIcon.Message, MaxLength = 1000, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 10, 0) };
            Theme.StyleInput(txtMessage);
            Theme.SetPlaceholder(txtMessage, "Напишите сообщение в поддержку…");
            txtMessage.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Send(); }
            };

            btnSend = Theme.MakeButton("Отправить", BtnKind.Primary);
            btnSend.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            btnSend.Margin = new Padding(0);
            btnSend.Click += (s, e) => Send();

            replyBar.Controls.Add(txtMessage, 0, 0);
            replyBar.Controls.Add(btnSend, 1, 0);
            Controls.Add(replyBar);

            Controls.Add(new Label
            {
                Text = "Задайте вопрос — ответ поддержки появится в этом чате",
                Dock = DockStyle.Top,
                Height = 34,
                TextAlign = ContentAlignment.MiddleLeft,
                ForeColor = Theme.Muted,
                Tag = Skin.Muted
            });

            _poll.Tick += (s, e) =>
            {
                try { Reload(false); }
                catch (Exception ex) { Debug.WriteLine(ex); }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { Reload(true); }
            catch (Exception ex) { Theme.Error("Не удалось загрузить сообщения: " + ex.Message); }
            _poll.Start();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _poll.Stop();
            base.OnHandleDestroyed(e);
        }

        /// <param name="force">true — перерисовать всегда; false — только если появились новые сообщения.</param>
        public void Reload(bool force)
        {
            List<ChatMessage> list = SupportRepo.LoadThread(_userId);
            int lastId = list.Count > 0 ? list[list.Count - 1].Id : 0;
            if (!force && list.Count == _lastCount && lastId == _lastId) return;
            _lastCount = list.Count;
            _lastId = lastId;

            var view = new List<ChatMessage>(list);
            if (view.Count == 0)
                view.Add(new ChatMessage
                {
                    Author = "Поддержка",
                    FromAdmin = true,
                    At = DateTime.Now,
                    Text = "Здравствуйте! Опишите, чем мы можем помочь, — ответим в ближайшее время."
                });

            chat.SetMessages(view, true);
        }

        private void Send()
        {
            string text = txtMessage.Text.Trim();
            if (text.Length == 0) return;

            try
            {
                SupportRepo.Send(_userId, text, false);
                txtMessage.Clear();
                Reload(true);
            }
            catch (Exception ex)
            {
                Theme.Error("Не удалось отправить сообщение: " + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _poll.Dispose();
            base.Dispose(disposing);
        }
    }

    // =====================================================================
    //  Вкладка «Обращения» для менеджера и админа
    // =====================================================================

    public class SupportInboxPanel : Panel
    {
        private readonly ConversationListBox convList;
        private readonly ChatListBox chat;
        private readonly Label lblTitle;
        private readonly ModernTextBox txtReply;
        private readonly Button btnReply;
        private readonly Timer _poll = new Timer { Interval = 6000 };

        private int _selectedUserId = -1;
        private string _convSignature = "";
        private int _threadCount = -1, _threadLastId = -1;
        private bool _suppress;

        public SupportInboxPanel()
        {
            Dock = DockStyle.Fill;

            // ----- правая часть: заголовок, история, поле ответа -----
            var right = new Panel { Dock = DockStyle.Fill, Tag = Skin.Bg };

            chat = new ChatListBox { Dock = DockStyle.Fill, ViewerIsAdmin = true };
            right.Controls.Add(chat);

            var replyBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 58,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 0)
            };
            replyBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            replyBar.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 160));
            replyBar.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            txtReply = new ModernTextBox { Icon = FieldIcon.Message, MaxLength = 1000, Anchor = AnchorStyles.Left | AnchorStyles.Right, Margin = new Padding(0, 0, 10, 0) };
            Theme.StyleInput(txtReply);
            Theme.SetPlaceholder(txtReply, "Ответ пользователю…");
            txtReply.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; SendReply(); }
            };

            btnReply = Theme.MakeButton("Ответить", BtnKind.Primary);
            btnReply.Anchor = AnchorStyles.Left | AnchorStyles.Right;
            btnReply.Margin = new Padding(0);
            btnReply.Click += (s, e) => SendReply();

            replyBar.Controls.Add(txtReply, 0, 0);
            replyBar.Controls.Add(btnReply, 1, 0);
            right.Controls.Add(replyBar);

            lblTitle = new Label
            {
                Text = "Выберите диалог слева",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            };
            right.Controls.Add(lblTitle);

            Controls.Add(right);

            // ----- левая часть: список диалогов -----
            var left = new Panel { Dock = DockStyle.Left, Width = 290, Padding = new Padding(0, 0, 12, 0), Tag = Skin.Bg };
            convList = new ConversationListBox { Dock = DockStyle.Fill };
            convList.SelectedIndexChanged += ConvList_SelectedIndexChanged;
            left.Controls.Add(convList);
            left.Controls.Add(new Label
            {
                Text = "Диалоги",
                Dock = DockStyle.Top,
                Height = 34,
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                TextAlign = ContentAlignment.MiddleLeft
            });
            Controls.Add(left);

            _poll.Tick += (s, e) =>
            {
                try
                {
                    RefreshConversations(false);
                    if (_selectedUserId > 0) LoadThread(false);
                }
                catch (Exception ex) { Debug.WriteLine(ex); }
            };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            try { RefreshConversations(true); }
            catch (Exception ex) { Theme.Error("Не удалось загрузить обращения: " + ex.Message); }
            _poll.Start();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            _poll.Stop();
            base.OnHandleDestroyed(e);
        }

        private void RefreshConversations(bool force)
        {
            List<ConversationInfo> list = SupportRepo.LoadConversations();
            string sig = string.Join(";", list.Select(c => c.UserId + ":" + c.LastAt.Ticks + ":" + c.AwaitingReply));
            if (!force && sig == _convSignature) return;
            _convSignature = sig;

            _suppress = true;   // не перезагружать переписку при программной смене выделения
            try
            {
                convList.BeginUpdate();
                convList.Items.Clear();
                int sel = -1;
                for (int i = 0; i < list.Count; i++)
                {
                    convList.Items.Add(list[i]);
                    if (list[i].UserId == _selectedUserId) sel = i;
                }
                convList.SelectedIndex = sel;
                convList.EndUpdate();
            }
            finally { _suppress = false; }
        }

        private void ConvList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppress) return;
            var c = convList.SelectedItem as ConversationInfo;
            if (c == null) return;

            _selectedUserId = c.UserId;
            lblTitle.Text = "Диалог с пользователем: " + c.Login;
            try { LoadThread(true); }
            catch (Exception ex) { Theme.Error("Не удалось загрузить переписку: " + ex.Message); }
        }

        private void LoadThread(bool force)
        {
            List<ChatMessage> list = SupportRepo.LoadThread(_selectedUserId);
            int lastId = list.Count > 0 ? list[list.Count - 1].Id : 0;
            if (!force && list.Count == _threadCount && lastId == _threadLastId) return;
            _threadCount = list.Count;
            _threadLastId = lastId;
            chat.SetMessages(list, true);
        }

        private void SendReply()
        {
            if (_selectedUserId <= 0)
            {
                Theme.Warn("Выберите диалог слева.");
                return;
            }
            string text = txtReply.Text.Trim();
            if (text.Length == 0) return;

            try
            {
                SupportRepo.Send(_selectedUserId, text, true);   // is_from_admin = true
                txtReply.Clear();
                LoadThread(true);
                RefreshConversations(true);
            }
            catch (Exception ex)
            {
                Theme.Error("Не удалось отправить ответ: " + ex.Message);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _poll.Dispose();
            base.Dispose(disposing);
        }
    }
}
