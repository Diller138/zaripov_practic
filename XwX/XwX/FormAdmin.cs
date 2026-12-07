using Microsoft.VisualBasic;
using Npgsql;
using OfficeOpenXml; // EPPlus 4.5.3.3
using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace GameAccountRental
{
    public class FormAdmin : Form
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        private static string UsersSql
        {
            get
            {
                return "SELECT u.id, u.login AS \"Логин\", u.email AS \"Email\", r.name AS \"Роль\", " +
                       "       CASE WHEN u.is_active THEN 'Активен' ELSE 'Заблокирован' END AS \"Статус\", " +
                       (DatabaseHelper.HasBlockReasonColumn ? "COALESCE(u.block_reason, '')" : "''") + " AS \"Причина блокировки\" " +
                       "FROM users u LEFT JOIN role r ON r.id = u.role_id ORDER BY u.id";
            }
        }

        private ThemedTabControl tabs;
        private DataGridView dgvGames, dgvAccounts, dgvUsers, dgvOrders;
        private Button btnAddGame, btnFillRawg, btnFillEmpty;
        private ThemedProgressBar progressFill;
        private bool rawgRunning;
        private Button btnAddAccount;
        private Button btnToggleUser;
        private Button btnExportExcel;

        private static readonly Size ThumbSize = new Size(96, 54);

        public FormAdmin()
        {
            this.Font = new Font("Segoe UI", 10f);
            this.StartPosition = FormStartPosition.CenterScreen;
            this.WindowState = FormWindowState.Maximized;
            this.MinimumSize = new Size(800, 600);
            this.Text = "";   // заголовок показывает кастомная шапка

            // Fill -> Bottom -> Top
            tabs = new ThemedTabControl { Dock = DockStyle.Fill };
            this.Controls.Add(tabs);

            var bottom = new Panel { Dock = DockStyle.Bottom, Height = 70, Padding = new Padding(16, 10, 16, 16) };

            btnExportExcel = Theme.MakeButton("Экспорт заказов в Excel", BtnKind.Success);
            btnExportExcel.Dock = DockStyle.Left;
            btnExportExcel.Width = 260;
            btnExportExcel.Click += BtnExportExcel_Click;

            bottom.Controls.Add(btnExportExcel);
            this.Controls.Add(bottom);

            this.Controls.Add(Theme.MakeHeader("Панель администратора", true, () => this.Close()));

            // ---------- Вкладка «Игры» ----------
            var tabGames = MakeTab("Игры");
            dgvGames = MakeGrid();
            EmptyState.Attach(dgvGames, "Пока нет игр", EmptyIcon.Gamepad);
            dgvGames.RowTemplate.Height = 56;                       // место под миниатюру
            dgvGames.CellFormatting += DgvGames_CellFormatting;     // обложки из ImageCache
            ImageCache.Loaded += OnCoversLoaded;                    // картинка догрузилась — перерисовать
            this.FormClosed += (s, e) => ImageCache.Loaded -= OnCoversLoaded;
            dgvGames.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0)
                    OpenGameEditor(Convert.ToInt32(dgvGames.Rows[e.RowIndex].Cells["id"].Value));
            };
            tabGames.Controls.Add(dgvGames);
            btnAddGame = Theme.MakeAddButton("Добавить игру");
            btnAddGame.Click += (s, e) => OpenGameEditor(null);
            MakeRowMenu(dgvGames, "Добавить игру", () => OpenGameEditor(null),
                () => { int? id = GetSelectedId(dgvGames); if (id.HasValue) OpenGameEditor(id); },
                () => BtnDeleteGame_Click(null, EventArgs.Empty));
            btnFillRawg = Theme.MakeButton("Заполнить описания из RAWG", BtnKind.Secondary);
            btnFillRawg.Width = 280;
            btnFillRawg.Click += BtnFillRawg_Click;
            btnFillEmpty = Theme.MakeButton("Заполнить пустые поля", BtnKind.Secondary);
            btnFillEmpty.Width = 230;
            btnFillEmpty.Click += BtnFillEmpty_Click;
            progressFill = new ThemedProgressBar { Visible = false, Margin = new Padding(14, 11, 0, 0) };
            var gamesBar = MakeButtonPanel(btnAddGame, btnFillRawg, btnFillEmpty);
            gamesBar.Controls.Add(progressFill);
            tabGames.Controls.Add(gamesBar);
            tabs.TabPages.Add(tabGames);

            // ---------- Вкладка «Аккаунты» ----------
            var tabAccounts = MakeTab("Аккаунты");
            dgvAccounts = MakeGrid();
            EmptyState.Attach(dgvAccounts, "Пока нет аккаунтов", EmptyIcon.Tray);
            dgvAccounts.CellDoubleClick += (s, e) =>
            {
                if (e.RowIndex >= 0)
                    OpenAccountEditor(Convert.ToInt32(dgvAccounts.Rows[e.RowIndex].Cells["id"].Value));
            };
            tabAccounts.Controls.Add(dgvAccounts);
            btnAddAccount = Theme.MakeAddButton("Добавить аккаунт");
            btnAddAccount.Click += (s, e) => OpenAccountEditor(null);
            MakeRowMenu(dgvAccounts, "Добавить аккаунт", () => OpenAccountEditor(null),
                () => { int? id = GetSelectedId(dgvAccounts); if (id.HasValue) OpenAccountEditor(id); },
                () => BtnDeleteAccount_Click(null, EventArgs.Empty));
            tabAccounts.Controls.Add(MakeButtonPanel(btnAddAccount));
            tabs.TabPages.Add(tabAccounts);

            // ---------- Вкладка «Пользователи» ----------
            var tabUsers = MakeTab("Пользователи");
            dgvUsers = MakeGrid();
            EmptyState.Attach(dgvUsers, "Пока нет пользователей", EmptyIcon.Users);
            dgvUsers.SelectionChanged += (s, e) => UpdateToggleButton();
            tabUsers.Controls.Add(dgvUsers);
            btnToggleUser = Theme.MakeButton("Заблокировать", BtnKind.Danger);
            btnToggleUser.Width = 200;
            btnToggleUser.Click += BtnToggleUser_Click;
            tabUsers.Controls.Add(MakeButtonPanel(btnToggleUser));

            // контекстное меню пользователей: блокировка / разблокировка выбранной строки
            var usersMenu = ThemedMenu.Create();
            var miToggle = ThemedMenu.Item("Заблокировать", (s, e) => BtnToggleUser_Click(null, EventArgs.Empty), false, MenuIcon.Lock);
            usersMenu.Items.Add(miToggle);
            usersMenu.Opening += (s, e) =>
            {
                bool has = GridMenu.SelectRowUnderCursor(dgvUsers);
                miToggle.Enabled = has;
                if (has && dgvUsers.Columns["Статус"] != null)
                {
                    bool active = Convert.ToString(dgvUsers.CurrentRow.Cells["Статус"].Value) == "Активен";
                    miToggle.Text = active ? "Заблокировать" : "Разблокировать";
                    miToggle.Tag = active ? (object)ThemedMenu.DangerColor : null;
                }
            };
            dgvUsers.ContextMenuStrip = usersMenu;
            foreach (Control c in dgvUsers.Controls)
                if (c is EmptyStatePanel) c.ContextMenuStrip = usersMenu;
            tabs.TabPages.Add(tabUsers);

            // ---------- Вкладка «Заказы» (только чтение) ----------
            var tabOrders = MakeTab("Заказы");
            dgvOrders = MakeGrid();
            EmptyState.Attach(dgvOrders, "Пока нет заказов", EmptyIcon.Document);
            tabOrders.Controls.Add(dgvOrders);
            var ordersBar = new FlowLayoutPanel { Dock = DockStyle.Top, Height = 56, Padding = new Padding(0, 8, 0, 8) };
            var btnRefreshOrders = new RefreshButton { Hint = "Обновить" };
            btnRefreshOrders.Click += (s, e) => LoadOrders();
            ordersBar.Controls.Add(btnRefreshOrders);
            tabOrders.Controls.Add(ordersBar);
            tabs.TabPages.Add(tabOrders);

            // ---------- Вкладка «Обращения» (НОВОЕ) ----------
            var tabSupport = MakeTab("Обращения");
            tabSupport.Controls.Add(new SupportInboxPanel());
            tabs.TabPages.Add(tabSupport);

            // ---------- Вкладка «Настройки» (аватарка, логин, email, пароль) ----------
            var tabSettings = MakeTab("Настройки");
            tabSettings.Controls.Add(new ProfileSettingsPanel());
            tabs.TabPages.Add(tabSettings);

            Theme.EnableBackdrop(this);
            Theme.Apply(this);

            // Загрузка с проверкой просроченных заказов (НОВОЕ)
            this.Load += (s, e) =>
            {
                OrderMaintenance.CheckExpiredOrders();
                LoadGames();
                LoadAccounts();
                LoadUsers();
                LoadOrders();
            };
        }

        // ---------- helpers ----------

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

        private static DataGridView MakeGrid()
        {
            var g = new DataGridView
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
            Theme.StyleGrid(g);
            return g;
        }

        /// <summary>Контекстное меню строки таблицы: «Добавить», «Изменить», «Удалить» (последние два — только при выбранной строке).</summary>
        private static void MakeRowMenu(DataGridView dgv, string addText, Action add, Action edit, Action delete)
        {
            var menu = ThemedMenu.Create();
            var miAdd = ThemedMenu.Item(addText, (s, e) => add(), false, MenuIcon.Plus);
            var miEdit = ThemedMenu.Item("Изменить", (s, e) => edit(), false, MenuIcon.Pencil);
            var miDelete = ThemedMenu.Item("Удалить", (s, e) => delete(), true, MenuIcon.Trash);
            menu.Items.Add(miAdd);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(miEdit);
            menu.Items.Add(miDelete);

            menu.Opening += (s, e) =>
            {
                bool has = GridMenu.SelectRowUnderCursor(dgv);
                miEdit.Enabled = has;
                miDelete.Enabled = has;
            };
            dgv.ContextMenuStrip = menu;
            foreach (Control c in dgv.Controls)          // правый клик по заглушке «пока нет…» тоже открывает меню
                if (c is EmptyStatePanel) c.ContextMenuStrip = menu;
        }

        private static FlowLayoutPanel MakeButtonPanel(params Button[] buttons)
        {
            var p = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 56,
                Padding = new Padding(0, 6, 0, 6)
            };
            p.Controls.AddRange(buttons);
            return p;
        }

        private static int? GetSelectedId(DataGridView dgv)
        {
            if (dgv.CurrentRow == null)
            {
                Theme.Warn("Выберите запись в таблице.");
                return null;
            }
            return Convert.ToInt32(dgv.CurrentRow.Cells["id"].Value);
        }

        private static DataTable Query(string sql)
        {
            var dt = new DataTable();
            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                conn.Open();
                using (var da = new NpgsqlDataAdapter(cmd))
                    da.Fill(dt);
            }
            return dt;
        }

        private static void Bind(DataGridView dgv, DataTable dt)
        {
            var restore = GridState.Capture(dgv);   // скролл / выбранная строка / сортировка
            dgv.DataSource = dt;
            if (dgv.Columns["id"] != null)
                dgv.Columns["id"].Visible = false;
            restore();
        }

        // ---------- загрузка: игры (с миниатюрами) ----------

        private void OnCoversLoaded()
        {
            if (!dgvGames.IsDisposed) dgvGames.Invalidate();
        }

        private void DgvGames_CellFormatting(object sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || e.RowIndex >= dgvGames.Rows.Count) return;
            if (dgvGames.Columns[e.ColumnIndex].Name != "Обложка") return;

            string url = "";
            if (dgvGames.Columns.Contains("cover_url"))
            {
                object v = dgvGames.Rows[e.RowIndex].Cells["cover_url"].Value;
                url = v == null || v == DBNull.Value ? "" : Convert.ToString(v);
            }

            e.Value = ImageCache.Get(url, ThumbSize);
            e.FormattingApplied = true;
        }

        private void LoadGames()
        {
            try
            {
                ImageCache.ClearFailed();   // повторить попытку для ссылок, которые раньше не загрузились

                DataTable dt = Query(
                    "SELECT g.id, g.title AS \"Название\", g.genre AS \"Жанр\", p.name AS \"Платформа\", g.cover_url " +
                    "FROM game g JOIN platform p ON p.id = g.platform_id ORDER BY g.id");
                Bind(dgvGames, dt);

                if (dgvGames.Columns["cover_url"] != null)
                    dgvGames.Columns["cover_url"].Visible = false;

                if (dgvGames.Columns["Обложка"] == null)
                {
                    dgvGames.Columns.Add(new DataGridViewImageColumn
                    {
                        Name = "Обложка",
                        HeaderText = "Обложка",
                        ImageLayout = DataGridViewImageCellLayout.Zoom,
                        AutoSizeMode = DataGridViewAutoSizeColumnMode.None,
                        Width = 110,
                        SortMode = DataGridViewColumnSortMode.NotSortable,
                        ReadOnly = true
                    });
                }
                dgvGames.Columns["Обложка"].DisplayIndex = 0;
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        // ---------- загрузка: заказы (только чтение) ----------

        private void LoadOrders()
        {
            try
            {
                Bind(dgvOrders, Query(
                    "SELECT o.id, u.login AS \"Клиент\", a.login AS \"Аккаунт\", " +
                    "       o.created_at AS \"Дата создания\", o.start_date AS \"Начало\", o.end_date AS \"Конец\", " +
                    "       o.total_price AS \"Сумма\", s.name AS \"Статус\", COALESCE(m.login, '—') AS \"Менеджер\" " +
                    "FROM orders o " +
                    "JOIN users u         ON u.id = o.user_id " +
                    "JOIN account a       ON a.id = o.account_id " +
                    "JOIN order_status s  ON s.id = o.order_status_id " +
                    "LEFT JOIN users m    ON m.id = o.manager_id " +
                    "ORDER BY o.created_at DESC, o.id DESC"));

                foreach (DataGridViewColumn col in dgvOrders.Columns)
                    col.SortMode = DataGridViewColumnSortMode.Automatic;
                if (dgvOrders.Columns["Дата создания"] != null) dgvOrders.Columns["Дата создания"].DefaultCellStyle.Format = "dd.MM.yyyy HH:mm";
                if (dgvOrders.Columns["Начало"] != null) dgvOrders.Columns["Начало"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgvOrders.Columns["Конец"] != null) dgvOrders.Columns["Конец"].DefaultCellStyle.Format = "dd.MM.yyyy";
                if (dgvOrders.Columns["Сумма"] != null) dgvOrders.Columns["Сумма"].DefaultCellStyle.Format = "N2";
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        // ---------- загрузка: аккаунты и пользователи ----------

        private void LoadAccounts()
        {
            try
            {
                Bind(dgvAccounts, Query(
                    "SELECT a.id, a.login AS \"Логин\", a.price_per_day AS \"Цена/сутки\", " +
                    "       p.name AS \"Платформа\", s.name AS \"Статус\" " +
                    "FROM account a " +
                    "JOIN platform p       ON p.id = a.platform_id " +
                    "JOIN account_status s ON s.id = a.status_id ORDER BY a.id"));

                var price = dgvAccounts.Columns["Цена/сутки"];
                if (price != null)
                {
                    price.DefaultCellStyle.Format = "N2";
                    price.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
                }
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        private void LoadUsers()
        {
            try
            {
                Bind(dgvUsers, Query(UsersSql));
                UpdateToggleButton();
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        private void UpdateToggleButton()
        {
            if (btnToggleUser == null || dgvUsers.CurrentRow == null || dgvUsers.Columns["Статус"] == null) return;
            bool active = Convert.ToString(dgvUsers.CurrentRow.Cells["Статус"].Value) == "Активен";
            btnToggleUser.Text = active ? "Заблокировать" : "Разблокировать";
        }

        // ---------- формы редактирования ----------

        private void OpenGameEditor(int? id)
        {
            using (var f = new FormEditGame(id))
            {
                if (Dialogs.ShowDimmed(f, this) == DialogResult.OK) LoadGames();
            }
        }

        private void OpenAccountEditor(int? id)
        {
            using (var f = new FormEditAccount(id))
            {
                if (Dialogs.ShowDimmed(f, this) == DialogResult.OK) LoadAccounts();
            }
        }

        // ---------- массовое заполнение описаний из RAWG ----------

        private async void BtnFillRawg_Click(object sender, EventArgs e)
        {
            if (rawgRunning) return;

            if (!DatabaseHelper.EnsureGameSchema())
            {
                Theme.Error("Не удалось добавить колонки description и rawg_id в таблицу game. Выполните вручную:\n" +
                            "ALTER TABLE game ADD COLUMN IF NOT EXISTS description TEXT, ADD COLUMN IF NOT EXISTS rawg_id INTEGER;");
                return;
            }

            // уникальные названия без описания (одна игра на разных платформах — один запрос)
            var titles = new System.Collections.Generic.List<string>();
            try
            {
                foreach (DataRow row in Query(
                    "SELECT DISTINCT title FROM game WHERE description IS NULL OR description = '' ORDER BY title").Rows)
                    titles.Add(Convert.ToString(row["title"]));
            }
            catch (Exception ex) { Theme.Error(ex.Message); return; }

            if (titles.Count == 0)
            {
                Theme.Info("У всех игр уже есть описание.");
                return;
            }

            int minutes = Math.Max(1, (int)Math.Ceiling(titles.Count / 25.0));   // ≈ 2.4 с на игру: запросы + перевод + пауза 1 с
            if (Dialogs.Message(this, "Игр без описания: " + titles.Count + ". Для каждой будет выполнено 2 запроса к RAWG и перевод описания на русский, " +
                    "это займёт около " + minutes + " мин. Продолжить?", "Заполнить описания из RAWG",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            rawgRunning = true;
            string oldText = btnFillRawg.Text;
            btnFillRawg.Enabled = false;
            int updated = 0, notFound = 0, failed = 0;
            string lastError = null;
            bool aborted = false;

            try
            {
                for (int i = 0; i < titles.Count; i++)
                {
                    if (IsDisposed) return;
                    btnFillRawg.Text = "Загрузка: " + (i + 1) + " / " + titles.Count + "...";

                    try
                    {
                        RawgGameInfo info = await RawgApiHelper.SearchGameAsync(titles[i]);
                        if (info == null) notFound++;
                        else
                        {
                            UpdateGameFromRawg(titles[i], info);
                            updated++;
                        }
                    }
                    catch (RawgException ex)
                    {
                        failed++;
                        lastError = ex.Message;
                        if (ex.Fatal) { aborted = true; break; }   // неверный ключ / лимит — дальше нет смысла
                    }
                    catch (Exception ex)
                    {
                        failed++;
                        lastError = ex.Message;
                    }

                    await System.Threading.Tasks.Task.Delay(1000);   // пауза между играми (RAWG + переводчик, чтобы не словить блокировку)
                }
            }
            finally
            {
                rawgRunning = false;
                if (!IsDisposed)
                {
                    btnFillRawg.Enabled = true;
                    btnFillRawg.Text = oldText;
                    LoadGames();
                }
            }

            if (IsDisposed) return;
            string msg = "Обновлено игр (по названию): " + updated + ".\nНе найдено в RAWG: " + notFound + ".\nОшибок: " + failed + ".";
            if (aborted) msg += "\n\nЗагрузка остановлена: " + lastError;
            else if (lastError != null) msg += "\nПоследняя ошибка: " + lastError;
            if (aborted || failed > 0) Theme.Warn(msg); else Theme.Info(msg);
        }

        // ---------- «Заполнить пустые поля»: дозаполняет только пустые cover_url / description / genre ----------

        private static bool IsEmptyValue(object v)
        {
            return v == null || v == DBNull.Value || string.IsNullOrWhiteSpace(Convert.ToString(v));
        }

        private async void BtnFillEmpty_Click(object sender, EventArgs e)
        {
            if (rawgRunning) return;

            if (!DatabaseHelper.EnsureGameSchema())
            {
                Theme.Error("Не удалось добавить колонки description и rawg_id в таблицу game. Выполните вручную:\n" +
                            "ALTER TABLE game ADD COLUMN IF NOT EXISTS description TEXT, ADD COLUMN IF NOT EXISTS rawg_id INTEGER;");
                return;
            }

            // игры, у которых пусто хотя бы одно из трёх полей (NULL или пустая строка)
            DataTable games;
            try
            {
                games = Query(
                    "SELECT id, title, genre, cover_url, description FROM game " +
                    "WHERE COALESCE(TRIM(cover_url), '') = '' OR COALESCE(TRIM(description), '') = '' OR COALESCE(TRIM(genre), '') = '' " +
                    "ORDER BY title");
            }
            catch (Exception ex) { Theme.Error(ex.Message); return; }

            if (games.Rows.Count == 0)
            {
                Theme.Info("Пустых полей нет: у всех игр заполнены обложка, описание и жанр.");
                return;
            }

            if (Dialogs.Message(this, "Игр с пустыми полями: " + games.Rows.Count + ". Заполняются только пустые поля, " +
                    "уже заполненные не изменятся. Продолжить?", "Заполнить пустые поля",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            rawgRunning = true;
            btnFillEmpty.Enabled = false;
            btnFillRawg.Enabled = false;
            string oldText = btnFillEmpty.Text;
            progressFill.Maximum = games.Rows.Count;
            progressFill.Value = 0;
            progressFill.Caption = "0 / " + games.Rows.Count;
            progressFill.Visible = true;

            // одно название на нескольких платформах — один запрос к RAWG
            var cache = new System.Collections.Generic.Dictionary<string, RawgGameInfo>(StringComparer.OrdinalIgnoreCase);
            int filled = 0, unchanged = 0, failed = 0;
            string lastError = null;
            bool aborted = false;

            try
            {
                for (int i = 0; i < games.Rows.Count; i++)
                {
                    if (IsDisposed) return;
                    DataRow row = games.Rows[i];
                    string title = Convert.ToString(row["title"]);

                    RawgGameInfo info;
                    if (!cache.TryGetValue(title, out info))
                    {
                        try
                        {
                            info = await RawgApiHelper.SearchGameAsync(title);
                        }
                        catch (RawgException ex)
                        {
                            info = null; failed++; lastError = ex.Message;
                            if (ex.Fatal) { aborted = true; break; }     // неверный ключ / лимит — дальше нет смысла
                        }
                        catch (Exception ex)
                        {
                            info = null; failed++; lastError = ex.Message;
                        }
                        cache[title] = info;
                        await System.Threading.Tasks.Task.Delay(1000);   // пауза между запросами к RAWG и переводчику
                    }

                    bool changed = false;
                    if (info != null)
                    {
                        try
                        {
                            changed = FillEmptyGameFields(Convert.ToInt32(row["id"]), info,
                                IsEmptyValue(row["cover_url"]), IsEmptyValue(row["description"]), IsEmptyValue(row["genre"]));
                        }
                        catch (Exception ex) { failed++; lastError = ex.Message; }
                    }

                    if (changed) filled++; else unchanged++;

                    progressFill.Value = i + 1;
                    progressFill.Caption = (i + 1) + " / " + games.Rows.Count;
                    btnFillEmpty.Text = "Заполнение...";
                }
            }
            finally
            {
                rawgRunning = false;
                if (!IsDisposed)
                {
                    btnFillEmpty.Enabled = true;
                    btnFillRawg.Enabled = true;
                    btnFillEmpty.Text = oldText;
                    progressFill.Visible = false;
                    LoadGames();
                }
            }

            if (IsDisposed) return;
            string msg = "Заполнено " + filled + " игр, " + unchanged + " игр остались без изменений (не найдены в RAWG).";
            if (aborted) msg += "\n\nЗагрузка остановлена: " + lastError;
            else if (failed > 0) msg += "\nОшибок запросов: " + failed + (lastError != null ? " (последняя: " + lastError + ")" : "");
            if (aborted || failed > 0) Theme.Warn(msg); else Theme.Info(msg);
        }

        /// <summary>
        /// Записывает данные RAWG ТОЛЬКО в пустые поля. Условие CASE на стороне БД дополнительно гарантирует,
        /// что уже заполненное значение не будет перезаписано. Возвращает true, если что-то записано.
        /// </summary>
        private static bool FillEmptyGameFields(int id, RawgGameInfo info, bool needCover, bool needDesc, bool needGenre)
        {
            string genre = string.IsNullOrWhiteSpace(info.Genre) ? null : FormEditGame.MapGenre(info.Genre);
            var sets = new System.Collections.Generic.List<string>();
            if (needCover && !string.IsNullOrWhiteSpace(info.CoverUrl))
                sets.Add("cover_url = CASE WHEN COALESCE(TRIM(cover_url), '') = '' THEN @cover ELSE cover_url END");
            if (needDesc && !string.IsNullOrWhiteSpace(info.Description))
                sets.Add("description = CASE WHEN COALESCE(TRIM(description), '') = '' THEN @desc ELSE description END");
            if (needGenre && genre != null)
                sets.Add("genre = CASE WHEN COALESCE(TRIM(genre), '') = '' THEN @genre ELSE genre END");
            if (sets.Count == 0) return false;

            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand("UPDATE game SET " + string.Join(", ", sets) + " WHERE id = @id", conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@id", id));
                if (needCover && !string.IsNullOrWhiteSpace(info.CoverUrl))
                    cmd.Parameters.Add(new NpgsqlParameter("@cover", NpgsqlTypes.NpgsqlDbType.Text) { Value = info.CoverUrl });
                if (needDesc && !string.IsNullOrWhiteSpace(info.Description))
                    cmd.Parameters.Add(new NpgsqlParameter("@desc", NpgsqlTypes.NpgsqlDbType.Text) { Value = info.Description });
                if (needGenre && genre != null)
                    cmd.Parameters.Add(new NpgsqlParameter("@genre", NpgsqlTypes.NpgsqlDbType.Text) { Value = genre });
                conn.Open();
                return cmd.ExecuteNonQuery() > 0;
            }
        }

        private static void UpdateGameFromRawg(string title, RawgGameInfo info)
        {
            using (var conn = new NpgsqlConnection(ConnStr))
            using (var cmd = new NpgsqlCommand(
                "UPDATE game SET description = @desc, rawg_id = @rawgId, " +
                "cover_url = COALESCE(NULLIF(cover_url, ''), @cover) WHERE LOWER(title) = LOWER(@title)", conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@desc", NpgsqlTypes.NpgsqlDbType.Text) { Value = info.Description ?? "" });
                cmd.Parameters.Add(new NpgsqlParameter("@rawgId", NpgsqlTypes.NpgsqlDbType.Integer) { Value = info.Id });
                cmd.Parameters.Add(new NpgsqlParameter("@cover", NpgsqlTypes.NpgsqlDbType.Text)
                {
                    Value = string.IsNullOrEmpty(info.CoverUrl) ? (object)DBNull.Value : info.CoverUrl
                });
                cmd.Parameters.Add(new NpgsqlParameter("@title", title));
                conn.Open();
                cmd.ExecuteNonQuery();
            }
        }

        // ---------- блокировка пользователей ----------

        private void BtnToggleUser_Click(object sender, EventArgs e)
        {
            int? id = GetSelectedId(dgvUsers);
            if (!id.HasValue) return;

            if (Session.CurrentUser != null && id.Value == Convert.ToInt32(Session.CurrentUser.Id))
            {
                Theme.Warn("Нельзя заблокировать самого себя.");
                return;
            }

            string login = Convert.ToString(dgvUsers.CurrentRow.Cells["Логин"].Value);
            bool isActive = Convert.ToString(dgvUsers.CurrentRow.Cells["Статус"].Value) == "Активен";
            string action = isActive ? "заблокировать" : "разблокировать";

            string reason = null;
            if (isActive)
            {
                // при блокировке обязательно указываем причину — пользователь увидит её при попытке входа
                reason = Dialogs.PromptText(this, "Блокировка пользователя",
                    "Укажите причину блокировки «" + login + "». Она будет показана пользователю при входе.",
                    "Например: нарушение правил сервиса");
                if (reason == null) return;
            }
            else if (Dialogs.Message(this, "Вы действительно хотите " + action + " пользователя «" + login + "»?",
                    "Подтверждение", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            try
            {
                DatabaseHelper.SetUserActive(id.Value, !isActive, reason);
                LoadUsers();
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        // ---------- удаление ----------

        private void BtnDeleteGame_Click(object sender, EventArgs e)
        {
            int? id = GetSelectedId(dgvGames);
            if (!id.HasValue) return;
            if (Dialogs.Message(this, "Удалить выбранную игру?", "Подтверждение",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();
                    using (var tx = conn.BeginTransaction())
                    {
                        using (var cmd = new NpgsqlCommand("DELETE FROM account_game WHERE game_id = @id", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@id", id.Value));
                            cmd.ExecuteNonQuery();
                        }
                        using (var cmd = new NpgsqlCommand("DELETE FROM game WHERE id = @id", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@id", id.Value));
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
                LoadGames();
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        private void BtnDeleteAccount_Click(object sender, EventArgs e)
        {
            int? id = GetSelectedId(dgvAccounts);
            if (!id.HasValue) return;
            if (Dialogs.Message(this, "Удалить выбранный аккаунт?", "Подтверждение",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;

            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();
                    using (var tx = conn.BeginTransaction())
                    {
                        using (var cmd = new NpgsqlCommand("DELETE FROM account_game WHERE account_id = @id", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@id", id.Value));
                            cmd.ExecuteNonQuery();
                        }
                        using (var cmd = new NpgsqlCommand("DELETE FROM account WHERE id = @id", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@id", id.Value));
                            cmd.ExecuteNonQuery();
                        }
                        tx.Commit();
                    }
                }
                LoadAccounts();
            }
            catch (PostgresException ex) when (ex.SqlState == "23503")
            {
                Theme.Error("Нельзя удалить: на аккаунт ссылаются заказы.");
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }

        // ---------- экспорт ----------

        private void BtnExportExcel_Click(object sender, EventArgs e)
        {
            try
            {
                DataTable dt = Query(
                    "SELECT o.id AS \"ID\", u.login AS \"Клиент\", a.login AS \"Аккаунт\", " +
                    "       o.start_date AS \"Начало\", o.end_date AS \"Конец\", " +
                    "       o.total_price AS \"Сумма\", s.name AS \"Статус\", m.login AS \"Менеджер\" " +
                    "FROM orders o " +
                    "JOIN users u        ON u.id = o.user_id " +
                    "JOIN account a      ON a.id = o.account_id " +
                    "JOIN order_status s ON s.id = o.order_status_id " +
                    "LEFT JOIN users m   ON m.id = o.manager_id " +
                    "ORDER BY o.id");

                using (var dlg = new SaveFileDialog
                {
                    Filter = "Excel (*.xlsx)|*.xlsx",
                    FileName = "orders_" + DateTime.Now.ToString("yyyyMMdd_HHmm") + ".xlsx"
                })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;

                    // Указываем, что используем EPPlus для личных/учебных целей
                    ExcelPackage.License.SetNonCommercialPersonal("Student");

                    using (var pkg = new ExcelPackage())
                    {
                        var ws = pkg.Workbook.Worksheets.Add("Заказы");
                        ws.Cells["A1"].LoadFromDataTable(dt, true);
                        ws.Cells[1, 1, 1, dt.Columns.Count].Style.Font.Bold = true;
                        ws.Cells[ws.Dimension.Address].AutoFitColumns();
                        ws.Cells["D:E"].Style.Numberformat.Format = "dd.mm.yyyy";
                        pkg.SaveAs(new FileInfo(dlg.FileName));
                    }

                    Process.Start(new ProcessStartInfo(dlg.FileName) { UseShellExecute = true });
                }
            }
            catch (Exception ex) { Theme.Error(ex.Message); }
        }
    }
}