using System.Diagnostics;
using System.IO;
using System.Text;
using CoWorkly.Services;
using Xunit;
using Xunit.Abstractions;

namespace CoWorkly.Tests;

public sealed class ExportDiagnosticsTests(ITestOutputHelper output) : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("coworkly-diagnostics-").FullName;
    private string Target => Path.Combine(folder, "room.csv");
    private static readonly byte[] Previous = Encoding.UTF8.GetBytes("previous complete snapshot");
    private static RoomSeatSnapshot Seat(string number) => new(42, number, RoomSeatState.Free);

    [Fact]
    public void InvalidUtf16PreservesPreviousSnapshot()
    {
        File.WriteAllBytes(Target, Previous);
        var error = Record.Exception(() => RoomSnapshotExporter.Write(Target, [Seat("A\uD800")]));
        var bytes = File.ReadAllBytes(Target);
        output.WriteLine($"fault=invalid UTF-16; exception={error?.GetType().Name ?? "none"}; previous={bytes.SequenceEqual(Previous)}; replacement={Encoding.UTF8.GetString(bytes).Contains('\uFFFD')}");
        Assert.IsType<EncoderFallbackException>(error);
        CheckRollback();
    }

    [Fact]
    public void ValidSurrogatePairRoundTrips()
    {
        RoomSnapshotExporter.Write(Target, [Seat("A\U0001F4CD")]);
        Assert.Contains("A\U0001F4CD", File.ReadAllText(Target));
    }

    [Fact]
    public void LockedTargetPreservesPreviousSnapshot()
    {
        File.WriteAllBytes(Target, Previous);
        using (var held = new FileStream(Target, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            var error = Record.Exception(() => RoomSnapshotExporter.Write(Target, [Seat("A1")]));
            Assert.True(error is IOException or UnauthorizedAccessException, error?.ToString());
            output.WriteLine($"fault=target locked; exception={error!.GetType().Name}");
        }
        CheckRollback();
        output.WriteLine("fault=target locked; previous=true; temporary=0; exclusive reopen=OK");
    }

    [Fact]
    public void InterruptedSourceReleasesTemporaryFiles()
    {
        File.WriteAllBytes(Target, Previous);
        IEnumerable<RoomSeatSnapshot> Interrupted()
        {
            yield return Seat("B1");
            Assert.Single(Directory.GetFiles(folder, ".coworkly-*.tmp"));
            throw new IOException("diagnostic source interruption");
        }

        using var process = Process.GetCurrentProcess();
        int Handles() { process.Refresh(); return process.HandleCount; }
        for (int pass = 0; pass <= 2; pass++)
        {
            var before = Handles();
            for (int i = 0; i < 20; i++)
            {
                Assert.Throws<IOException>(() => RoomSnapshotExporter.Write(Target, Interrupted()));
                CheckRollback();
            }
            output.WriteLine($"batch={pass} calls=20 handles={before}->{Handles()} previous=true temporary=0 exclusive reopen=OK");
        }
    }

    [Fact]
    public void CompleteOfflineSnapshotExportsWithoutDatabaseConnection()
    {
        RoomSeatSnapshot[] cached = [Seat("offline-A1")];
        RoomSnapshotExporter.Write(Target, cached);
        Assert.Equal(["seat_id,number,status", "42,\"offline-A1\",Free"], File.ReadAllLines(Target));
    }

    [Fact]
    public void PartialRefreshPreservesPreviouslyExportedCompleteSnapshot()
    {
        RoomSnapshotExporter.Write(Target, [Seat("old-A1")]);
        var previousCsv = File.ReadAllBytes(Target);
        IEnumerable<RoomSeatSnapshot> Partial()
        {
            yield return Seat("new-B1");
            throw new IOException("refresh interrupted");
        }

        Assert.Throws<IOException>(() => RoomSnapshotExporter.Write(Target, Partial()));
        Assert.Equal(previousCsv, File.ReadAllBytes(Target));
        Assert.Equal(Target, Assert.Single(Directory.GetFiles(folder)));
    }

    private void CheckRollback()
    {
        Assert.Equal(Previous, File.ReadAllBytes(Target));
        Assert.Equal(Target, Assert.Single(Directory.GetFiles(folder)));
        using var file = File.Open(Target, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);
}
