using System.Globalization;
using System.IO;
using System.Xml.Linq;
using SharpVectors.Dom.Svg;

namespace CoWorkly;

internal readonly record struct MapPoint(double X, double Y);
internal record MapTarget(MapPoint[] Outline, MapPoint[] Badge);

internal record NavigationPlan(double Width, double Height, Dictionary<int, MapTarget> Targets)
{
    private static readonly XNamespace Svg = "http://www.w3.org/2000/svg";
    private static readonly XName Label = XNamespace.Get("http://www.inkscape.org/namespaces/inkscape") + "label";

    internal static NavigationPlan Read(XDocument document, bool building)
    {
        var root = document.Root ?? throw new InvalidDataException("Пустой SVG");
        var size = Numbers(root.Attribute("viewBox"));
        if (size is not [0, 0, > 0, > 0]) throw new InvalidDataException("Неверный viewBox");
        XElement Layer(string name) => root.Descendants(Svg + "g").Single(g => (string?)g.Attribute(Label) == name);
        var labels = Layer(building ? "Подписи" : "Номера комнат");
        var artwork = Layer(building ? "Здание" : "План этажа");
        var targets = new Dictionary<int, MapTarget>();
        foreach (var text in labels.Descendants(Svg + "text"))
        {
            var value = text.Value.Trim();
            if (building && !value.StartsWith("Этаж ")) continue;
            var id = int.Parse(building ? value[5..] : value, CultureInfo.InvariantCulture);
            var rect = text.ElementsBeforeSelf(Svg + "rect").Last();
            var x = (double?)rect.Attribute("x") ?? 0;
            var y = (double?)rect.Attribute("y") ?? 0;
            var w = (double?)rect.Attribute("width") ?? 0;
            var h = (double?)rect.Attribute("height") ?? 0;
            if (!(w > 0 && h > 0)) throw new InvalidDataException("Нет границ подписи");
            var badge = Transform(rect, [new(x,y), new(x+w,y), new(x+w,y+h), new(x,y+h)]);
            MapPoint[] outline;
            if (building)
                outline = Facade(artwork, rect.ElementsBeforeSelf(Svg + "line").Last());
            else
            {
                var room = artwork.Elements(Svg + "g").Single(g =>
                    ((string?)g.Attribute(Label))?.StartsWith($"{id}:", StringComparison.Ordinal) == true);
                outline = Polygon(room.Elements(Svg + "polygon").First());
            }
            targets.Add(id, new(outline, badge));
        }
        if (targets.Count == 0) throw new InvalidDataException("Нет областей выбора");
        return new(size[2], size[3], targets);
    }

    // В исходном экспорте линия подписи выходит из середины правого ребра этажа.
    // Две смежные грани имеют общее вертикальное ребро. Цвет заливки не важен.
    private static MapPoint[] Facade(XElement building, XElement line)
    {
        var start = Transform(line, [new((double)line.Attribute("x1")!, (double)line.Attribute("y1")!)])[0];
        foreach (var side in building.Descendants(Svg + "polygon"))
        {
            var right = Polygon(side);
            if (right.Length != 4 || Math.Abs((right[0].X + right[3].X)/2 - start.X) > .1
                || Math.Abs((right[0].Y + right[3].Y)/2 - start.Y) > .1) continue;
            var left = Polygon(side.ElementsBeforeSelf(Svg + "polygon").Last());
            if (left.Length == 4 && left[1] == right[1] && left[2] == right[2])
                return [left[0], left[1], right[0], right[3], left[2], left[3]];
        }
        throw new InvalidDataException("Не найдены грани этажа");
    }

    private static double[] Numbers(XAttribute? attribute) =>
        (attribute?.Value ?? "").Split([' ', ',', '\n', '\t', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(s => double.Parse(s, CultureInfo.InvariantCulture)).ToArray();

    private static MapPoint[] Polygon(XElement polygon)
    {
        var values = Numbers(polygon.Attribute("points"));
        if (values.Length < 6 || values.Length % 2 != 0) throw new InvalidDataException("Неверный контур");
        var points = new MapPoint[values.Length / 2];
        for (int i = 0; i < points.Length; i++) points[i] = new(values[i*2], values[i*2+1]);
        return Transform(polygon, points);
    }

    private static MapPoint[] Transform(XElement element, MapPoint[] points)
    {
        foreach (var transform in element.AncestorsAndSelf().Attributes("transform"))
        {
            var m = new SvgTransformList(transform.Value).TotalMatrix;
            for (int i = 0; i < points.Length; i++)
            {
                var (x, y) = points[i];
                points[i] = new(m.A*x + m.C*y + m.E, m.B*x + m.D*y + m.F);
            }
        }
        return points;
    }
}
