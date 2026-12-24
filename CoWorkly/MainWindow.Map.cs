using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CoWorkly.ViewModels;
using CoWorkly.Data;

namespace CoWorkly;

public partial class MainWindow
{
    private MainViewModel Model => (MainViewModel)DataContext;
    private SeatDisplay? selectedSeat;

    private static SolidColorBrush Ink(string hex) =>
        (SolidColorBrush)new BrushConverter().ConvertFromString(hex)!;

    private void Place(FrameworkElement element, double x, double y)
    {
        Canvas.SetLeft(element, x);
        Canvas.SetTop(element, y);
        Map.Children.Add(element);
    }

    private static TextBlock Label(string text, double size, string color) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.SemiBold,
        Foreground = Ink(color), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    private Button SeatTile(double x, double y, double width, double height, object content,
        Brush background, string name, Action action)
    {
        var button = new Button { Width = width, Height = height, Content = content,
            Background = background, BorderBrush = background, Style = (Style)FindResource("MapSeatButton"),
            ToolTip = name };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        Place(button, x, y);
        return button;
    }

    private void RenderMap()
    {
        var previous = selectedSeat;
        selectedSeat = null;
        SchedulePanel.Visibility = Model.CurrentLevel == 3 ? Visibility.Visible : Visibility.Collapsed;
        RetryDirectory.Visibility = Model.CurrentLevel < 3 ? Visibility.Visible : Visibility.Collapsed;
        if (Model.CurrentLevel != 3)
        {
            ScheduleEditor.IsExpanded = false;
            PlanDate.SelectedDate = DateTime.Today;
            PlanError.Text = "";
        }
        Map.Children.Clear();
        RoomDirectory.Children.Clear();
        MapSurface.Background = Ink("#F0EEE6");
        Map.Width = 560;
        Map.Height = 340;
        BackButton.Visibility = Model.CurrentLevel == 1 ? Visibility.Collapsed : Visibility.Visible;
        SeatTools.Visibility = Model.CurrentLevel == 3 ? Visibility.Visible : Visibility.Collapsed;
        BookButton.Visibility = Visibility.Collapsed;
        switch (Model.CurrentLevel)
        {
            case 1: DrawBuilding(); break;
            case 2: DrawFloor(); break;
            case 3:
                DrawSeats();
                if (previous != null && Model.Seats.FirstOrDefault(s => s.SeatId == previous.SeatId
                    && s.Status == previous.Status && s.BookingId == previous.BookingId) is { } current)
                    SelectOnMap(current);
                break;
        }
    }

    private void DrawBuilding()
    {
        PageTitle.Text = "Схема здания";
        DetailTitle.Text = "Выберите этаж";
        DetailText.Text = Model.Floors.Count == 0 ? "В здании пока нет доступных этажей." :
            "Нажмите на этаж здания, чтобы открыть план комнат.";
        var floors = Model.Floors.OrderBy(f => f.Number).ToArray();
        if (floors.Length == 0) return;
        var building = ShowNavigation();
        foreach (var floor in floors)
        {
            var title = $"Этаж {floor.Number}. {floor.Description}";
            void Open() => Model.SelectFloorCommand.Execute(floor);
            if (building != null && building.Targets.TryGetValue(floor.Number, out var target))
            {
                AddTarget(target, title, Open, active =>
                {
                    if (Model.CurrentLevel != 1) return;
                    DetailTitle.Text = active ? $"Этаж {floor.Number}" : "Выберите этаж";
                    DetailText.Text = active ? floor.Description : "Нажмите на этаж здания, чтобы открыть план комнат.";
                });
            }
            else
            {
                var link = new Button { Content = $"Этаж {floor.Number}", ToolTip = title,
                    Style = (Style)FindResource("MapButton"), Margin = new Thickness(0,0,0,5) };
                link.Click += (_, _) => Open();
                RoomDirectory.Children.Add(link);
                DetailText.Text = "Выберите этаж в списке или на доступной схеме.";
            }
        }
    }
    private void DrawFloor()
    {
        PageTitle.Text = $"План этажа {Model.SelectedFloor?.Number}";
        DetailTitle.Text = "Комнаты этажа";
        DetailText.Text = Model.Rooms.Count == 0 ? "На этаже пока нет комнат." :
            "Выберите комнату на плане или в списке.";
        var plan = ShowNavigation(Model.SelectedFloor!.Number);
        foreach (var room in Model.Rooms)
        {
            if (plan != null && int.TryParse(room.Name.Split(':')[0], out var number)
                && plan.Targets.TryGetValue(number, out var target))
                AddTarget(target, room.Name, () => Model.SelectRoomCommand.Execute(room));
            var line = new StackPanel();
            line.Children.Add(Label(room.Name, 14, "#234538"));
            line.Children.Add(Label($"Вместимость: {room.Capacity}", 11, "#587263"));
            var link = new Button { Style = (Style)FindResource("MapButton"), Content = line,
                Margin = new Thickness(0,0,0,5), Background = Ink("#F0F4EF"), BorderBrush = Ink("#DDE6DC"),
                Command = Model.SelectRoomCommand, CommandParameter = room };
            AutomationProperties.SetName(link, room.Name);
            RoomDirectory.Children.Add(link);
        }
    }
    private void DrawSeats()
    {
        PageTitle.Text = Model.SelectedRoom?.Name ?? "Места";
        DetailTitle.Text = "Выберите место";
        DetailText.Text = Model.Seats.Count == 0 ? "Нет данных о местах." :
            "Выберите место на плане комнаты. Свободное место можно забронировать на два часа.";
        DrawRoomInterior();
    }

