namespace LampRemote.Tests;

public sealed class StateStoreTests : IDisposable
{
    readonly string folder = Directory.CreateTempSubdirectory("lamp-test-").FullName;
    string FilePath => Path.Combine(folder, "state.json");
    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact] public void EverythingSurvivesARestart()
    {
        var at = new DateTimeOffset(2026, 12, 25, 23, 0, 0, TimeSpan.FromHours(2));
        var daily = new DailyOff(true, new(22, 15), [DayOfWeek.Monday, DayOfWeek.Sunday]);
        SavedLight[] saved = [new("Film", new White(20, 0), 1), new("Dark", null, LampAction.GlowOffMode)];
        var a = new StateStore(folder)
        {
            Counter = 7, Position = 3, Glow = Glow.On, TimerEndsAt = at, TimerMinutes = 30, White = new(40, 10), Asking = true, Wanted = 5,
            DailyDueAt = at, DailyOff = daily, Saved = saved, StartWithWindows = false, VoiceControl = true, VoiceFromHayClaude = true, Microphone = new("id 1", "Desk"), VoiceStart = "hey lamp",
            VoiceSentences = new Dictionary<string, string> { ["Warm"] = "make it cosy" }, ModeNames = ["Amber", " ", "Rose"],
        };
        var b = new StateStore(folder);
        Assert.Equal(LoadResult.New, a.Loaded); Assert.Equal(LoadResult.Fine, b.Loaded);
        Assert.Equal((a.Id, 7, 3, Glow.On), (b.Id, b.Counter, b.Position, b.Glow));
        Assert.Equal((at, 30, new White(40, 10), true, 5, at), (b.TimerEndsAt!.Value, b.TimerMinutes, b.White, b.Asking, b.Wanted, b.DailyDueAt!.Value));
        Assert.Equal((true, daily.Time), (b.DailyOff.Enabled, b.DailyOff.Time)); Assert.Equal(daily.Days, b.DailyOff.Days);
        Assert.Equal(saved, b.Saved); Assert.False(b.StartWithWindows);
        Assert.True(b.VoiceControl); Assert.True(b.VoiceFromHayClaude); Assert.Equal(new Microphone("id 1", "Desk"), b.Microphone); Assert.Equal([LampAction.Warm], b.VoiceSetup().Phrases["hey lamp make it cosy"]);
        Assert.Equal(["Amber", "Blue", "Rose", "1 s", "Quick", "Very quick", "Fastest", "Slow"], b.ModeNames);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{ \"Id\": 12")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"Id\":5,\"Position\":99}")]
    public void ADamagedFileIsReplacedByTheBackupAndKeepsTheId(string damage)
    {
        var a = new StateStore(folder) { Counter = 1 };
        a.Counter = 2;
        File.WriteAllText(FilePath, damage);
        var b = new StateStore(folder);
        Assert.Equal(LoadResult.FromBackup, b.Loaded); Assert.Equal(a.Id, b.Id);
        // Also if the PC loses power right now, before anything else is written.
        Assert.Equal((LoadResult.Fine, a.Id), (new StateStore(folder).Loaded, new StateStore(folder).Id));
    }

    /// <summary>It keeps the microphone open, so nobody should get it without asking.</summary>
    [Fact] public void VoiceControlStartsSwitchedOff() => Assert.Equal((false, false), (new StateStore(folder).VoiceControl, new StateStore(folder).VoiceFromHayClaude));

    [Fact] public void AFileFromBeforeVoiceControlIsStillGood()
    {
        File.WriteAllText(FilePath, "{\"Id\":5,\"Counter\":9}");
        var s = new StateStore(folder);
        Assert.Equal((LoadResult.Fine, 5u, 9, "lamp"), (s.Loaded, s.Id, s.Counter, s.VoiceStart)); Assert.NotEmpty(s.VoiceSetup().Phrases);
    }

    [Fact] public void LosingBothFilesIsReported()
    {
        _ = new StateStore(folder) { Counter = 1 };
        File.WriteAllText(FilePath, "x"); File.WriteAllText(FilePath + ".bak", "x");
        Assert.Equal(LoadResult.Lost, new StateStore(folder).Loaded);
    }

    [Fact] public void PairingDoneWithTheTestProgramIsKept()
    {
        File.WriteAllText(Path.Combine(folder, "probe.json"), "{\"Id\":305419896,\"Counter\":37}");
        var s = new StateStore(folder);
        Assert.Equal((305419896u, 37), (s.Id, s.Counter));
    }

    [Fact] public void AFileThatCannotBeWrittenIsReportedAndWrittenLater()
    {
        var s = new StateStore(folder);
        using (File.Open(FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
        {
            s.Counter = 9;
            Assert.NotNull(s.SaveError); Assert.Equal(9, s.Counter);
        }
        s.Position = 2;
        Assert.Null(s.SaveError); Assert.Equal(9, new StateStore(folder).Counter);
    }
}
