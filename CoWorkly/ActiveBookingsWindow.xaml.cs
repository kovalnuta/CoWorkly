using System.Windows;
using CoWorkly.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoWorkly;

public partial class ActiveBookingsWindow : Window
{
    public ActiveBookingsWindow() => InitializeComponent();

    private async void Reload_Click(object sender, RoutedEventArgs e)
    {
        RefreshButton.IsEnabled = false;
        Bookings.ItemsSource = null;
        Status.Text = "Загружаем брони…";
        try
        {
            using var scope = App.ServiceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (!Session.IsAdmin || Session.CurrentUser is not { } user ||
                !await db.Users.AnyAsync(u => u.Id == user.Id && u.Role == "Admin"))
            {
                Status.Text = "Просмотр доступен только администратору.";
                return;
            }

            var now = DateTime.UtcNow;
            var rows = await db.Bookings
                .Where(b => b.StartTime <= now && now < b.EndTime)
                .OrderBy(b => b.EndTime)
                .Select(b => new
                {
                    Floor = b.Seat!.Room!.Floor!.Number,
                    Room = b.Seat.Room.Name,
                    Seat = b.Seat.Number,
                    Username = b.User!.Username,
                    b.EndTime
                }).ToListAsync();

            Bookings.ItemsSource = rows.Select(b => new
            {
                b.Floor, b.Room, b.Seat, b.Username, End = b.EndTime.ToLocalTime()
            }).ToList();
            Status.Text = rows.Count == 0 ? "Сейчас нет активных броней." :
                $"Активных броней: {rows.Count}. Обновлено в {DateTime.Now:HH:mm}. Время местное.";
        }
        catch (Exception ex) when (ex is Npgsql.NpgsqlException or TimeoutException or InvalidOperationException)
        {
            Status.Text = "Не удалось загрузить брони. Проверьте подключение и нажмите «Обновить».";
        }
        finally
        {
            RefreshButton.IsEnabled = true;
        }
    }
}
