using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using SharpVectors.Converters;
using SharpVectors.Renderers.Wpf;

namespace CoWorkly;

public partial class MainWindow
{
    private sealed record NavigationArt(NavigationPlan Plan, DrawingImage Image);
    private readonly Dictionary<string, NavigationArt> navigationCache = new();

    internal static DrawingImage RenderSvg(XDocument document)
    {
        using var reader = new FileSvgReader(new WpfDrawingSettings
        {
            IncludeRuntime = false, TextAsGeometry = false, EnsureViewboxSize = true
        });
        using var xml = new MemoryStream();
        document.Save(xml);
        xml.Position = 0;
        var drawing = reader.Read(xml);
        if (drawing is null || drawing.Bounds.IsEmpty) throw new InvalidDataException("Пустая схема");
        var image = new DrawingImage(drawing);
        if (image.CanFreeze) image.Freeze();
        return image;
    }

    private void PlaceSvg(DrawingImage image, double width, double height)
    {
        Map.Width = width;
        Map.Height = height;
        Place(new Image { Source = image, Width = width, Height = height,
            Stretch = Stretch.Fill, IsHitTestVisible = false }, 0, 0);
    }

    private NavigationPlan? ShowNavigation(int? floor = null)
    {
        var file = floor.HasValue ? $"Floors/{floor:00}-floor.svg" : "Building/00-building.svg";
        try
        {
            if (!navigationCache.TryGetValue(file, out var art))
            {
                var document = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "Assets", file));
                var plan = NavigationPlan.Read(document, floor is null);
                art = new(plan, RenderSvg(document));
                navigationCache.Add(file, art);
            }
            PlaceSvg(art.Image, art.Plan.Width, art.Plan.Height);
            return art.Plan;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Trace.TraceWarning("Ошибка схемы {0}: {1}", file, ex.Message);
            Place(Label("Схема недоступна. Выберите объект в списке справа.", 16, "#47584D"), 20, 40);
            return null;
        }
    }

    private void AddTarget(MapTarget target, string title, Action open, Action<bool>? preview = null)
    {
        static StreamGeometry Shape(MapPoint[] points)
        {
            var shape = new StreamGeometry();
            using (var ctx = shape.Open())
            {
                ctx.BeginFigure(new Point(points[0].X, points[0].Y), true, true);
                foreach (var p in points.Skip(1)) ctx.LineTo(new Point(p.X, p.Y), true, false);
            }
            shape.Freeze();
            return shape;
        }

        var area = new System.Windows.Shapes.Path { Data = Shape(target.Outline), Fill = Brushes.Transparent,
            Cursor = Cursors.Hand, ToolTip = title, StrokeThickness = 1.5 };
        Map.Children.Add(area);
        // Над видимой подписью SVG расположена прозрачная клавиатурная кнопка.
        var bounds = Shape(target.Badge).Bounds;
        var badge = new Button { Width = bounds.Width, Height = bounds.Height, Cursor = Cursors.Hand,
            ToolTip = title, Style = (Style)FindResource("MapButton"), Background = Brushes.Transparent, Opacity = 0 };
        AutomationProperties.SetName(badge, title);
        Panel.SetZIndex(badge, 1);
        Place(badge, bounds.Left, bounds.Top);
        var highlight = Ink(Model.CurrentLevel == 1 ? "#6059AB80" : "#6059AB80");
        var edge = Model.CurrentLevel == 1 ? Ink("#2E7052") : null;
        void Update()
        {
            bool active = area.IsMouseOver || badge.IsMouseOver || badge.IsKeyboardFocused;
            area.Fill = active ? highlight : Brushes.Transparent;
            area.Stroke = active ? edge : null;
            preview?.Invoke(active);
        }
        area.MouseEnter += (_, _) => Update();
        area.MouseLeave += (_, _) => Update();
        badge.MouseEnter += (_, _) => Update();
        badge.MouseLeave += (_, _) => Update();
        badge.GotKeyboardFocus += (_, _) => Update();
        badge.LostKeyboardFocus += (_, _) => Update();
        area.MouseLeftButtonUp += (_, e) => { e.Handled = true; open(); };
        badge.Click += (_, _) => open();
    }
}
