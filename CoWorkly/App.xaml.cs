using System;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using CoWorkly.Data;
using CoWorkly.Models;
using CoWorkly.Services;

namespace CoWorkly
{
    public partial class App : Application
    {
        public static IServiceProvider ServiceProvider { get; private set; } = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            if (e.Args.FirstOrDefault() == SnapshotPipeDemo.Mode)
            {
                RunLab(e.Args);
                return;
            }

            IConfiguration configuration;
            try { configuration = BuildConfiguration(AppContext.BaseDirectory); }
            catch (Exception ex) when (ex is System.IO.IOException or FormatException or UnauthorizedAccessException or System.IO.InvalidDataException)
            {
                ShowError("Проверьте доступ и формат файлов appsettings.json и appsettings.Local.json.");
                Shutdown(3);
                return;
            }
            var connectionString = configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                ShowError("Не задана строка подключения ConnectionStrings:DefaultConnection в appsettings.json.");
                Shutdown(3);
                return;
            }

            // База в Docker: проверить, при необходимости запустить или пересоздать
            if (!EnsureDatabase(connectionString))
            {
                Shutdown(3);
                return;
            }

            var services = new ServiceCollection();
            services.AddSingleton<IConfiguration>(configuration);
            ConfigureServices(services, configuration);
            ServiceProvider = services.BuildServiceProvider();

            try
            {
                using var scope = ServiceProvider.CreateScope();
                var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                context.Database.Migrate();
                SeedData(context);
                if (RememberedLogin.Local.Restore(context) is { } user) Session.SignIn(user);
            }
            catch (Exception ex)
            {
                ShowError("Не удалось подготовить базу данных (миграции или начальные данные):\n" + DatabaseErrors.Describe(ex, migration: true));
                Shutdown(3);
                return;
            }

