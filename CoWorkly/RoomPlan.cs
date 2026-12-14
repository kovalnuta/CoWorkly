using System.IO;
using System.Xml.Linq;
using SharpVectors.Dom.Svg;

namespace CoWorkly;

internal sealed record SeatBox(double X, double Y, double Width, double Height);

internal sealed record RoomPlan(double Width, double Height,
    IReadOnlyDictionary<string, SeatBox> Seats, XDocument Background)
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XName Label = XNamespace.Get("http://www.inkscape.org/namespaces/inkscape") + "label";

    internal static RoomPlan Read(Stream stream)
    {
        var document = XDocument.Load(stream);
        var root = document.Root ?? throw new InvalidDataException("Пустой SVG");
        var bounds = ((string?)root.Attribute("viewBox") ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (root.Name != Svg + "svg" || bounds.Length != 4 || bounds[0] != "0" || bounds[1] != "0"
            || !int.TryParse(bounds[2], out var width) || !int.TryParse(bounds[3], out var height)
            || width <= 0 || height <= 0)
            throw new InvalidDataException("Неверный viewBox");

        var layer = root.Descendants(Svg + "g").Single(g => (string?)g.Attribute(Label) == "Места · свободны");
        var seats = new Dictionary<string, SeatBox>();
        foreach (var group in layer.Elements(Svg + "g"))
        {
            var number = (string?)group.Attribute(Label);
            var rect = group.Elements(Svg + "rect").First();
            double x = (double?)rect.Attribute("x") ?? 0, y = (double?)rect.Attribute("y") ?? 0;
            double w = (double?)rect.Attribute("width") ?? 0, h = (double?)rect.Attribute("height") ?? 0;
            // Inkscape обычно записывает перемещение слоя как translate на группе.
            foreach (var transform in rect.AncestorsAndSelf().Attributes("transform"))
            {
                var m = new SvgTransformList(transform.Value).TotalMatrix;
                if (m.B != 0 || m.C != 0)
                    throw new InvalidDataException("Поворот кнопок мест не поддерживается");
                x = x * m.A + m.E;
                y = y * m.D + m.F;
                w *= m.A;
                h *= m.D;
            }
            if (string.IsNullOrWhiteSpace(number) || !(x >= 0 && y >= 0 && w > 0 && h > 0
                && x + w <= width && y + h <= height) || !seats.TryAdd(number, new(x, y, w, h)))
                throw new InvalidDataException($"Некорректное место {number}");
        }
        layer.Remove();
        return new(width, height, seats, document);
    }
}
