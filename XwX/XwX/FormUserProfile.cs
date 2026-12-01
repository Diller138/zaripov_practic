using Npgsql;
using System;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    /// <summary>Личный кабинет пользователя: «Мои аренды» (с данными для входа в игру) и «Поддержка» (чат).</summary>
    public class FormUserProfile : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private static readonly Font MonoFont = new Font("Consolas", 10.5f, FontStyle.Bold);

        private ThemedTabControl tabs;
        private DataGridView dgv;
        private Button btnRefresh, btnClose;
        private SupportChatPanel chat;

        public FormUserProfile()
        {
            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterParent;
            this.WindowState = FormWindowState.Maximized;
            this.MinimumSize = new Size(800, 600);
            this.Text = "";   // заголовок показывает кастомная шапка

            // Fill -> Bottom -> Top
            tabs = new ThemedTabControl { Dock = DockStyle.Fill };
            this.Controls.Add(tabs);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, Padding = new Padding(16, 10, 16, 16) };
            btnRefresh = Theme.MakeButton("Обновить", BtnKind.Secondary);
            btnRefresh.Dock = DockStyle.Left;
            btnRefresh.Width = 160;
            btnRefresh.Click += (s, e) => RefreshAll();
            btnClose = Theme.MakeButton("Закрыть", BtnKind.Secondary);
            btnClose.Dock = DockStyle.Right;
            btnClose.Width = 160;
            btnClose.Click += (s, e) => this.Close();
            bottom.Controls.Add(btnRefresh);
            bottom.Controls.Add(btnClose);
            this.Controls.Add(bottom);

            this.Controls.Add(Theme.MakeHeader("Личный кабинет", true));

            // ---------- Вкладка «Мои аренды» ----------
            var tabOrders = MakeTab("Мои аренды");
            dgv = new DataGridView
            {
                Dock = DockStyle.Fill,
                ReadOnly = true,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                AllowUserToResizeRows = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = false,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
            };
            Theme.StyleGrid(dgv);
            EmptyState.Attach(dgv, "У вас пока нет аренд", EmptyIcon.Document);

            // Данные для входа — моноширинным шрифтом, «Срок истёк» и «—» приглушённо
            dgv.CellFormatting += (s, e) =>
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.Value == null) return;
                string header = dgv.Columns[e.ColumnIndex].HeaderText;
                if (header != "Логин от игры" && header != "Пароль от игры") return;

                string v = Convert.ToString(e.Value);
                if (v == "Срок истёк" || v == "—") e.CellStyle.ForeColor = Theme.Muted;
                else e.CellStyle.Font = MonoFont;
            };
            tabOrders.Controls.Add(dgv);
            tabs.TabPages.Add(tabOrders);

            // ---------- Вкладка «Поддержка» ----------
            var tabSupport = MakeTab("Поддержка");
            chat = new SupportChatPanel(Convert.ToInt32(Session.CurrentUser.Id));
            tabSupport.Controls.Add(chat);
            tabs.TabPages.Add(tabSupport);

            // ---------- Вкладка «Настройки» (аватарка и email) ----------
            var tabSettings = MakeTab("Настройки");
            tabSettings.Controls.Add(new ProfileSettingsPanel());
            tabs.TabPages.Add(tabSettings);

            Theme.EnableBackdrop(this);
            Theme.Apply(this);
            this.Load += (s, e) => this.WindowState = FormWindowState.Maximized;
            this.Load += (s, e) => LoadOrders();
        }

        private static TabPage MakeTab(string title)
        {
            return new TabPage(title)
            {
                UseVisualStyleBackColor = false,
                BackColor = Theme.Bg,
                ForeColor = Theme.Text,
                Padding = new Padding(16, 8, 16, 8)
            };
        }

        private void RefreshAll()
        {
            LoadOrders();
            try { chat.Reload(true); }
            catch (Exception ex) { Theme.Error("Не удалось обновить чат: " + ex.Message); }
        }

        private void LoadOrders()
        {
            try
            {
                // Логин/пароль показываем только пока аренда действует (выдан и дата не вышла);
                // для завершённых (и просроченных, но ещё не обработанных) заказов — «Срок истёк».
                const string sql =
                    "SELECT o.id, a.login AS \"Аккаунт\", p.name AS \"Платформа\", " +
                    "       o.start_date AS \"Начало\", o.end_date AS \"Конец\", " +
                    "       o.total_price AS \"Сумма\", s.name AS \"Статус\", " +
                    "       CASE WHEN s.name = 'выдан' AND CURRENT_DATE <= o.end_date THEN a.login " +
                    "            WHEN s.name = 'завершён' OR (s.name = 'выдан' AND CURRENT_DATE > o.end_date) THEN 'Срок истёк' " +
                    "            ELSE '—' END AS \"Логин от игры\", " +
                    "       CASE WHEN s.name = 'выдан' AND CURRENT_DATE <= o.end_date THEN a.password " +
                    "            WHEN s.name = 'завершён' OR (s.name = 'выдан' AND CURRENT_DATE > o.end_date) THEN 'Срок истёк' " +
                    "            ELSE '—' END AS \"Пароль от игры\" " +
                    "FROM orders o " +
                    "JOIN account a      ON a.id = o.account_id " +
                    "JOIN platform p     ON p.id = a.platform_id " +
                    "JOIN order_status s ON s.id = o.order_status_id " +
                    "WHERE o.user_id = @uid " +
                    "ORDER BY o.id DESC";

                var dt = new DataTable();
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.Add(new NpgsqlParameter("@uid", Convert.ToInt32(Session.CurrentUser.Id)));
                    conn.Open();
                    using (var da = new NpgsqlDataAdapter(cmd))
                        da.Fill(dt);
                }

                var restore = GridState.Capture(dgv);   // сохраняем скролл / выбор / сортировку
                dgv.DataSource = dt;
                if (dgv.Columns["id"] != null)
                    dgv.Columns["id"].Visible = false;

                foreach (DataGridViewColumn col in dgv.Columns)
                    col.SortMode = DataGridViewColumnSortMode.Automatic;

                if (dgv.Columns["Начало"] != null) dgv.Columns["Начало"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgv.Columns["Конец"] != null) dgv.Columns["Конец"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgv.Columns["Сумма"] != null)
                {
                    dgv.Columns["Сумма"].DefaultCellStyle.Format = "N2";
                    dgv.Columns["Сумма"].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                }

                restore();
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}
