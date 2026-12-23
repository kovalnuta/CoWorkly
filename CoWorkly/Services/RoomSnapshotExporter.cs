using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json.Serialization;

namespace CoWorkly.Services;

public enum RoomSeatState
{
    Free,
    MyBooking,
    Busy
}

public sealed record RoomSeatSnapshot(
    [property: JsonRequired] int SeatId,
    [property: JsonRequired] string Number,
    [property: JsonRequired] RoomSeatState Status);

public static class RoomSnapshotExporter
{
    public static void Write(
        string destination,
        IEnumerable<RoomSeatSnapshot> seats,
        CancellationToken cancellationToken = default) => WriteWithBuffer(destination, seats, 1024, cancellationToken);

    internal static void WriteWithBuffer(string destination, IEnumerable<RoomSeatSnapshot> seats, int bufferSize, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var target = Path.GetFullPath(destination);
        var directory = Path.GetDirectoryName(target)
            ?? throw new ArgumentException("Укажите путь к CSV-файлу.", nameof(destination));
        var temporary = Path.Combine(directory, $".coworkly-{Guid.NewGuid():N}.tmp");
        var ownsTemporary = false;

        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemporary = true;
                using var writer = new StreamWriter(file, new UTF8Encoding(encoderShouldEmitUTF8Identifier: true, throwOnInvalidBytes: true), bufferSize, leaveOpen: true);
                writer.NewLine = "\r\n";
                writer.WriteLine("seat_id,number,status");

                foreach (var seat in seats)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    writer.WriteLine(string.Join(",", seat.SeatId.ToString(CultureInfo.InvariantCulture),
                        Escape(seat.Number), seat.Status));
                }

                writer.Flush();
                file.Flush(flushToDisk: true);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, target, overwrite: true);
            ownsTemporary = false;
        }
        finally
        {
            if (ownsTemporary)
                File.Delete(temporary);
        }
    }

    private static string Escape(string value)
    {
        var trimmed = value.TrimStart();
        if (value.Length > 0 && value[0] is '\t' or '\r' or '\n' ||
            (trimmed.Length > 0 && trimmed[0] is '=' or '+' or '-' or '@'))
        {
            value = "'" + value;
        }

        return "\"" + value.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }
}
