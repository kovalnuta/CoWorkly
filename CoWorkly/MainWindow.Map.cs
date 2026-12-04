using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using CoWorkly.ViewModels;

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

    private void Block(double x, double y, double width, double height, string color)
    {
        Place(new Border { Width = width, Height = height, Background = Ink(color),
            IsHitTestVisible = false }, x, y);
    }

    private static TextBlock Label(string text, double size, string color) => new()
    {
        Text = text, FontSize = size, FontWeight = FontWeights.SemiBold,
        Foreground = Ink(color), TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center
    };

    private Button Tile(double x, double y, double width, double height, object content,
        string background, string outline, string name, Action action)
    {
        var button = new Button { Width = width, Height = height, Content = content,
            Background = Ink(background), BorderBrush = Ink(outline), Style = (Style)FindResource("MapButton"),
            ToolTip = name };
        AutomationProperties.SetName(button, name);
        button.Click += (_, _) => action();
        Place(button, x, y);
        return button;
    }

    private void RenderMap()
    {
        selectedSeat = null;
        Map.Children.Clear();
        RoomDirectory.Children.Clear();
        MapSurface.Background = Ink(Model.CurrentLevel != 3 ? "#F0EEE6" : "#193D33");
        var backdrop = (Grid)MapSurface.Child;
        if (backdrop.Background.IsFrozen) backdrop.Background = backdrop.Background.Clone();
        backdrop.Background.Opacity = Model.CurrentLevel != 3 ? 0.06 : 1;
        Map.Width = 560;
        Map.Height = 340;
        BackButton.Visibility = Model.CurrentLevel == 1 ? Visibility.Collapsed : Visibility.Visible;
        SeatTools.Visibility = Model.CurrentLevel == 3 ? Visibility.Visible : Visibility.Collapsed;
        BookButton.Visibility = Visibility.Collapsed;
        switch (Model.CurrentLevel)
        {
            case 1: DrawBuilding(); break;
            case 2: DrawFloor(); break;
            case 3: DrawSeats(); break;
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
        var building = new BuildingElevation(floors);
        Map.Width = building.Width;
        Map.Height = building.Height;
        building.Draw(Map, floor => Model.SelectFloorCommand.Execute(floor), floor =>
        {
            if (Model.CurrentLevel != 1) return;
            DetailTitle.Text = floor == null ? "Выберите этаж" : $"Этаж {floor.Number}";
            DetailText.Text = floor?.Description ?? "Нажмите на этаж здания, чтобы открыть план комнат.";
        });
    }
    private void DrawFloor()
    {
        PageTitle.Text = $"План этажа {Model.SelectedFloor?.Number}";
        DetailTitle.Text = "Комнаты этажа";
        DetailText.Text = Model.Rooms.Count == 0 ? "На этаже пока нет комнат." :
            "Выберите комнату на плане или в списке.";
        var plan = new FloorCutaway(Model.Rooms.ToArray(), Model.SelectedFloor!.Number);
        Map.Width = plan.Width;
        Map.Height = plan.Height;
        plan.Draw(Map, room => Model.SelectRoomCommand.Execute(room));
        foreach (var room in Model.Rooms)
        {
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
        DetailText.Text = Model.Seats.Count == 0 ? "В этой комнате пока нет мест." :
            "Выберите кресло на схеме. Свободное место можно забронировать на два часа.";
        var columns = Model.Seats.Select(s => s.Column).Distinct().Order().ToArray();
        var rows = Model.Seats.Select(s => s.Row).Distinct().Order().ToArray();
        int columnCount = columns.Length == 0 ? 1 : columns[^1]-columns[0]+1;
        Map.Width = Math.Max(420, 116 + 72 * columnCount);
        Map.Height = Math.Max(240, 104 + 70 * (rows.Length == 0 ? 1 : rows[^1]-rows[0]+1));
        double left = (Map.Width - 72 * columnCount)/2 + 16;
        Block(32, 24, Map.Width - 64, 4, "#A8CEB8");
        Place(Label("Окна", 13, "#CCDFD1"), Map.Width / 2 - 18, 30);
        foreach (var row in rows)
            Place(Label($"{row} ряд", 12, "#CBDCD0"), 5, 85 + (row - rows[0]) * 70);
        foreach (var seat in Model.Seats)
        {
            var mine = seat.Status == SeatStatus.MyBooking;
            var busy = seat.Status == SeatStatus.Busy;
            var bg = mine ? "#F3C77F" : busy ? "#52695F" : "#D1E6D5";
            var fg = busy ? "#EDF3EE" : "#1B3C31";
            var chair = new StackPanel();
            var number = Label((mine ? "✓ " : busy ? "× " : "") + seat.SeatNumber, 13, fg);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            chair.Children.Add(number);
            chair.Children.Add(new Border { Height=4, Margin=new Thickness(2,6,2,0), CornerRadius=new CornerRadius(2), Background=Ink(busy ? "#95A79C" : "#779885") });
            var description = seat.Status == SeatStatus.Free ? "Свободно" : seat.Tooltip;
            var button = Tile(left+(seat.Column-columns[0])*72, 72+(seat.Row-rows[0])*70, 64, 51, chair,
                bg, bg, $"Место {seat.SeatNumber}. {description}", () => SelectOnMap(seat));
            button.Tag = seat;
            button.Padding = new Thickness(2);
        }
        Place(Label("↑  Вход в комнату", 13, "#D5E6D7"), Map.Width / 2 - 58, Map.Height - 24);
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

    private void Booking_Click(object sender, RoutedEventArgs e)
    {
        if (selectedSeat is not { } seat) return;
        Model.ChangeBooking(seat);
        var refreshed = Model.Seats.FirstOrDefault(s => s.SeatId == seat.SeatId);
        if (refreshed != null) SelectOnMap(refreshed);
    }
}
