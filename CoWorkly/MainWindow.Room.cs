using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace CoWorkly;

public partial class MainWindow
{
    // Координаты мебели и кнопок рассчитываются из одних и тех же рядов и колонок.
    private void DrawRoomInterior(int[] rows, int[] columns)
    {
        string type = Model.SelectedRoom?.Type ?? "open_space";
        bool sofas = type is "lounge" or "garden" or "listening" or "reception";
        bool sharedTable = type is "meeting_room" or "kitchen" or "studio" or "workshop" or "library";
        const double pitch = 86;
        int columnCount = Math.Max(1, columns.Length);
        int rowCount = Math.Max(1, rows.Length);
        double seatWidth = sofas ? 76 : 48;
        Map.Width = Math.Max(410, 112 + columnCount * pitch);
        Map.Height = 170 + rowCount * 75;
        double left = (Map.Width - columnCount * pitch) / 2;
        double span = columnCount * pitch;

        // Стены, оконный проём и открытая дверь задают границы комнаты.
        Fixture(12, 14, Map.Width - 24, Map.Height - 34, "#53635B", 5);
        var floor = Fixture(19, 21, Map.Width - 38, Map.Height - 48, FloorCutaway.FloorColor(type), 2);
        var grain = new GeometryDrawing(null, new Pen(Ink("#28917A60"), 1),
            Geometry.Parse("M0,0 H80 M28,0 V15 M0,15 H80 M66,15 V30"));
        floor.Background = new DrawingBrush(new DrawingGroup { Children = {
            new GeometryDrawing(floor.Background, null, new RectangleGeometry(new Rect(0,0,80,30))), grain } })
        { TileMode = TileMode.Tile, Viewport = new Rect(0,0,80,30), ViewportUnits = BrushMappingMode.Absolute };
        double window = Map.Width / 2 - 60;
        Fixture(window, 14, 120, 7, "#DFF1EF", 1);
        Fixture(window + 58, 14, 3, 7, "#849D98", 0);
        double door = Map.Width / 2 - 20;
        Fixture(door, Map.Height - 28, 40, 10, "#EEE8DB", 0);
        Fixture(door, Map.Height - 62, 4, 38, "#A38261", 1);
        Place(Label("Вход", 11, "#47584D"), door + 6, Map.Height - 18);

        var swing = new System.Windows.Shapes.Path
        {
            Data = Geometry.Parse("M0,0 A36,36 0 0 1 36,36"),
            Stroke = Ink("#907D65"), StrokeThickness = 1, IsHitTestVisible = false
        };
        Place(swing, door + 2, Map.Height - 61);
        if (sofas)
            Fixture(left - 12, 72, span + 24, rowCount * 75 + 10, "#DFCEB1", 14);
        DrawFrontFurniture(type);
        Plant(Map.Width - 53, 38);
        if (type == "garden") Plant(37, Map.Height - 62);

        for (int r = 0; r < rows.Length; r++)
        {
            double y = 89 + r * 75;
            if (sofas)
            {
                Fixture(left, y - 9, span, 55, "#718374", 12);
                Fixture(left + span / 2 - 33, y + 49, 66, 15, "#AC8361", 7);
                Fixture(left + span / 2 - 30, y + 50, 60, 12, "#CDA882", 6);
                Fixture(left + span / 2 + 11, y + 51, 9, 9, "#F2EADC", 5);
            }
            else if (sharedTable && r % 2 == 0)
            {
                Fixture(left + 3, y + 35, span - 6, 39, "#9B795C", 10);
                Fixture(left + 6, y + 37, span - 12, 33, "#E4C8A1", 8);
                Fixture(left + span / 2 - 9, y + 46, 18, 12, "#90A597", 4);
            }
        }

        foreach (var seat in Model.Seats)
        {
            int row = Array.BinarySearch(rows, seat.Row);
            int column = Array.BinarySearch(columns, seat.Column);
            double center = left + (column + 0.5) * pitch;
            double y = 89 + row * 75;
            if (!sofas && !sharedTable && type is not ("presentation" or "photo"))
            {
                Fixture(center - 35, y - 21, 70, 25, "#B28F6B", 4);
                Fixture(center - 33, y - 20, 66, 20, "#E9D1AB", 3);
                if (type is not ("classroom" or "language"))
                    Fixture(center - 13, y - 18, 26, 10, "#5B7068", 2);
            }
            DrawSeat(seat, center - seatWidth / 2, y, seatWidth);
        }
    }

    private Border Fixture(double x, double y, double width, double height, string color, double radius)
    {
        var item = new Border { Width = width, Height = height, Background = Ink(color),
            CornerRadius = new CornerRadius(radius), IsHitTestVisible = false };
        Place(item, x, y);
        return item;
    }

    private void Plant(double x, double y)
    {
        Fixture(x + 2, y + 3, 24, 24, "#B78E70", 12);
        Fixture(x - 1, y + 2, 19, 15, "#678A71", 10);
        Fixture(x + 10, y - 2, 15, 20, "#91A980", 10);
        Fixture(x + 8, y + 11, 18, 12, "#557760", 9);
    }

    private void DrawFrontFurniture(string type)
    {
        double center = Map.Width / 2;
        switch (type)
        {
            case "classroom": case "language": case "presentation": case "photo":
                Fixture(center - 74, 30, 148, 10, type == "photo" ? "#F7F2E8" : "#47645A", 3);
                break;
            case "library":
                Fixture(37, 32, 132, 22, "#956F50", 2);
                for (int i = 0; i < 13; i++)
                    Fixture(41 + i * 9, 35, 7, 15, i % 2 == 0 ? "#86A093" : "#CEAA7F", 1);
                break;
            case "kitchen": case "recording": case "listening": case "electronics":
                Fixture(37, 32, 120, 25, "#E6DFCB", 4);
                Fixture(44, 35, 36, 18, "#849C97", 4);
                Fixture(102, 35, 36, 18, "#46544F", 3);
                break;
        }
    }
}
