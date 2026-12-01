using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Media;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CoWorkly.Data;
using CoWorkly.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace CoWorkly.ViewModels
{
    public partial class MainViewModel : ObservableObject
    {
        // Текущий уровень навигации
        [ObservableProperty] private int _currentLevel = 1; // 1=этажи, 2=комнаты, 3=места

        // Текущие выбранные сущности
        [ObservableProperty] private Floor? _selectedFloor;
        [ObservableProperty] private Room? _selectedRoom;

        // Данные для отображения
        [ObservableProperty] private ObservableCollection<Floor> _floors = new();
        [ObservableProperty] private ObservableCollection<Room> _rooms = new();
        [ObservableProperty] private ObservableCollection<SeatDisplay> _seats = new();

        // Статус
        [ObservableProperty] private string _currentUserName = "Гость";
        [ObservableProperty] private string _statusMessage = "Выберите этаж";
        [ObservableProperty] private string _breadcrumb = "🏢 Коворкинг";

        // Максимальные размеры для сетки мест
        [ObservableProperty] private int _maxRow = 1;
        [ObservableProperty] private int _maxColumn = 1;

        public event Action? MapChanged;

        public MainViewModel()
        {
            LoadCurrentUser();
            LoadFloors();
        }

        private void LoadCurrentUser()
        {
            var user = Session.CurrentUser;

            if (user == null)
            {
                CurrentUserName = "Гость";
                return;
            }

            CurrentUserName = $"{user.Username} ({user.Role})";
        }

        private void LoadFloors()
        {
            using var scope = App.ServiceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var floors = context.Floors.OrderBy(f => f.Number).ToList();
            Floors.Clear();
            foreach (var f in floors) Floors.Add(f);
            CurrentLevel = 1;
            Breadcrumb = "Коворкинг";
            StatusMessage = $"Доступно этажей: {floors.Count}";
            MapChanged?.Invoke();
        }

        [RelayCommand]
        private void SelectFloor(Floor floor)
        {
            SelectedFloor = floor;
            using var scope = App.ServiceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var rooms = context.Rooms
                .Where(r => r.FloorId == floor.Id)
                .OrderBy(r => r.Name)
                .ToList();
            Rooms.Clear();
            foreach (var r in rooms) Rooms.Add(r);
            CurrentLevel = 2;
            Breadcrumb = $"Коворкинг   / Этаж {floor.Number}";
            StatusMessage = $"Комнат на этаже: {rooms.Count}";
            MapChanged?.Invoke();
        }

        [RelayCommand]
        private void SelectRoom(Room room)
        {
            SelectedRoom = room;

            CurrentLevel = 3;
            Breadcrumb = $"Коворкинг   / Этаж {SelectedFloor?.Number} / {room.Name}";
            LoadSeats(room.Id);
        }

        private void LoadSeats(int roomId)
        {
            using var scope = App.ServiceProvider.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

            var seats = context.Seats
                .Where(s => s.RoomId == roomId)
                .OrderBy(s => s.Row).ThenBy(s => s.Column)
                .ToList();

            var nowUtc = DateTime.UtcNow;
            var activeBookings = context.Bookings
                .Where(b => b.Seat != null && b.Seat.RoomId == roomId &&
                            b.StartTime <= nowUtc &&
                            b.EndTime > nowUtc)
                .Include(b => b.User)
                .ToList();

            Seats.Clear();
            MaxRow = seats.Any() ? seats.Max(s => s.Row) : 1;
            MaxColumn = seats.Any() ? seats.Max(s => s.Column) : 1;

            var currentUserId = Session.CurrentUser?.Id ?? 0;

            foreach (var seat in seats)
            {
                var booking = activeBookings.FirstOrDefault(b => b.SeatId == seat.Id);
                var display = new SeatDisplay
                {
                    SeatId = seat.Id,
                    SeatNumber = seat.Number,
                    BookingId = booking?.Id,
                    Row = seat.Row,
                    Column = seat.Column
                };

                if (booking == null)
                {
                    display.Status = SeatStatus.Free;
                    display.DisplayText = seat.Number;
                }
                else if (booking.UserId == currentUserId)
                {
                    display.Status = SeatStatus.MyBooking;
                    display.DisplayText = "✓";
                    display.Tooltip = $"Ваша бронь до {booking.EndTime.ToLocalTime():HH:mm}";
                }
                else
                {
                    display.Status = SeatStatus.Busy;
                    display.DisplayText = "×";
                    display.Tooltip = $"Занято: {booking.User?.Username} до {booking.EndTime.ToLocalTime():HH:mm}";
                }

                Seats.Add(display);
            }

            var freeCount = Seats.Count(s => s.Status == SeatStatus.Free);
            StatusMessage = $"Свободно мест: {freeCount} из {Seats.Count}";
            MapChanged?.Invoke();
        }

        [RelayCommand]
        private void GoBack()
        {
            if (CurrentLevel == 3)
            {
                SelectFloor(SelectedFloor!);
            }
            else if (CurrentLevel == 2)
            {
                LoadFloors();
            }
        }

        [RelayCommand]
        private void Refresh()
        {
            if (CurrentLevel == 3 && SelectedRoom != null) LoadSeats(SelectedRoom.Id);
        }

        public void ChangeBooking(SeatDisplay seat)
        {
            if (Session.CurrentUser is not { } user || SelectedRoom is null) return;
            using var scope = App.ServiceProvider.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            string message;
            try
            {
                using var transaction = db.Database.BeginTransaction();
                // Serialize booking changes for this seat across open application windows.
                db.Seats.FromSqlInterpolated($"SELECT * FROM \"CoWorkly\".\"Seats\" WHERE \"Id\" = {seat.SeatId} FOR UPDATE")
                    .AsNoTracking().ToList();
                var now = DateTime.UtcNow;
                var active = db.Bookings.FirstOrDefault(b => b.SeatId == seat.SeatId && b.StartTime <= now && b.EndTime > now);
                if (seat.Status == SeatStatus.MyBooking && active?.UserId == user.Id && active.Id == seat.BookingId)
                {
                    db.Bookings.Remove(active);
                    message = $"Бронирование отменено. Место {seat.SeatNumber} снова свободно.";
                }
                else if (seat.Status == SeatStatus.Free && active == null)
                {
                    var end = now.AddHours(2);
                    db.Bookings.Add(new Booking { SeatId = seat.SeatId, UserId = user.Id, StartTime = now, EndTime = end });
                    message = $"Бронирование подтверждено. {SelectedRoom.Name}, место {seat.SeatNumber} — до {end.ToLocalTime():HH:mm}.";
                }
                else
                {
                    message = "Статус места изменился. Проверьте обновлённую схему.";
                }
                db.SaveChanges();
                transaction.Commit();
            }
            catch (Exception ex) when (ex is DbUpdateException or Npgsql.NpgsqlException)
            {
                StatusMessage = "Не удалось подтвердить операцию. Обновите места и проверьте состояние брони.";
                return;
            }
            try { Refresh(); }
            catch (Npgsql.NpgsqlException) { message += " Обновите схему при восстановлении связи."; }
            StatusMessage = message;
        }
    }
    public enum SeatStatus { Free, MyBooking, Busy }

    public partial class SeatDisplay : ObservableObject
    {
        public int? BookingId { get; set; }
        public int SeatId { get; set; }
        public string SeatNumber { get; set; } = string.Empty;
        public int Row { get; set; }
        public int Column { get; set; }
        public SeatStatus Status { get; set; } = SeatStatus.Free;

        private string _displayText = string.Empty;
        public string DisplayText
        {
            get => _displayText;
            set => SetProperty(ref _displayText, value);
        }

        private string _tooltip = string.Empty;
        public string Tooltip
        {
            get => _tooltip;
            set => SetProperty(ref _tooltip, value);
        }

        public Brush StatusColor => Status switch
        {
            SeatStatus.Free => new SolidColorBrush(Color.FromRgb(0xED, 0xEA, 0xE4)),
            SeatStatus.MyBooking => new SolidColorBrush(Color.FromRgb(0xA8, 0xC5, 0xDA)),
            SeatStatus.Busy => new SolidColorBrush(Color.FromRgb(0xE8, 0xB4, 0xB4)),
            _ => new SolidColorBrush(Colors.Gray)
        };

        public Brush TextColor => Status == SeatStatus.Free
            ? new SolidColorBrush(Color.FromRgb(0x6B, 0x70, 0x7B))
            : new SolidColorBrush(Colors.White);
    }
}