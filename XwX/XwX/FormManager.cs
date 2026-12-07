using Npgsql;
using System;
using System.Collections.Generic;
using System.Data;
using System.Drawing;
using System.Windows.Forms;

namespace GameAccountRental
{
    public class FormManager : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private ThemedTabControl tabs;
        private RefreshButton btnRefresh;
        private SegmentedControl segStatus;
        private ModernComboBox cmbDate, cmbSort;
        private DataGridView dgv;
        private bool ready;

        public FormManager()
        {
            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.WindowState = FormWindowState.Maximized;
            this.MinimumSize = new Size(800, 600);
            this.Text = "";   // заголовок показывает кастомная шапка

            // Fill -> Top
            tabs = new ThemedTabControl { Dock = DockStyle.Fill };
            this.Controls.Add(tabs);

            this.Controls.Add(Theme.MakeHeader("Панель менеджера", true, () => this.Close()));

            // ---------- Вкладка «Заказы» ----------
            var tabOrders = MakeTab("Заказы");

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
            EmptyState.Attach(dgv, () => FiltersAreDefault() ? "Пока нет заказов" : "Нет заказов по выбранным фильтрам",
                              EmptyIcon.Document);
            tabOrders.Controls.Add(dgv);           // Fill первым

            // контекстное меню по правому клику на строке заказа
            BuildOrderMenu();

            // панель фильтров
            var toolbar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 64,
                Padding = new Padding(0, 10, 0, 10),
                WrapContents = false
            };

            btnRefresh = new RefreshButton { Hint = "Обновить", Margin = new Padding(0, 0, 14, 0) };
            btnRefresh.Click += (s, e) => LoadData();

            segStatus = new SegmentedControl { Margin = new Padding(0, 0, 16, 0) };
            segStatus.SetItems("Все", "Новые", "В работе");
            segStatus.SelectedIndexChanged += (s, e) => LoadData();

            cmbDate = new ModernComboBox { Width = 190, Margin = new Padding(0, 0, 12, 0) };
            cmbDate.Items.AddRange(new object[] { "За всё время", "Сегодня", "За неделю", "За месяц" });
            cmbSort = new ModernComboBox { Width = 290 };
            cmbSort.Items.AddRange(new object[] { "Сначала по статусу, затем по дате", "Сначала новые", "Сначала старые" });
            Theme.StyleCombo(cmbDate);
            Theme.StyleCombo(cmbSort);
            cmbDate.SelectedIndex = 0;
            cmbSort.SelectedIndex = 0;
            cmbDate.SelectedIndexChanged += (s, e) => LoadData();
            cmbSort.SelectedIndexChanged += (s, e) => LoadData();

            toolbar.Controls.Add(btnRefresh);
            toolbar.Controls.Add(segStatus);
            toolbar.Controls.Add(cmbDate);
            toolbar.Controls.Add(cmbSort);
            tabOrders.Controls.Add(toolbar);

            tabs.TabPages.Add(tabOrders);

            // ---------- Вкладка «Обращения» ----------
            var tabSupport = MakeTab("Обращения");
            tabSupport.Controls.Add(new SupportInboxPanel());
            tabs.TabPages.Add(tabSupport);

            // ---------- Вкладка «Настройки» (аватарка, логин, email, пароль) ----------
            var tabSettings = MakeTab("Настройки");
            tabSettings.Controls.Add(new ProfileSettingsPanel());
            tabs.TabPages.Add(tabSettings);

            Theme.EnableBackdrop(this);
            Theme.Apply(this);

            this.Load += (s, e) =>
            {
                OrderMaintenance.CheckExpiredOrders();   // завершаем просроченные аренды и меняем пароли
                ready = true;
                LoadData();
            };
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

        private bool FiltersAreDefault()
        {
            return segStatus == null || (segStatus.SelectedIndex == 0 && cmbDate.SelectedIndex == 0);
        }

        // ---------- загрузка: показываем ВСЕ заказы (по фильтрам), заказ не «уезжает» после смены статуса ----------

