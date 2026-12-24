using CoWorkly.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Xunit;

namespace CoWorkly.Tests;

public class BookingScheduleTests
{
    [Fact]
    public void LocalStartConvertsToUtcAcrossMidnight()
    {
        var zone = TimeZoneInfo.CreateCustomTimeZone("UTC+3", TimeSpan.FromHours(3), "UTC+3", "UTC+3");
        var start = BookingSchedule.ParseStart(new DateTime(2030, 1, 1), "01:30", zone);
        Assert.Equal(new DateTime(2029, 12, 31, 22, 30, 0, DateTimeKind.Utc), start);
        Assert.Equal(DateTimeKind.Utc, start!.Value.Kind);
        Assert.Equal(TimeSpan.FromHours(2), BookingSchedule.Duration);
    }

    [Theory]
    [InlineData("")]
    [InlineData("24:00")]
    [InlineData("12:60")]
    [InlineData("14:01:01")]
    public void InvalidTimesAreRejected(string value) =>
        Assert.Null(BookingSchedule.ParseStart(DateTime.Today, value, TimeZoneInfo.Utc));

    [Fact]
    public void MissingDateAndOverflowAreRejected()
    {
        Assert.Null(BookingSchedule.ParseStart(null, "10:00", TimeZoneInfo.Utc));
        Assert.Null(BookingSchedule.ParseStart(DateTime.MaxValue, "23:59", TimeZoneInfo.Utc));
    }

    [Fact]
    public void ConflictIsDistinctFromUnavailableDatabase()
    {
        var error = new DbUpdateException("private", new PostgresException("private", "ERROR", "ERROR", "23P01"));
        Assert.True(DatabaseErrors.Handles(error));
        Assert.Contains("занято", DatabaseErrors.Describe(error, writing: true));
        Assert.Contains("пересекающиеся", DatabaseErrors.Describe(error, migration: true));
        Assert.DoesNotContain("private", DatabaseErrors.Describe(error));
        Assert.Contains("результат записи", DatabaseErrors.Describe(new TimeoutException(), writing: true));
    }
}
