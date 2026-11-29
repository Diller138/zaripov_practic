using Npgsql;
using System;
using System.Collections.Generic;

namespace GameAccountRental
{
    /// <summary>Фоновые правила для заказов (дублируют SQL-функцию complete_expired_orders()).</summary>
    public static class OrderMaintenance
    {
        private const string ConnStr = "Host=localhost;Port=5432;Database=MyDataBase;Username=user1;Password=12345678";

        /// <summary>
        /// Если сегодня позже end_date и заказ «выдан»:
        ///   1) заказ -> «завершён»;
        ///   2) аккаунт -> «свободен»;
        ///   3) пароль аккаунта -> случайный.
        /// Возвращает количество завершённых аренд, либо -1 при ошибке.
        /// Вызывать при открытии FormManager и FormAdmin.
        /// </summary>
        public static int CheckExpiredOrders(bool showErrors = true)
        {
            try
            {
                using (var conn = new NpgsqlConnection(ConnStr))
                {
                    conn.Open();

                    int? issuedId = GetId(conn, "SELECT id FROM order_status WHERE name = @n", "выдан");
                    int? doneId = GetId(conn, "SELECT id FROM order_status WHERE name = @n", "завершён");
                    int? freeId = GetId(conn, "SELECT id FROM account_status WHERE name = @n", "свободен");

                    if (!issuedId.HasValue || !doneId.HasValue || !freeId.HasValue)
                        throw new InvalidOperationException(
                            "Не найдены статусы: заказ «выдан», заказ «завершён» или аккаунт «свободен».");

                    using (var tx = conn.BeginTransaction())
                    {
                        // 1. Находим просроченные заказы (и блокируем их на время транзакции)
                        var expired = new List<KeyValuePair<int, int>>();   // orderId -> accountId
                        using (var cmd = new NpgsqlCommand(
                            "SELECT id, account_id FROM orders " +
                            "WHERE order_status_id = @issued AND CURRENT_DATE > end_date FOR UPDATE", conn, tx))
                        {
                            cmd.Parameters.Add(new NpgsqlParameter("@issued", issuedId.Value));
                            using (var r = cmd.ExecuteReader())
                                while (r.Read())
                                    expired.Add(new KeyValuePair<int, int>(r.GetInt32(0), r.GetInt32(1)));
                        }

                        // 2. Завершаем заказ, освобождаем аккаунт, меняем пароль
                        foreach (var item in expired)
                        {
                            using (var cmd = new NpgsqlCommand(
                                "UPDATE orders SET order_status_id = @done WHERE id = @oid", conn, tx))
                            {
                                cmd.Parameters.Add(new NpgsqlParameter("@done", doneId.Value));
                                cmd.Parameters.Add(new NpgsqlParameter("@oid", item.Key));
                                cmd.ExecuteNonQuery();
                            }

                            using (var cmd = new NpgsqlCommand(
                                "UPDATE account SET status_id = @free, password = @pwd WHERE id = @aid", conn, tx))
                            {
                                cmd.Parameters.Add(new NpgsqlParameter("@free", freeId.Value));
                                cmd.Parameters.Add(new NpgsqlParameter("@pwd", Guid.NewGuid().ToString("N").Substring(0, 10)));
                                cmd.Parameters.Add(new NpgsqlParameter("@aid", item.Value));
                                cmd.ExecuteNonQuery();
                            }
                        }

                        tx.Commit();
                        return expired.Count;
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                if (showErrors)
                    Theme.Warn("Не удалось автоматически завершить просроченные аренды.\n" +
                               "Проверьте, что в справочниках есть статусы «выдан», «завершён» и «свободен».");
                return -1;
            }
        }

        private static int? GetId(NpgsqlConnection conn, string sql, string name)
        {
            using (var cmd = new NpgsqlCommand(sql, conn))
            {
                cmd.Parameters.Add(new NpgsqlParameter("@n", name));
                object res = cmd.ExecuteScalar();
                return res == null || res == DBNull.Value ? (int?)null : Convert.ToInt32(res);
            }
        }
    }
}
