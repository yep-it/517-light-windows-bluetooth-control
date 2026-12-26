namespace LampRemote.Tests;

public class VoiceCommandsTests
{
    static IReadOnlyDictionary<string, LampAction[]> All(params SavedLight[] saved) => VoiceCommands.All(StateStore.DefaultModeNames, saved);

    public static TheoryData<string, LampAction> Examples => new()
    {
        { "lamp on", new LampAction.LampOn() },
        { "lamp off", new LampAction.LampOff() },
        { "lamp twenty percent", new LampAction.Level(20) },
        { "lamp one hundred percent", new LampAction.Level(100) },
        { "lamp half", new LampAction.Level(50) },
        { "lamp warmer", new LampAction.Warmer() },
        { "lamp cooler", new LampAction.Colder() },
        { "lamp warm", LampAction.Warm },
        { "lamp pink", new LampAction.GoTo(2) },
        { "lamp one second", new LampAction.GoTo(3) },
        { "lamp very quick", new LampAction.GoTo(5) },
        { "lamp off in thirty minutes", new LampAction.Sleep(30) },
        { "lamp off in half an hour", new LampAction.Sleep(30) },
        { "lamp off in one hour", new LampAction.Sleep(60) },
        { "lamp timer four hours", new LampAction.Sleep(240) },
        { "lamp cancel timer", new LampAction.CancelSleep() },
    };

    [Theory, MemberData(nameof(Examples))]
    public void EachPhraseDoesWhatItSays(string phrase, LampAction action) => Assert.Equal([action], All()[phrase]);

    [Fact] public void MuchTakesThreeSteps() =>
        Assert.Equal([new LampAction.Brighter(), new LampAction.Brighter(), new LampAction.Brighter()], All()["lamp much brighter"]);

    [Fact] public void EveryPhraseStartsWithTheWakeWordAndIsPlainWords() =>
        Assert.All(All().Keys, p => Assert.Matches("^lamp( [a-z']+)+$", p));

    [Fact] public void TheLeastClearWordDecidesHowSureItIs() =>
        Assert.Equal(("lamp off", 0.4), VoiceCommands.Understood("""{"result":[{"conf":0.4,"end":1,"start":0,"word":"lamp"},{"conf":1.0,"end":2,"start":1,"word":"off"}],"text":"lamp off"}"""));

    [Fact] public void SilenceIsNothing() => Assert.Null(VoiceCommands.Understood("""{"text":""}"""));

    [Fact] public void OrdinaryTalkIsNoCommand() => Assert.DoesNotContain(VoiceCommands.Unknown, All().Keys);

    [Fact] public void SavedLightsAndOwnNamesCanBeSaid()
    {
        var film = new SavedLight("Film Night 2", new White(20, 0), 1);
        var all = VoiceCommands.All(["Amber", "Blue", "Pink", "1 s", "Quick", "Very quick", "Fastest", "Slow"], [film]);
        Assert.Equal([film.ToAction()], all["lamp film night two"]);
        Assert.Equal([new LampAction.GoTo(0)], all["lamp amber"]);
        Assert.DoesNotContain("lamp orange", all.Keys);
    }

    [Fact] public void ANameNeverChangesWhatACommandMeans() =>
        Assert.Equal([new LampAction.LampOff()], All(new SavedLight("Off", new White(100, 0), null))["lamp off"]);

    [Theory]
    [InlineData("Вечір")]
    [InlineData("  ")]
    [InlineData("☺")]
    public void NamesThatCannotBeSaidAreLeftOut(string name) => Assert.Equal(All().Count, All(new SavedLight(name, null, 1)).Count);
}
