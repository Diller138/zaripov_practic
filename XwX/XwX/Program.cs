using System;
using System.Windows.Forms;

namespace GameAccountRental
{
    internal static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            // Экран загрузки: показывается один раз при старте (сам плавно исчезает через ~2 с)
            using (var splash = new FormSplash())
                splash.ShowDialog();

            // Автоматическое обновление структуры БД (game.description, game.rawg_id)
            DatabaseHelper.EnsureGameSchema();

            // Главный цикл приложения
            while (true)
            {
                using (var loginForm = new FormLogin())
                {
                    // Форма входа — главное окно: она может скрываться на время регистрации
                    Application.Run(loginForm);

                    if (loginForm.DialogResult != DialogResult.OK)
                        break;   // закрыли крестиком — выходим из программы

                    // Открываем форму в зависимости от роли
                    if (Session.CurrentUser.RoleName == "admin")
                        Application.Run(new FormAdmin());
                    else if (Session.CurrentUser.RoleName == "manager")
                        Application.Run(new FormManager());
                    else
                        Application.Run(new FormMain());
                }
            }
        }
    }
}
