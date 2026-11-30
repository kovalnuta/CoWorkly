using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CoWorkly.Services;

internal static class SnapshotPipeProtocol
{
    internal const int MaxPayload = 1024;
    internal const int MaxSeats = 512;
    internal const int HeaderSize = sizeof(uint);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Converters = { new JsonStringEnumConverter<RoomSeatState>(allowIntegerValues: false) }
    };

    internal static byte[] Encode(RoomSeatSnapshot seat)
    {
        Validate(seat);
        var payload = JsonSerializer.SerializeToUtf8Bytes(seat, Json);
        if (payload.Length > MaxPayload)
            throw new InvalidDataException("Frame exceeds the maximum payload.");

        var frame = new byte[HeaderSize + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(frame, (uint)payload.Length);
        payload.CopyTo(frame, HeaderSize);
        return frame;
    }

    internal static async Task<RoomSeatSnapshot?> ReadAsync(
        Stream stream, Action<string> observe, CancellationToken cancellationToken)
    {
        var header = new byte[HeaderSize];
        if (!await FillAsync(stream, header, "header", allowEof: true, observe, cancellationToken))
            return null;

        var length = BinaryPrimitives.ReadUInt32BigEndian(header);
        if (length is 0 or > MaxPayload)
            throw new InvalidDataException($"Invalid payload length {length} (limit {MaxPayload}).");

        var payload = new byte[(int)length];
        await FillAsync(stream, payload, "payload", allowEof: false, observe, cancellationToken);
        try
        {
            var seat = JsonSerializer.Deserialize<RoomSeatSnapshot>(payload, Json);
            Validate(seat);
            return seat;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("Invalid snapshot JSON.", ex);
        }
    }

    private static async Task<bool> FillAsync(
        Stream stream, Memory<byte> buffer, string part, bool allowEof,
        Action<string> observe, CancellationToken cancellationToken)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var requested = buffer.Length - offset;
            var read = await stream.ReadAsync(buffer[offset..], cancellationToken);
            observe($"READ part={part} requested={requested} bytes={read}");
            if (read == 0)
            {
                if (allowEof && offset == 0)
                    return false;
                throw new InvalidDataException($"EOF inside {part} ({offset}/{buffer.Length} bytes).");
            }
            offset += read;
        }
        return true;
    }

    private static void Validate(RoomSeatSnapshot? seat)
    {
        if (seat is null || seat.SeatId <= 0 || string.IsNullOrWhiteSpace(seat.Number)
            || seat.Number.Length > 128 || !Enum.IsDefined(seat.Status))
            throw new InvalidDataException("Invalid seat snapshot record.");
    }
}
