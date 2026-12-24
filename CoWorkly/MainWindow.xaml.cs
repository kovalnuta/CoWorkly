using CoWorkly.ViewModels;
using System;
using System.Windows;


namespace CoWorkly
{
    public partial class MainWindow : ChromeWindow
    {
        public MainWindow()
        {
            InitializeComponent();
            AdminBookingsButton.Visibility = Session.IsAdmin ? Visibility.Visible : Visibility.Collapsed;
            var model = new MainViewModel();
            DataContext = model;
            model.MapChanged += RenderMap;
            RenderMap();
            var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
            timer.Tick += async (_, _) => await model.PollAsync();
            Closed += (_, _) =>
            {
                timer.Stop();
                model.MapChanged -= RenderMap;
                model.Close();
            };
            timer.Start();
        }

        private void AdminBookings_Click(object sender, RoutedEventArgs e)
        {
            if (Session.IsAdmin)
                new ActiveBookingsWindow { Owner = this }.ShowDialog();
        }

        private async void ExportRoom_Click(object sender, RoutedEventArgs e)
        {
            var viewModel = (MainViewModel)DataContext;
            if (viewModel.SelectedRoom is not { } room || viewModel.Seats.Count == 0)
            {
                viewModel.StatusMessage = "В комнате нет мест для экспорта.";
                return;
            }

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV (*.csv)|*.csv",
                FileName = $"room-{room.Id}.csv",
                AddExtension = true,
                DefaultExt = ".csv"
            };
            if (dialog.ShowDialog(this) != true)
                return;

            if (!viewModel.CanBook) return;
            var snapshot = viewModel.Seats.Select(seat => new CoWorkly.Services.RoomSeatSnapshot(
                seat.SeatId, seat.SeatNumber, seat.Status switch
                {
                    SeatStatus.MyBooking => CoWorkly.Services.RoomSeatState.MyBooking,
                    SeatStatus.Busy => CoWorkly.Services.RoomSeatState.Busy,
                    _ => CoWorkly.Services.RoomSeatState.Free
                })).ToArray();

            try
            {
                await Task.Run(() => CoWorkly.Services.RoomSnapshotExporter.Write(dialog.FileName, snapshot));
                viewModel.StatusMessage = $"CSV сохранён. Мест: {snapshot.Length}.";
            }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
            {
                MessageBox.Show(this, $"Не удалось сохранить CSV.\n{ex.Message}",
                    "Экспорт комнаты", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void Logout_Click(object sender, RoutedEventArgs e)
        {
            try { CoWorkly.Services.RememberedLogin.Local.Forget(); }
            catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException)
            {
                MessageBox.Show(this, "Не удалось удалить сохранённый вход. Проверьте доступ к профилю Windows и повторите выход.",
                    "Выход из аккаунта", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            Session.SignOut();

            var login = new LoginWindow();
            login.Show();
            Close();
        }

    }
}