        private void LoadData()
        {
            if (!ready) return;
            try
            {
                var where = new List<string>();
                if (segStatus.SelectedIndex == 1) where.Add("s.name = 'создан'");
                else if (segStatus.SelectedIndex == 2) where.Add("s.name IN ('принят', 'выдан')");

                DateTime? from = null;
                if (cmbDate.SelectedIndex == 1) from = DateTime.Today;
                else if (cmbDate.SelectedIndex == 2) from = DateTime.Today.AddDays(-6);
                else if (cmbDate.SelectedIndex == 3) from = DateTime.Today.AddMonths(-1);
                if (from.HasValue) where.Add("o.created_at >= @from");

                const string rank = "CASE s.name WHEN 'создан' THEN 0 WHEN 'принят' THEN 1 WHEN 'выдан' THEN 2 ELSE 3 END";
                string order = cmbSort.SelectedIndex == 1 ? "o.created_at DESC, o.id DESC"
                             : cmbSort.SelectedIndex == 2 ? "o.created_at ASC, o.id ASC"
                             : rank + ", o.created_at DESC, o.id DESC";

                string sql =
                    "SELECT o.id, u.login AS \"Клиент\", a.login AS \"Аккаунт\", " +
                    "       o.created_at AS \"Дата создания\", " +
                    "       o.start_date AS \"Начало\", o.end_date AS \"Конец\", " +
                    "       o.total_price AS \"Сумма\", s.name AS \"Статус\" " +
                    "FROM orders o " +
                    "JOIN users u         ON u.id = o.user_id " +
                    "JOIN account a       ON a.id = o.account_id " +
                    "JOIN order_status s  ON s.id = o.order_status_id " +
                    (where.Count > 0 ? "WHERE " + string.Join(" AND ", where) + " " : "") +
                    "ORDER BY " + order;

                var dt = new DataTable();
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    if (from.HasValue) cmd.Parameters.Add(new NpgsqlParameter("@from", from.Value));
                    conn.Open();
                    using (var da = new NpgsqlDataAdapter(cmd))
                        da.Fill(dt);
                }

                var restoreGrid = GridState.Capture(dgv);   // запоминаем скролл / выбор / сортировку
                dgv.DataSource = dt;
                if (dgv.Columns["id"] != null)
                    dgv.Columns["id"].Visible = false;

                // сортировка по клику на заголовок отключена — порядок задаётся только фильтрами сверху
                foreach (DataGridViewColumn col in dgv.Columns)
                    col.SortMode = DataGridViewColumnSortMode.NotSortable;

                if (dgv.Columns["Дата создания"] != null) dgv.Columns["Дата создания"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                if (dgv.Columns["Начало"] != null) dgv.Columns["Начало"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgv.Columns["Конец"] != null) dgv.Columns["Конец"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgv.Columns["Сумма"] != null) dgv.Columns["Сумма"].DefaultCellStyle.Format = "N2";

                restoreGrid();        // возвращаем скролл / выбор / сортировку
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }

        private ToolStripMenuItem miAccept, miIssue, miReject;

        private void BuildOrderMenu()
        {
            var menu = ThemedMenu.Create();
            miAccept = ThemedMenu.Item("Принять", (s, e) => RunAction(OrderAction.Accept), false, MenuIcon.Check);
            miIssue = ThemedMenu.Item("Выдать", (s, e) => RunAction(OrderAction.Issue), false, MenuIcon.Key);
            miReject = ThemedMenu.Item("Отклонить", (s, e) => RunAction(OrderAction.Reject), true, MenuIcon.Cross);
            menu.Items.Add(miAccept);
            menu.Items.Add(miIssue);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miReject);

            menu.Opening += (s, e) =>
            {
                if (!GridMenu.SelectRowUnderCursor(dgv)) { e.Cancel = true; return; }

                // доступность пунктов зависит от текущего статуса заказа
                string status = (Convert.ToString(dgv.CurrentRow.Cells["Статус"].Value) ?? "").Trim().ToLowerInvariant();
                miAccept.Enabled = status == "создан";
                miIssue.Enabled = status == "принят";
                miReject.Enabled = status == "создан" || status == "принят";
            };
            dgv.ContextMenuStrip = menu;
            foreach (Control c in dgv.Controls)
                if (c is EmptyStatePanel) c.ContextMenuStrip = menu;
        }

