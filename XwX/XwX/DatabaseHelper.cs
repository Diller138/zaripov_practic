using System;
using System.Collections.Generic;
using System.Text;
using Npgsql;
using NpgsqlTypes;

namespace GameAccountRental
{
    /// <summary>
    /// Данные пользователя (результат GetUserByLogin).
    /// </summary>
    public class UserInfo
    {
        public int Id { get; set; }
        public string Login { get; set; }
        public string PasswordHash { get; set; }
        public string Email { get; set; }
        public int RoleId { get; set; }
        public string RoleName { get; set; }   // admin / manager / user
        public DateTime CreatedAt { get; set; }
        public bool IsActive { get; set; }     // false = пользователь заблокирован
        public string BlockReason { get; set; } // причина блокировки (колонка users.block_reason)
        public string AvatarPath { get; set; } // относительный путь к аватарке (колонка users.avatar_path)
    }

    /// <summary>
    /// Строка каталога аккаунтов.
    /// </summary>
    public class CatalogItem
    {
        public int AccountId { get; set; }
        public string AccountLogin { get; set; }
        public decimal PricePerDay { get; set; }
        public string Status { get; set; }
        public string Games { get; set; }      // игры через запятую
    }

    /// <summary>
    /// Текущий авторизованный пользователь (доступен из любой формы).
    /// </summary>
    public static class Session
    {
        public static UserInfo CurrentUser { get; set; }

        /// <summary>Срабатывает после изменения профиля (email/аватарка) — шапки окон обновляются.</summary>
        public static event EventHandler UserChanged;

        public static void RaiseUserChanged()
        {
            EventHandler h = UserChanged;
            if (h != null) h(null, EventArgs.Empty);
        }
    }

    /// <summary>
    /// Статический класс для работы с БД PostgreSQL.
    /// </summary>
    public static class DatabaseHelper
    {
        // TODO: подставьте свои значения
        private const string ConnectionString =
            "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        /// <summary>
        /// Создаёт новое подключение (открывается в блоке using у вызывающего метода).
        /// </summary>
        private static NpgsqlConnection CreateConnection()
        {
            return new NpgsqlConnection(ConnectionString);
        }

        /// <summary>Случайные ссылки на обложки игр (для экранов входа и регистрации).</summary>
        /// <summary>
        /// Возвращает случайные ссылки на обложки игр (только Steam, чтобы на логине были красивые горизонтальные постеры).
        /// </summary>
        public static List<string> GetRandomCoverUrls(int count)
        {
            var urls = new List<string>();
            try
            {
                // Фильтр по домену steamstatic.com гарантирует, что мы берем только Steam-обложки
                const string sql = @"
                    SELECT cover_url 
                    FROM game 
                    WHERE cover_url IS NOT NULL 
                      AND cover_url != '' 
                      AND cover_url ILIKE '%steamstatic.com%' 
                    ORDER BY random() 
                    LIMIT @count";

                using (var conn = CreateConnection())
                {
                    conn.Open();
                    using (var cmd = new NpgsqlCommand(sql, conn))
                    {
                        cmd.Parameters.AddWithValue("@count", count);
                        using (var reader = cmd.ExecuteReader())
                        {
                            while (reader.Read())
                            {
                                urls.Add(reader.GetString(0));
                            }
                        }
                    }
                }
            }
            catch
            {
                // Если БД недоступна — возвращаем пустой список, панель покажет заглушки
            }
            return urls;
        }

        private static readonly Dictionary<string, bool> UserColumns = new Dictionary<string, bool>();