            Window initialWindow = Session.IsAuthenticated ? new MainWindow() : new LoginWindow();
            initialWindow.Show();
        }

        // Локальные настройки подключения имеют приоритет над общими.
        public static IConfiguration BuildConfiguration(string basePath) =>
            new ConfigurationBuilder()
                .SetBasePath(basePath)
                .AddJsonFile("appsettings.json", optional: false, reloadOnChange: false)
                .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false)
                .Build();

        /// <summary>
        /// Проверяет базу; если она не запущена — запускает Docker и контейнер,
        /// если отклоняет пароль — предлагает пересоздать локальную базу.
        /// </summary>
        private static bool EnsureDatabase(string connectionString)
        {
            var status = DatabaseBootstrap.Check(connectionString, out var details);
            if (status == DbStatus.Ok)
                return true;

            var composeDir = DatabaseBootstrap.FindComposeDirectory();

            if (status == DbStatus.Unreachable && composeDir != null)
            {
                string? problem;
                Mouse.OverrideCursor = Cursors.Wait;
                try
                {
                    problem = DatabaseBootstrap.StartContainer(composeDir);
                    status = problem == null
                        ? DatabaseBootstrap.WaitUntilReady(connectionString, TimeSpan.FromSeconds(30), out details)
                        : DbStatus.Other;
                }
                finally
                {
                    Mouse.OverrideCursor = null;
                }

                if (problem != null)
                {
                    ShowError(problem);
                    return false;
                }
            }

            if (status == DbStatus.Rejected && composeDir != null)
            {
                var answer = MessageBox.Show(
                    "База данных отклонила подключение:\n" + details + "\n\n" +
                    "Обычно это значит, что локальная база в Docker создана раньше с другим паролем " +
                    "(например, из другой копии проекта).\n\n" +
                    "Пересоздать локальную базу? Все локальные данные (пользователи, брони) будут удалены, " +
                    "учётные записи Anna и Kirill создадутся заново.",
                    "CoWorkly — база данных",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No);

                if (answer == MessageBoxResult.Yes)
                {
                    string? problem;
                    Mouse.OverrideCursor = Cursors.Wait;
                    try
                    {
                        problem = DatabaseBootstrap.ResetDatabase(composeDir);
                        status = problem == null
                            ? DatabaseBootstrap.WaitUntilReady(connectionString, TimeSpan.FromSeconds(30), out details)
                            : DbStatus.Other;
                    }
                    finally
                    {
                        Mouse.OverrideCursor = null;
                    }

                    if (problem != null)
                    {
                        ShowError(problem);
                        return false;
                    }
                }
            }

            if (status == DbStatus.Ok)
                return true;

            ShowError(status switch
            {
                DbStatus.Unreachable =>
                    "База данных не отвечает.\n\nЗапустите Docker Desktop и в папке проекта выполните:\ndocker compose up -d\n\n" + details,
                DbStatus.Rejected =>
                    "Проверьте имя базы, пользователя и пароль в настройках подключения.\n" + details,
                _ => "Не удалось подключиться к базе данных:\n" + details
            });
            return false;
        }

        private async void RunLab(string[] args)
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            using var output = new System.IO.StreamWriter(
                Console.OpenStandardOutput(), new System.Text.UTF8Encoding(false), leaveOpen: true)
            {
                AutoFlush = true
            };
            Console.SetOut(output);
            Shutdown(await SnapshotPipeDemo.RunAsync(args));
        }


        private static void ShowError(string message) =>
            MessageBox.Show(message, "CoWorkly — база данных недоступна", MessageBoxButton.OK, MessageBoxImage.Error);

        private void ConfigureServices(IServiceCollection services, IConfiguration configuration)
        {
            services.AddDbContext<AppDbContext>(options =>
                options.UseNpgsql(configuration.GetConnectionString("DefaultConnection")));

            services.AddScoped<AuthService>();
        }

        private static void SeedData(AppDbContext db)
        {
            using var transaction = db.Database.BeginTransaction();
            db.Database.ExecuteSqlRaw("SELECT pg_advisory_xact_lock(741116203)");
            if (!db.Users.Any())
            {
                db.Users.AddRange(
                    new User { Username = "Anna", Email = "anna@coworkly.com", Role = "Admin", PasswordHash = PasswordHasher.Hash("Passw0rd!") },
                    new User { Username = "Kirill", Email = "kirill@coworkly.com", Role = "Client", PasswordHash = PasswordHasher.Hash("Passw0rd!") });
            }

            var floors = db.Floors.OrderBy(f => f.Id).ToList();
            var rooms = db.Rooms.ToList();
            string[] descriptions = ["Open space и переговорные", "Рабочие зоны", "VIP-зона и кухня",
                "Студии и мастерские", "Обучение и конференции", "Библиотека и отдых"];
            foreach (var group in BuildingDirectory.Rooms.GroupBy(r => r.Number / 100))
            {
                var floor = floors.FirstOrDefault(f => f.Number == group.Key);
                if (floor == null)
                {
                    floor = new Floor { Number = group.Key, Description = descriptions[group.Key - 1] };
                    db.Floors.Add(floor);
                    db.SaveChanges();
                }
                foreach (var entry in group)
                {
                    var existing = rooms.FirstOrDefault(r => r.FloorId == floor.Id && r.Name.StartsWith($"{entry.Number}:", StringComparison.Ordinal));
                    if (existing != null)
                    {
                        if (entry.PreviousName != null && existing.Name == $"{entry.Number}: {entry.PreviousName}")
                        {
                            existing.Name = $"{entry.Number}: {entry.Name}";
                            existing.Type = entry.Type;
                        }
                        continue;
                    }
                    var room = new Room { FloorId = floor.Id, Name = $"{entry.Number}: {entry.Name}",
                        Type = entry.Type, Capacity = entry.Rows * entry.Columns };
                    db.Rooms.Add(room);
                    db.SaveChanges();
                    AddSeats(db, room.Id, entry.Rows, entry.Columns, entry.Prefix);
                }
            }
            db.SaveChanges();
            transaction.Commit();
        }
        private static void AddSeats(AppDbContext db, int roomId, int rows, int columns, string prefix)
        {
            for (int r = 1; r <= rows; r++)
            {
                for (int c = 1; c <= columns; c++)
                {
                    db.Seats.Add(new Seat
                    {
                        RoomId = roomId,
                        Row = r,
                        Column = c,
                        Number = $"{prefix}{(r - 1) * columns + c}"
                    });
                }
            }
        }
    }
}