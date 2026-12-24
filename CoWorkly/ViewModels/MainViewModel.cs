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
        [ObservableProperty] private int _currentLevel = 1; // 1=этажи, 2=комнаты, 3=места

        [ObservableProperty] private Floor? _selectedFloor;
        [ObservableProperty] private Room? _selectedRoom;

        [ObservableProperty] private ObservableCollection<Floor> _floors = new();
        [ObservableProperty] private ObservableCollection<Room> _rooms = new();
        [ObservableProperty] private ObservableCollection<SeatDisplay> _seats = new();

        [ObservableProperty] private string _currentUserName = "Гость";
        [ObservableProperty] private string _statusMessage = "Выберите этаж";
        [ObservableProperty] private string _breadcrumb = "🏢 Коворкинг";

        [ObservableProperty] private int _maxRow = 1;
        [ObservableProperty] private int _maxColumn = 1;

        public event Action? MapChanged;

        [ObservableProperty] private bool _canBook;
        [ObservableProperty] private bool _canNavigate = true;
        [ObservableProperty] private string _periodText = "";
        [ObservableProperty] private string _syncText = "";
        [ObservableProperty] private Reservation[] _myBookings = [];

        private DateTime? planned;
        private BookingSchedule? snapshot;
        private CancellationTokenSource? reading;
        private bool expired;
        private bool closed;
        private readonly int userId = Session.CurrentUser?.Id ?? 0;

        public MainViewModel()
        {
            if (Session.CurrentUser is { } user) CurrentUserName = $"{user.Username} ({user.Role})";
            LoadDirectory(null);
        }

        private void LoadDirectory(Floor? floor)
        {
            if (!CanNavigate) return;
            try
            {
                using var scope = App.ServiceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (floor == null)
                    Floors = new(db.Floors.AsNoTracking().OrderBy(f => f.Number).ToList());
                else
                    Rooms = new(db.Rooms.AsNoTracking().Where(r => r.FloorId == floor.Id)
                        .OrderBy(r => r.Name).ToList());
            }
            catch (Exception ex) when (DatabaseErrors.Handles(ex))
            {
                StatusMessage = DatabaseErrors.Describe(ex);
                return;
            }
            SelectedFloor = floor;
            CurrentLevel = floor == null ? 1 : 2;
            Breadcrumb = floor == null ? "Коворкинг" : $"Коворкинг   / Этаж {floor.Number}";
            StatusMessage = floor == null ? $"Доступно этажей: {Floors.Count}" : $"Комнат на этаже: {Rooms.Count}";
            MapChanged?.Invoke();
        }

        [RelayCommand]
        private void SelectFloor(Floor floor) => LoadDirectory(floor);

        [RelayCommand]
        private async Task SelectRoomAsync(Room room)
        {
            if (CurrentLevel != 2) return;
            SelectedRoom = room;
            CurrentLevel = 3;
            Breadcrumb = $"Коворкинг   / Этаж {SelectedFloor?.Number} / {room.Name}";
            Seats = new();
            MyBookings = [];
            snapshot = null;
            expired = false;
            planned = null;
            PeriodText = "Сейчас · 2 часа";
            SyncText = StatusMessage = "Загружаем места…";
            MapChanged?.Invoke();
            await ReadRoomAsync();
        }

        [RelayCommand]
        private void GoBack()
        {
            if (!CanNavigate) return;
            if (CurrentLevel == 3)
            {
                reading?.Cancel();
                SelectedRoom = null;
                CanBook = false;
                CurrentLevel = 2;
                Breadcrumb = $"Коворкинг   / Этаж {SelectedFloor?.Number}";
                StatusMessage = $"Комнат на этаже: {Rooms.Count}";
                MapChanged?.Invoke();
            }
            else if (CurrentLevel == 2) LoadDirectory(null);
        }

        public void Close()
        {
            closed = true;
            reading?.Cancel();
        }

        [RelayCommand]
        private async Task RefreshAsync()
        {
            if (!CanNavigate) return;
            if (CurrentLevel == 3) await ReadRoomAsync();
            else LoadDirectory(SelectedFloor);
        }

        public Task PollAsync() => CanNavigate && !expired && reading == null && CurrentLevel == 3
            ? ReadRoomAsync(background: true) : Task.CompletedTask;

        public async Task SetStartAsync(DateTime? start)
        {
            if (!CanNavigate || CurrentLevel != 3) return;
            expired = false;
            planned = start;
            PeriodText = start is { } utc ? BookingSchedule.Format(utc, utc + BookingSchedule.Duration)
                : "Сейчас · 2 часа";
            await ReadRoomAsync();
        }

        private async Task ReadRoomAsync(bool background = false, string? result = null)
        {
            if (closed || SelectedRoom is not { } room) return;
            reading?.Cancel();
            using var request = new CancellationTokenSource();
            reading = request;
            var recovered = !CanBook;
            if (!background)
            {
                CanBook = false;
                SyncText = "Обновляем места…";
            }
            BookingSchedule? data;
            try
            {
                using var scope = App.ServiceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                data = await BookingSchedule.ReadAsync(db, room.Id, userId, planned, request.Token);
            }
            catch (Exception ex) when (DatabaseErrors.Handles(ex))
            {
                if (request.IsCancellationRequested) return;
                CanBook = false;
                SyncText = "Данные неактуальны. Повтор через 10 секунд.";
                StatusMessage = (result == null ? "" : result + " ") + DatabaseErrors.Describe(ex);
                return;
            }
            finally
            {
                if (reading == request) reading = null;
            }
            if (request.IsCancellationRequested) return;
            if (data == null)
            {
                CanBook = false;
                expired = true;
                SyncText = "Начало уже прошло. Выберите другой период или нажмите «Сейчас».";
                StatusMessage = result ?? SyncText;
                return;
            }

            var changed = snapshot == null || !snapshot.Seats.SequenceEqual(data.Seats);
            if (snapshot == null || !snapshot.Mine.SequenceEqual(data.Mine)) MyBookings = data.Mine;
            snapshot = data;
            if (changed)
            {
                Seats = new(data.Seats.Select(ToDisplay));
                MaxRow = Seats.Select(s => s.Row).DefaultIfEmpty(1).Max();
                MaxColumn = Seats.Select(s => s.Column).DefaultIfEmpty(1).Max();
                MapChanged?.Invoke();
            }
            CanBook = CanNavigate;
            SyncText = $"Обновлено в {DateTime.Now:HH:mm:ss} · каждые 10 с";
            if (!background || changed || recovered)
                StatusMessage = result ?? $"Свободно на 2 часа: {Seats.Count(s => s.Status == SeatStatus.Free)} из {Seats.Count}";
        }

        private SeatDisplay ToDisplay(SeatSlot slot)
        {
            var b = slot.Conflict;
            var mine = b?.UserId == userId;
            return new SeatDisplay
            {
                SeatId = slot.Id, SeatNumber = slot.Number, Row = slot.Row, Column = slot.Column,
                BookingId = b?.Id,
                Status = b == null ? SeatStatus.Free : mine ? SeatStatus.MyBooking : SeatStatus.Busy,
                DisplayText = b == null ? slot.Number : mine ? "✓" : "×",
                Tooltip = b == null ? "" : (mine ? "Ваша бронь" : $"Занято · {b.Username}") + $"\n{b.Period}"
            };
        }

        public async Task ChangeBookingAsync(int seatId, int? bookingId)
        {
            if (!CanBook || !CanNavigate || SelectedRoom == null || Session.CurrentUser?.Id != userId) return;
            if (bookingId is int id
                ? snapshot?.Mine.Any(b => b.Id == id && b.SeatId == seatId) != true
                : !Seats.Any(s => s.SeatId == seatId && s.Status == SeatStatus.Free)) return;

            reading?.Cancel();
            CanNavigate = CanBook = false;
            SyncText = "Сохраняем изменения…";
            string result;
            try
            {
                using var scope = App.ServiceProvider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                result = bookingId is int key
                    ? await BookingSchedule.CancelAsync(db, userId, seatId, key)
                    : await BookingSchedule.ReserveAsync(db, userId, seatId, planned);
            }
            catch (Exception ex) when (DatabaseErrors.Handles(ex))
            {
                result = DatabaseErrors.Describe(ex, writing: true);
            }
            finally { CanNavigate = true; }
            await ReadRoomAsync(result: result);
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