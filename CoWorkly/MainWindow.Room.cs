using System.Diagnostics;
using System.IO;
using System.Windows.Media;

namespace CoWorkly;

public partial class MainWindow
{
    private sealed record Artwork(int Number, double Width, double Height,
        IReadOnlyDictionary<string, SeatBox> Seats, DrawingImage Image);

    // Храним только открытый план. При обновлении брони меняются только кнопки.
    private Artwork? currentRoom;

    private Artwork? LoadRoom(int number)
    {
        if (currentRoom?.Number == number) return currentRoom;
        var path = Path.Combine(AppContext.BaseDirectory, "Assets", "Rooms", $"{number}.svg");
        try
        {
            using var file = File.OpenRead(path);
            var plan = RoomPlan.Read(file);
            var image = RenderSvg(plan.Background);
            return currentRoom = new(number, plan.Width, plan.Height, plan.Seats, image);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Ошибки разбора SVG, включая исключения библиотеки, не должны блокировать бронь.
            Trace.TraceWarning("Ошибка схемы {0}: {1}", path, ex.Message);
            return null;
        }
    }

    private void DrawRoomInterior()
    {
        var name = Model.SelectedRoom?.Name ?? "";
        var separator = name.IndexOf(':');
        var plan = separator > 0 && int.TryParse(name.AsSpan(0, separator), out var number)
            ? LoadRoom(number) : null;
        if (plan != null && plan.Seats.Count == Model.Seats.Count
            && Model.Seats.All(s => plan.Seats.ContainsKey(s.SeatNumber)))
        {
            PlaceSvg(plan.Image, plan.Width, plan.Height);
            foreach (var seat in Model.Seats)
            {
                var box = plan.Seats[seat.SeatNumber];
                DrawSeat(seat, box.X, box.Y, box.Width, box.Height);
            }
            return;
        }

        // Для нестандартной базы или отсутствующего файла оставляем доступ ко всем местам.
        var rows = Model.Seats.Select(s => s.Row).Distinct().Order().ToArray();
        var columns = Model.Seats.Select(s => s.Column).Distinct().Order().ToArray();
        Map.Width = Math.Max(410, 80 + columns.Length * 86);
        Map.Height = 120 + rows.Length * 64;
        Place(Label("План недоступен. Места показаны по рядам.", 14, "#47584D"), 24, 20);
        foreach (var seat in Model.Seats)
            DrawSeat(seat, 40 + Array.BinarySearch(columns, seat.Column) * 86,
                64 + Array.BinarySearch(rows, seat.Row) * 64, 76, 38);
    }
}