        /// <summary>Есть ли в users такая колонка; если нет — пробует создать (ADD COLUMN IF NOT EXISTS).</summary>
        private static bool EnsureUserColumn(string name)
        {
            bool has;
            if (UserColumns.TryGetValue(name, out has)) return has;
            try
            {
                using (var conn = CreateConnection())
                {
                    conn.Open();
                    using (var cmd = new NpgsqlCommand("ALTER TABLE users ADD COLUMN IF NOT EXISTS " + name + " text", conn))
                        cmd.ExecuteNonQuery();
                }
                has = true;
            }
            catch
            {
                has = false;
                try
                {
                    using (var conn = CreateConnection())
                    {
                        conn.Open();
                        using (var cmd = new NpgsqlCommand(
                            "SELECT 1 FROM information_schema.columns WHERE table_name = 'users' AND column_name = @c", conn))
                        {
                            cmd.Parameters.AddWithValue("@c", name);
                            has = cmd.ExecuteScalar() != null;
                        }
                    }
                }
                catch { }
            }
            UserColumns[name] = has;
            return has;
        }

        public static bool HasAvatarColumn { get { return EnsureUserColumn("avatar_path"); } }
        public static bool HasBlockReasonColumn { get { return EnsureUserColumn("block_reason"); } }

        private static bool? _gameSchemaReady;

        /// <summary>
        /// Автоматическая миграция таблицы game: description TEXT и rawg_id INTEGER.
        /// Безопасно вызывать сколько угодно раз. false — колонок нет и создать их не удалось.
        /// </summary>
        public static bool EnsureGameSchema()
        {
            if (_gameSchemaReady.HasValue) return _gameSchemaReady.Value;
            try
            {
                using (var conn = CreateConnection())
                {
                    conn.Open();
                    using (var cmd = new NpgsqlCommand(
                        "ALTER TABLE game ADD COLUMN IF NOT EXISTS description TEXT, ADD COLUMN IF NOT EXISTS rawg_id INTEGER", conn))
                        cmd.ExecuteNonQuery();
                }
                _gameSchemaReady = true;
            }
            catch
            {
                try
                {
                    using (var conn = CreateConnection())
                    {
                        conn.Open();
                        using (var cmd = new NpgsqlCommand(
                            "SELECT COUNT(*) FROM information_schema.columns " +
                            "WHERE table_name = 'game' AND column_name IN ('description', 'rawg_id')", conn))
                            _gameSchemaReady = Convert.ToInt32(cmd.ExecuteScalar()) == 2;
                    }
                }
                catch { return false; }   // нет связи с БД — не запоминаем результат
            }
            return _gameSchemaReady.Value;
        }

        private static string ColSelect(string col)
        {
            return EnsureUserColumn(col) ? "u." + col : "NULL::text AS " + col;
        }

        /// <summary>Занят ли логин другим пользователем (без учёта регистра).</summary>
        public static bool IsLoginTaken(string login, int excludeUserId)
        {
            using (var conn = CreateConnection())
            {
                conn.Open();
                using (var cmd = new NpgsqlCommand("SELECT 1 FROM users WHERE lower(login) = lower(@l) AND id <> @id", conn))
                {
                    cmd.Parameters.AddWithValue("@l", login);
                    cmd.Parameters.AddWithValue("@id", excludeUserId);
                    return cmd.ExecuteScalar() != null;
                }
            }
        }

        /// <summary>
        /// Сохраняет логин, email и аватарку. Возвращает false, если аватарку сохранить нельзя
        /// (нет колонки avatar_path) — логин и email при этом всё равно обновляются.
        /// </summary>
        public static bool UpdateUserProfile(int userId, string login, string email, string avatarPath)
        {
            bool withAvatar = HasAvatarColumn;
            using (var conn = CreateConnection())
            {
                conn.Open();
                string sql = "UPDATE users SET login = @l, email = @e" + (withAvatar ? ", avatar_path = @a" : "") + " WHERE id = @id";
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@l", login);
                    cmd.Parameters.AddWithValue("@e", email);
                    if (withAvatar)
                        cmd.Parameters.Add(new NpgsqlParameter("@a", NpgsqlDbType.Text) { Value = (object)avatarPath ?? DBNull.Value });
                    cmd.Parameters.AddWithValue("@id", userId);
                    cmd.ExecuteNonQuery();
                }
            }
            return withAvatar;
        }

