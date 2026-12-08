using System.Buffers.Binary;
using System.ComponentModel;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace CoWorkly.Services;

internal static class SnapshotPipeDemo
{
    internal const string Mode = "--lab03";
    private const int SenderFailureDelayMs = 1000;
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(6);

    private static readonly RoomSeatSnapshot[] Demo =
    [
        new(101, "A1", RoomSeatState.Free),
        new(102, "A2", RoomSeatState.MyBooking),
        new(103, "A3", RoomSeatState.Busy)
    ];

    internal static async Task<int> RunAsync(string[] args)
    {
        using var timeout = new CancellationTokenSource(Deadline);
        try
        {
            if (args is [Mode, "receive", var pipe, var destination] && ValidPipeName(pipe))
                return await ReceiveAsync(pipe, destination, false, timeout.Token);
            if (args is [Mode, "receive", var closePipe, var closeDestination, "close"]
                && ValidPipeName(closePipe))
                return await ReceiveAsync(closePipe, closeDestination, true, timeout.Token);
            if (args is [Mode, "send", var sendPipe, var scenario] && ValidPipeName(sendPipe)
                && scenario is "normal" or "split" or "hold" or "peer-close"
                    or "truncated" or "oversize" or "stall")
                return await SendAsync(sendPipe, scenario, timeout.Token);

            Log("USAGE --lab03 receive <pipe> <csv> [close] | --lab03 send <pipe> <scenario>");
            return 64;
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            Log("ERROR timeout");
            return 4;
        }
        catch (InvalidDataException ex)
        {
            Log($"ERROR protocol: {ex.Message}");
            return 3;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or ArgumentException)
        {
            Log($"ERROR io: {ex.GetType().Name} 0x{ex.HResult:X8} {ex.Message}");
            return 2;
        }
    }

    private static bool ValidPipeName(string name) =>
        name.Length is > 0 and <= 64 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '-');

    private static async Task<int> ReceiveAsync(
        string name, string destination, bool closeAfterFirst, CancellationToken cancellationToken)
    {
        var received = new List<RoomSeatSnapshot>();
        var ids = new HashSet<int>();
        using (var pipe = new NamedPipeServerStream(name, PipeDirection.In, 1,
            PipeTransmissionMode.Byte, PipeOptions.Asynchronous))
        {
            Log($"OPEN receiver pipe={name}");
            await pipe.WaitForConnectionAsync(cancellationToken);
            ObserveConnection(pipe.SafePipeHandle, receiver: true);

            while (await SnapshotPipeProtocol.ReadAsync(pipe, Log, cancellationToken) is { } seat)
            {
                if (closeAfterFirst)
                {
                    Log("CLOSE receiver after first frame");
                    return 0;
                }
                if (received.Count == SnapshotPipeProtocol.MaxSeats || !ids.Add(seat.SeatId))
                    throw new InvalidDataException("Too many seats or duplicate id.");
                received.Add(seat);
                Log($"FRAME seat={seat.SeatId}");
            }

            Log($"EOF frames={received.Count}");
        }
        Log("CLOSED receiver");
        if (received.Count == 0)
            throw new InvalidDataException("Snapshot is empty.");

        RoomSnapshotExporter.Write(destination, received, cancellationToken);
        Log($"PUBLISHED rows={received.Count}");
        return 0;
    }

    private static async Task<int> SendAsync(string name, string scenario, CancellationToken cancellationToken)
    {
        using var pipe = new NamedPipeClientStream(".", name, PipeDirection.Out,
            PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        await pipe.ConnectAsync(cancellationToken);
        ObserveConnection(pipe.SafePipeHandle, receiver: false);

        if (scenario == "stall")
        {
            // Получатель должен первым завершить ожидание по тайм-ауту.
            await Task.Delay(6200);
            return 0;
        }

        if (scenario == "oversize")
        {
            var invalidHeader = new byte[SnapshotPipeProtocol.HeaderSize];
            BinaryPrimitives.WriteUInt32BigEndian(invalidHeader, SnapshotPipeProtocol.MaxPayload + 1u);
            await WriteAsync(pipe, invalidHeader, cancellationToken);
            return 0;
        }

        foreach (var seat in Demo)
        {
            var frame = SnapshotPipeProtocol.Encode(seat);
            if (scenario == "truncated")
            {
                await WriteAsync(pipe, frame.AsMemory(0, SnapshotPipeProtocol.HeaderSize + 2), cancellationToken);
                return 0;
            }
            if (scenario == "split")
            {
                var split = SnapshotPipeProtocol.HeaderSize + 2;
                await WriteAsync(pipe, frame.AsMemory(0, split), cancellationToken);
                await Task.Delay(180, cancellationToken);
                await WriteAsync(pipe, frame.AsMemory(split), cancellationToken);
            }
            else
            {
                await WriteAsync(pipe, frame, cancellationToken);
            }

            if (scenario == "peer-close")
                await Task.Delay(SenderFailureDelayMs, cancellationToken);
        }

        if (scenario == "hold")
        {
            using var spare = Duplicate(pipe.SafePipeHandle);
            pipe.Dispose();
            Log($"CLOSED primary writer spare=0x{spare.DangerousGetHandle():X}");
            await Task.Delay(2000, cancellationToken);
            Log("CLOSE spare writer");
        }
        else
        {
            pipe.Dispose();
            Log("CLOSED sender");
        }

        return 0;
    }

    private static async Task WriteAsync(
        PipeStream pipe, ReadOnlyMemory<byte> bytes, CancellationToken cancellationToken)
    {
        await pipe.WriteAsync(bytes, cancellationToken);
        Log($"WRITE bytes={bytes.Length}");
    }

    private static void ObserveConnection(SafePipeHandle handle, bool receiver)
    {
        uint peer;
        var ok = receiver ? GetNamedPipeClientProcessId(handle, out peer) : GetNamedPipeServerProcessId(handle, out peer);
        if (!ok)
            throw new Win32Exception(Marshal.GetLastWin32Error());

        Log($"CONNECTED end={(receiver ? "read" : "write")} handle=0x{handle.DangerousGetHandle():X} peer={peer}");
    }

    private static SafePipeHandle Duplicate(SafePipeHandle handle)
    {
        var current = new IntPtr(-1); // Псевдодескриптор текущего процесса закрывать не требуется.
        if (!DuplicateHandle(current, handle, current, out var duplicate, 0, false, 2))
            throw new Win32Exception(Marshal.GetLastWin32Error());
        return duplicate;
    }

    private static void Log(string text) =>
        Console.WriteLine($"{DateTimeOffset.Now:HH:mm:ss.fff} pid={Environment.ProcessId} {text}");

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint clientProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint serverProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DuplicateHandle(
        IntPtr sourceProcess, SafePipeHandle source, IntPtr targetProcess, out SafePipeHandle target,
        uint access, [MarshalAs(UnmanagedType.Bool)] bool inheritable, uint options);
}