        private void RunAction(OrderAction action)
        {
            if (dgv.CurrentRow == null) return;
            OnOrderAction(Convert.ToInt32(dgv.CurrentRow.Cells["id"].Value), action);
        }

        private void OnOrderAction(int orderId, OrderAction action)
        {
            switch (action)
            {
                case OrderAction.Accept: ChangeStatus(orderId, "принят", "создан"); break;
                case OrderAction.Issue: ChangeStatus(orderId, "выдан", "принят"); break;
                case OrderAction.Reject: RejectOrder(orderId); break;
            }
        }

        // newStatus — новый статус заказа, requiredStatus — статус, из которого разрешён переход
        private void ChangeStatus(int orderId, string newStatus, string requiredStatus)
        {
            try
            {
                int rows;
                using (var conn = new NpgsqlConnection(ConnStr))
                using (var cmd = new NpgsqlCommand(
                    "UPDATE orders SET " +
                    "  order_status_id = (SELECT id FROM order_status WHERE name = @new), " +
                    "  manager_id = @mid " +
                    "WHERE id = @oid " +
                    "  AND order_status_id = (SELECT id FROM order_status WHERE name = @req)", conn))
                {
                    cmd.Parameters.Add(new NpgsqlParameter("@new", newStatus));
                    cmd.Parameters.Add(new NpgsqlParameter("@req", requiredStatus));
                    cmd.Parameters.Add(new NpgsqlParameter("@mid", Session.CurrentUser.Id));
                    cmd.Parameters.Add(new NpgsqlParameter("@oid", orderId));
                    conn.Open();
                    rows = cmd.ExecuteNonQuery();
                }

                if (rows == 0)
                    Theme.Warn("Статус заказа уже изменён — список обновлён.");

                LoadData();
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }

        // ---------- «Отклонить»: заказ -> «отменён», аккаунт -> «свободен» ----------

        private static int? GetId(NpgsqlConnection conn, string sql, string name)
        {
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@n", name));
                object res = cmd.ExecuteScalar();
                return res == null || res == DBNull.Value ? (int?)null : Convert.ToInt32(res);
            }
        }

        private void RejectOrder(int orderId)
        {
            if (Dialogs.Message(this, "Отклонить заказ? Аккаунт снова станет свободным.", "Подтверждение",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();

                    int? cancelledId = GetId(conn, "SELECT id FROM order_status WHERE name = @n", "отменён");
                    int? freeId = GetId(conn, "SELECT id FROM account_status WHERE name = @n", "свободен");
                    if (!cancelledId.HasValue)
                    {
                        Theme.Error("В справочнике статусов заказов нет значения «отменён».");
                        return;
                    }
                    if (!freeId.HasValue)
                    {
                        Theme.Error("В справочнике статусов аккаунтов нет значения «свободен».");
                        return;
                    }

                    using (var tx = conn.BeginTransaction())
                    {
                        object accountId;
                        using (var cmd = new NpgsqlCommand(
                            "UPDATE orders SET order_status_id = @cancel, manager_id = @mid " +
                            "WHERE id = @oid " +
                            "  AND order_status_id IN (SELECT id FROM order_status WHERE name IN ('создан', 'принят')) " +
                            "RETURNING account_id", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@cancel", cancelledId.Value));
                            cmd.Parameters.Add(new NpgsqlParameter("@mid", Session.CurrentUser.Id));
                            cmd.Parameters.Add(new NpgsqlParameter("@oid", orderId));
                            accountId = cmd.ExecuteScalar();
                        }

                        if (accountId == null || accountId == DBNull.Value)
                        {
                            tx.Rollback();
                            Theme.Warn("Этот заказ уже обработан, отклонить его нельзя.");
                            LoadData();
                            return;
                        }

                        using (var cmd = new NpgsqlCommand(
                            "UPDATE account SET status_id = @free WHERE id = @aid", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@free", freeId.Value));
                            cmd.Parameters.Add(new NpgsqlParameter("@aid", Convert.ToInt32(accountId)));
                            cmd.ExecuteNonQuery();
                        }

                        tx.Commit();
                    }
                }

                LoadData();
            }
            catch (Exception ex)
            {
                Theme.Error(ex.Message);
            }
        }
    }
}
