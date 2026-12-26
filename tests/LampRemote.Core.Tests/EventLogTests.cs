namespace LampRemote.Tests;

public sealed class EventLogTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("lamp-test-").FullName;
    string FilePath => Path.Combine(folder, "log.txt");
    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact] public void LinesHaveTheLocalTimeAndSurviveARestart()
    {
        new EventLog(FilePath, new FakeClock()).Write("one"); new EventLog(FilePath, new FakeClock()).Write("two");
        Assert.Equal(["2026-12-25 20:00:00  one", "2026-12-25 20:00:00  two"], File.ReadAllLines(FilePath));
    }

    [Fact] public void OnlyTheNewestLinesAreKept()
    {
        File.WriteAllLines(FilePath, Enumerable.Range(1, 2499).Select(i => $"old {i}"));
        var log = new EventLog(FilePath, new FakeClock());
        for (int i = 1; i <= 5; i++) log.Write($"new {i}");
        var lines = File.ReadAllLines(FilePath);
        Assert.InRange(lines.Length, 2000, 2010); Assert.EndsWith("new 5", lines[^1]); Assert.DoesNotContain("old 1", lines);
    }

    [Fact] public void AFileInUseDoesNotStopTheApp()
    {
        using var other = File.Open(FilePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None);
        new EventLog(FilePath, new FakeClock()).Write("lost");
    }
}