    private void DrawSeat(SeatDisplay seat, double x, double y, double width, double height)
    {
        var mine = seat.Status == SeatStatus.MyBooking;
        var busy = seat.Status == SeatStatus.Busy;
        var bg = (Brush)FindResource(mine ? "MapSeatMine" : busy ? "MapSeatBusy" : "MapSeatFree");
        var fg = busy ? "#EDF3EE" : "#1B3C31";
        var chair = new StackPanel();
        var number = Label(seat.SeatNumber, 13, fg);
        number.HorizontalAlignment = HorizontalAlignment.Center;
        chair.Children.Add(number);
        chair.Children.Add(new Border { Height=4, Margin=new Thickness(2,6,2,0), CornerRadius=new CornerRadius(2), Background=Ink(busy ? "#95A79C" : "#779885") });
        var description = seat.Status == SeatStatus.Free ? "Свободно" : seat.Tooltip;
        var button = SeatTile(x, y, width, height, chair,
            bg, $"Место {seat.SeatNumber}. {description}", () => SelectOnMap(seat));
        button.Tag = seat;
        button.Padding = new Thickness(2);
    }

    private void SelectOnMap(SeatDisplay seat)
    {
        selectedSeat = seat;
        foreach (var button in Map.Children.OfType<Button>())
            button.BorderBrush = button.Tag == seat ? Ink("#FFE390") : button.Background;
        DetailTitle.Text = $"Место {seat.SeatNumber}";
        DetailText.Text = $"Ряд {seat.Row}, место в ряду {seat.Column}.\n" +
            (seat.Status == SeatStatus.Free ? "Свободно. Длительность брони — 2 часа." : seat.Tooltip);
        BookButton.Content = seat.Status == SeatStatus.MyBooking ? "Отменить бронь" : "Забронировать";
        BookButton.Visibility = seat.Status == SeatStatus.Busy ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Booking_Click(object sender, RoutedEventArgs e)
    {
        if (ScheduleEditor.IsExpanded)
        {
            PlanError.Text = "Примените время или закройте выбор периода.";
            return;
        }
        if (selectedSeat is { } seat && seat.Status != SeatStatus.Busy)
            await Model.ChangeBookingAsync(seat.SeatId, seat.BookingId);
    }

    private async void CancelPlan_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: Reservation booking })
            await Model.ChangeBookingAsync(booking.SeatId, booking.Id);
    }

    private void InvalidDate(object sender, DatePickerDateValidationErrorEventArgs e)
    {
        e.ThrowException = false;
        PlanDate.SelectedDate = null;
        PlanError.Text = "Проверьте дату начала.";
    }

    private async void ApplyPlan_Click(object sender, RoutedEventArgs e)
    {
        var utc = BookingSchedule.ParseStart(PlanDate.SelectedDate, PlanTime.Text, TimeZoneInfo.Local);
        if (utc == null || utc <= DateTime.UtcNow)
        {
            PlanError.Text = "Укажите будущую дату и однозначное местное время в формате ЧЧ:ММ.";
            return;
        }
        PlanError.Text = "";
        ScheduleEditor.IsExpanded = false;
        await Model.SetStartAsync(utc);
    }

    private async void Now_Click(object sender, RoutedEventArgs e)
    {
        PlanError.Text = "";
        ScheduleEditor.IsExpanded = false;
        await Model.SetStartAsync(null);
    }
}
