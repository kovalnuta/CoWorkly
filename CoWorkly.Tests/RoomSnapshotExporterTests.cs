using System.IO;
using CoWorkly.Services;
using Xunit;

namespace CoWorkly.Tests;

public sealed class RoomSnapshotExporterTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("coworkly-test-").FullName;
    private readonly RoomSeatSnapshot[] seats =
    [
        new(101, "A1", RoomSeatState.Free),
        new(102, "A,\"2", RoomSeatState.MyBooking),
        new(103, " =1+1", RoomSeatState.Busy)
    ];

    private string Destination => Path.Combine(directory, "room.csv");

    [Fact]
    public void SuccessWritesFullCsvAndReleasesTheFile()
    {
        File.WriteAllText(Destination, "previous snapshot");
        RoomSnapshotExporter.Write(Destination, seats);

        Assert.Equal(
            ["seat_id,number,status", "101,\"A1\",Free", "102,\"A,\"\"2\",MyBooking", "103,\"' =1+1\",Busy"],
            File.ReadAllLines(Destination));
        AssertCleanDestination();
    }

    [Fact]
    public void AcquisitionFailureLeavesNoOutput()
    {
        var invalidDestination = Path.Combine(directory, "missing", "room.csv");
        Assert.Throws<DirectoryNotFoundException>(() => RoomSnapshotExporter.Write(invalidDestination, seats));
        Assert.Empty(Directory.EnumerateFileSystemEntries(directory));
    }

    [Fact]
    public void MidWriteFailurePreservesPreviousSnapshotAndClosesTemporaryFile()
    {
        File.WriteAllText(Destination, "previous snapshot");
        Assert.Throws<IOException>(() => RoomSnapshotExporter.Write(Destination, FailAfterFirst()));

        Assert.Equal("previous snapshot", File.ReadAllText(Destination));
        AssertCleanDestination();
    }

    [Fact]
    public void EarlyCancellationPreservesPreviousSnapshotAndClosesTemporaryFile()
    {
        using var cancellation = new CancellationTokenSource();
        File.WriteAllText(Destination, "previous snapshot");
        Assert.Throws<OperationCanceledException>(
            () => RoomSnapshotExporter.Write(Destination, CancelAfterFirst(cancellation), cancellation.Token));

        Assert.Equal("previous snapshot", File.ReadAllText(Destination));
        AssertCleanDestination();
    }

    private IEnumerable<RoomSeatSnapshot> FailAfterFirst()
    {
        yield return seats[0];
        Assert.Single(Directory.EnumerateFiles(directory, ".coworkly-*.tmp"));
        throw new IOException("Fixture interrupted after the first row.");
    }

    private IEnumerable<RoomSeatSnapshot> CancelAfterFirst(CancellationTokenSource cancellation)
    {
        yield return seats[0];
        Assert.Single(Directory.EnumerateFiles(directory, ".coworkly-*.tmp"));
        cancellation.Cancel();
    }

    private void AssertCleanDestination()
    {
        Assert.Equal(Destination, Assert.Single(Directory.EnumerateFileSystemEntries(directory)));
        using var reopened = new FileStream(Destination, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        Assert.True(reopened.Length > 0);
    }

    public void Dispose() => Directory.Delete(directory, recursive: true);
}
