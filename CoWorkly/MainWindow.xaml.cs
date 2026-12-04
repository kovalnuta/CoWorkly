using CoWorkly.Models;
using CoWorkly.ViewModels;
using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace CoWorkly
{
    public partial class MainWindow : Window
    {
        public MainWindow()
        {
            InitializeComponent();
            var model = new MainViewModel();
            DataContext = model;
            model.MapChanged += RenderMap;
            RenderMap();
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

        // ============ Chrome (как в LoginWindow) ============

        private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2) { ToggleMaximize(); return; }
            if (e.LeftButton == MouseButtonState.Pressed) DragMove();
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
            => WindowState = WindowState.Minimized;

        private void Maximize_Click(object sender, RoutedEventArgs e) => ToggleMaximize();

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void ToggleMaximize()
            => WindowState = WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            if (WindowState == WindowState.Maximized)
            {
                Root.CornerRadius = new CornerRadius(0);
                Root.Clip = null;
                Root.Effect = null;
            }
            else
            {
                Root.CornerRadius = new CornerRadius(12);
                Root.Clip = new RectangleGeometry(new Rect(0, 0, 10000, 10000), 12, 12);
                Root.Effect = new DropShadowEffect
                {
                    Color = (Color)FindResource("ShadowColor"),   // цвет из Themes/Colors.xaml
                    BlurRadius = 42,
                    ShadowDepth = 0,
                    Opacity = 0.18
                };
            }
        }
    }
}