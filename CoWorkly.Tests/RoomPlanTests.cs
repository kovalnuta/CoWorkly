using CoWorkly.Data;
using Xunit;

namespace CoWorkly.Tests;

public class RoomPlanTests
{
    [Fact]
    public void PublishedPlansMatchDirectoryAndRemoveStaticSeats()
    {
        foreach (var room in BuildingDirectory.Rooms)
        {
            using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Assets", "Rooms", $"{room.Number}.svg"));
            var plan = RoomPlan.Read(file);
            Assert.Equal(room.Rows * room.Columns, plan.Seats.Count);
            for (var i = 1; i <= plan.Seats.Count; i++)
                Assert.Contains($"{room.Prefix}{i}", plan.Seats.Keys);
            Assert.DoesNotContain("Места · свободны", plan.Background.ToString());
        }
    }

    [Fact]
    public void MovingSeatGroupInInkscapeMovesButton()
    {
        using var file = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("""
            <svg xmlns="http://www.w3.org/2000/svg" xmlns:i="http://www.inkscape.org/namespaces/inkscape" viewBox="0 0 200 200">
              <g i:label="Места · свободны">
                <g i:label="P1" transform="translate(10,20)">
                  <rect x="1" y="2" width="48" height="38"/>
                </g>
              </g>
            </svg>
            """));
        Assert.Equal(new SeatBox(11, 22, 48, 38), RoomPlan.Read(file).Seats["P1"]);
    }
}