        /// <summary>Смена пароля: сначала проверяется старый. false — старый пароль неверный.</summary>
        public static bool ChangePassword(int userId, string oldPassword, string newPassword, out string newHash)
        {
            newHash = null;
            using (var conn = CreateConnection())
            {
                conn.Open();
                string hash;
                using (var cmd = new NpgsqlCommand("SELECT password_hash FROM users WHERE id = @id", conn))
                {
                    cmd.Parameters.AddWithValue("@id", userId);
                    object res = cmd.ExecuteScalar();
                    if (res == null || res == DBNull.Value) return false;
                    hash = Convert.ToString(res);
                }

                if (!BCrypt.Net.BCrypt.Verify(oldPassword, hash)) return false;

                newHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
                using (var cmd = new NpgsqlCommand("UPDATE users SET password_hash = @h WHERE id = @id", conn))
                {
                    cmd.Parameters.AddWithValue("@h", newHash);
                    cmd.Parameters.AddWithValue("@id", userId);
                    cmd.ExecuteNonQuery();
                }
                return true;
            }
        }

        /// <summary>Блокировка / разблокировка пользователя. Причина хранится в users.block_reason.</summary>
        public static void SetUserActive(int userId, bool active, string reason)
        {
            bool withReason = HasBlockReasonColumn;
            using (var conn = CreateConnection())
            {
                conn.Open();
                string sql = withReason
                    ? "UPDATE users SET is_active = @a, block_reason = @r WHERE id = @id"
                    : "UPDATE users SET is_active = @a WHERE id = @id";
                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@a", active);
                    if (withReason)
                        cmd.Parameters.Add(new NpgsqlParameter("@r", NpgsqlDbType.Text) { Value = active ? DBNull.Value : (object)reason ?? DBNull.Value });
                    cmd.Parameters.AddWithValue("@id", userId);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        /// <summary>
        /// Возвращает пользователя по логину вместе с названием роли.
        /// Если пользователь не найден — возвращает null.
        /// </summary>
        public static UserInfo GetUserByLogin(string login)
        {
            string sql = @"
                SELECT u.id, u.login, u.password_hash, u.email,
                       u.role_id, r.name AS role_name, u.created_at, u.is_active,
                       " + ColSelect("avatar_path") + ", " + ColSelect("block_reason") + @"
                FROM users u
                JOIN role r ON r.id = u.role_id
                WHERE u.login = @login";

            using (var conn = CreateConnection())
            {
                conn.Open();

                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    // Параметризованный запрос — защита от SQL-инъекций
                    cmd.Parameters.AddWithValue("@login", login);

                    using (var reader = cmd.ExecuteReader())
                    {
                        if (!reader.Read())
                            return null; // пользователь не найден

                        return new UserInfo
                        {
                            Id = reader.GetInt32(reader.GetOrdinal("id")),
                            Login = reader.GetString(reader.GetOrdinal("login")),
                            PasswordHash = reader.GetString(reader.GetOrdinal("password_hash")),
                            Email = reader.IsDBNull(reader.GetOrdinal("email"))
                                ? null
                                : reader.GetString(reader.GetOrdinal("email")),
                            RoleId = reader.GetInt32(reader.GetOrdinal("role_id")),
                            RoleName = reader.GetString(reader.GetOrdinal("role_name")),
                            CreatedAt = reader.GetDateTime(reader.GetOrdinal("created_at")),
                            IsActive = reader.GetBoolean(reader.GetOrdinal("is_active")),
                            AvatarPath = reader.IsDBNull(reader.GetOrdinal("avatar_path"))
                                ? null
                                : reader.GetString(reader.GetOrdinal("avatar_path")),
                            BlockReason = reader.IsDBNull(reader.GetOrdinal("block_reason"))
                                ? null
                                : reader.GetString(reader.GetOrdinal("block_reason"))
                        };
                    }
                }
            }
        }

        /// <summary>
        /// Возвращает каталог аккаунтов с необязательной фильтрацией.
        /// searchText — поиск по названию игры или логину аккаунта (без учёта регистра).
        /// maxPrice — максимальная цена за день.
        /// Игры аккаунта собираются в одну строку через string_agg.
        /// </summary>
        public static List<CatalogItem> GetAccountsForCatalog(string searchText = null, decimal? maxPrice = null)
        {
            var sql = new StringBuilder(@"
                SELECT a.id,
                       a.login,
                       a.price_per_day,
                       s.name AS status_name,
                       COALESCE(string_agg(g.title, ', ' ORDER BY g.title), '') AS games
                FROM account a
                JOIN account_status s ON s.id = a.status_id
                LEFT JOIN account_game ag ON ag.account_id = a.id
                LEFT JOIN game g ON g.id = ag.game_id
                WHERE 1 = 1");

            bool hasSearch = !string.IsNullOrWhiteSpace(searchText);

            // Условия добавляем только если параметры переданы,
            // поэтому NULL-параметры в Npgsql передавать не нужно
            if (hasSearch)
            {
                // EXISTS вместо фильтра по g.title в основном JOIN:
                // так в колонке «Игры» останутся ВСЕ игры найденного аккаунта,
                // а не только та, что совпала с поиском
                sql.Append(@"
                AND (a.login ILIKE '%' || @search || '%'
                     OR EXISTS (SELECT 1
                                FROM account_game ag2
                                JOIN game g2 ON g2.id = ag2.game_id
                                WHERE ag2.account_id = a.id
                                  AND g2.title ILIKE '%' || @search || '%'))");
            }

            if (maxPrice.HasValue)
            {
                sql.Append(@"
                AND a.price_per_day <= @maxPrice");
            }

            sql.Append(@"
                GROUP BY a.id, a.login, a.price_per_day, s.name
                ORDER BY a.id");

            var result = new List<CatalogItem>();

            using (var conn = CreateConnection())
            {
                conn.Open();

                using (var cmd = new NpgsqlCommand(sql.ToString(), conn))
                {
                    // Параметризованные запросы — защита от SQL-инъекций
                    if (hasSearch)
                        cmd.Parameters.AddWithValue("@search", searchText.Trim());

                    if (maxPrice.HasValue)
                        cmd.Parameters.AddWithValue("@maxPrice", maxPrice.Value);

                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                        {
                            result.Add(new CatalogItem
                            {
                                AccountId = reader.GetInt32(0),
                                AccountLogin = reader.GetString(1),
                                PricePerDay = reader.GetDecimal(2),
                                Status = reader.GetString(3),
                                Games = reader.GetString(4)
                            });
                        }
                    }
                }
            }

            return result;
        }

        /// <summary>
        /// Создаёт заказ на аренду аккаунта на указанное число дней.
        /// Цена берётся из БД (а не из таблицы на форме), итог = цена за день * дни.
        /// Возвращает id нового заказа или 0, если аккаунт не найден.
        /// </summary>
        public static int CreateOrder(int userId, int accountId, int days)
        {
            // order_status_id = 1 — «создан»; manager_id и created_at
            // остаются по умолчанию (NULL / DEFAULT в таблице)
            const string sql = @"
                INSERT INTO orders (user_id, account_id, start_date, end_date, total_price, order_status_id)
                SELECT @userId, a.id, @startDate, @endDate, a.price_per_day * @days, 1
                FROM account a
                WHERE a.id = @accountId
                RETURNING id";

            DateTime start = DateTime.Today;
            DateTime end = start.AddDays(days);

            using (var conn = CreateConnection())
            {
                conn.Open();

                using (var cmd = new NpgsqlCommand(sql, conn))
                {
                    cmd.Parameters.AddWithValue("@userId", userId);
                    cmd.Parameters.AddWithValue("@accountId", accountId);
                    cmd.Parameters.AddWithValue("@days", days);
                    // Явно указываем тип Date, чтобы не было конфликта с timestamp
                    cmd.Parameters.AddWithValue("@startDate", NpgsqlDbType.Date, start);
                    cmd.Parameters.AddWithValue("@endDate", NpgsqlDbType.Date, end);

                    object id = cmd.ExecuteScalar();
                    return id == null ? 0 : Convert.ToInt32(id);
                }
            }
        }
    }
}
