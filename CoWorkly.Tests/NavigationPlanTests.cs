using System.Xml.Linq;
using CoWorkly.Data;
using Xunit;

namespace CoWorkly.Tests;

public class NavigationPlanTests
{
    [Fact]
    public void BuildingAndFloorTargetsMatchDirectory()
    {
        var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
        var building = NavigationPlan.Read(XDocument.Load(Path.Combine(assets, "Building", "00-building.svg")), true);
        var floors = BuildingDirectory.Rooms.GroupBy(r => r.Number / 100).ToArray();
        Assert.Equal(floors.Select(f => f.Key).Order(), building.Targets.Keys.Order());
        foreach (var floor in floors)
        {
            Assert.Equal(6, building.Targets[floor.Key].Outline.Length);
            var file = Path.Combine(assets, "Floors", $"{floor.Key:00}-floor.svg");
            var plan = NavigationPlan.Read(XDocument.Load(file), false);
            Assert.Equal(floor.Select(r => r.Number).Order(), plan.Targets.Keys.Order());
            foreach (var target in plan.Targets.Values)
                foreach (var p in target.Outline.Concat(target.Badge))
                {
                    Assert.InRange(p.X, 0, plan.Width);
                    Assert.InRange(p.Y, 0, plan.Height);
                }
        }
    }

    [Fact]
    public void SharpVectorsRendersAllPlansOnWindows()
    {
        Exception? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                var assets = Path.Combine(AppContext.BaseDirectory, "Assets");
                foreach (var path in Directory.EnumerateFiles(assets, "*.svg", SearchOption.AllDirectories))
                {
                    using var file = File.OpenRead(path);
                    var doc = Path.GetFileName(Path.GetDirectoryName(path)) == "Rooms"
                        ? RoomPlan.Read(file).Background : XDocument.Load(file);
                    var image = MainWindow.RenderSvg(doc);
                    Assert.True(image.Width > 0 && image.Height > 0, path);
                }
            }
            catch (Exception ex) { error = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        Assert.Null(error);
    }
}
