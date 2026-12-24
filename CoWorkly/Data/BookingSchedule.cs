using System.Globalization;
using CoWorkly.Models;
using Microsoft.EntityFrameworkCore;

namespace CoWorkly.Data;

internal sealed record SeatSlot(int Id, string Number, int Row, int Column, Reservation? Conflict);
public sealed record Reservation(int Id, int SeatId, string Number, int UserId, string Username,
    DateTime Start, DateTime End)
{
    public string Period => BookingSchedule.Format(Start, End);
    public string Caption => $"Место {Number} · {Period}";
}

internal sealed record BookingSchedule(DateTime Start, SeatSlot[] Seats, Reservation[] Mine)
{
    internal static readonly TimeSpan Duration = TimeSpan.FromHours(2);

    internal static string Format(DateTime start, DateTime end) =>
        $"{start.ToLocalTime():dd.MM.yyyy HH:mm} – {end.ToLocalTime():dd.MM.yyyy HH:mm}";

    internal static DateTime? ParseStart(DateTime? date, string time, TimeZoneInfo zone)
    {
        if (date == null || !TimeOnly.TryParseExact(time.Trim(), "HH:mm",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out var clock)) return null;
        var local = DateTime.SpecifyKind(date.Value.Date + clock.ToTimeSpan(), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local) || zone.IsAmbiguousTime(local)) return null;
        var utc = TimeZoneInfo.ConvertTimeToUtc(local, zone);
        return utc <= DateTime.MaxValue - Duration ? utc : null;
    }

    private static Task<DateTime> NowAsync(AppDbContext db, CancellationToken token) =>
        db.Database.SqlQueryRaw<DateTime>("SELECT clock_timestamp() AS \"Value\"").SingleAsync(token);

    internal static async Task<BookingSchedule?> ReadAsync(AppDbContext db, int roomId,
        int userId, DateTime? planned, CancellationToken token)
    {
        var now = await NowAsync(db, token);
        if (planned <= now) return null;
        var start = planned ?? now;
        var end = start + Duration;
        var seats = await db.Seats.AsNoTracking().Where(s => s.RoomId == roomId)
            .OrderBy(s => s.Row).ThenBy(s => s.Column).ToArrayAsync(token);
        // Include all of the user's remaining reservations, even outside the displayed period.
        var bookings = await db.Bookings.Where(b => b.Seat!.RoomId == roomId && b.EndTime > now &&
                (b.UserId == userId || (b.StartTime < end && b.EndTime > start)))
            .OrderBy(b => b.StartTime)
            .Select(b => new Reservation(b.Id, b.SeatId, b.Seat!.Number, b.UserId,
                b.User!.Username, b.StartTime, b.EndTime)).ToArrayAsync(token);
        var conflicts = bookings.Where(b => b.Start < end && b.End > start).ToLookup(b => b.SeatId);
        return new(start, seats.Select(s => new SeatSlot(s.Id, s.Number, s.Row, s.Column,
            conflicts[s.Id].FirstOrDefault())).ToArray(), bookings.Where(b => b.UserId == userId).ToArray());
    }

    internal static async Task<string> ReserveAsync(AppDbContext db, int userId, int seatId, DateTime? planned)
    {
        var now = await NowAsync(db, CancellationToken.None);
        if (planned <= now) return "Время начала уже прошло. Выберите новое время.";
        var start = planned ?? now;
        var end = start + Duration;
        // The exclusion constraint arbitrates concurrent inserts from all clients.
        db.Bookings.Add(new Booking { SeatId = seatId, UserId = userId,
            StartTime = start, EndTime = end, CreatedAt = now });
        await db.SaveChangesAsync();
        return $"Бронь подтверждена. {Format(start, end)}.";
    }

    internal static async Task<string> CancelAsync(AppDbContext db, int userId, int seatId, int bookingId)
    {
        var removed = await db.Bookings.Where(b => b.Id == bookingId && b.SeatId == seatId &&
            b.UserId == userId && b.EndTime > DateTime.UtcNow).ExecuteDeleteAsync();
        return removed == 1 ? "Бронирование отменено." : "Бронь уже недоступна для отмены.";
    }
}
