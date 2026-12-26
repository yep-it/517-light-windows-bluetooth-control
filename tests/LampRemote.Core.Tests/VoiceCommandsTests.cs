namespace LampRemote.Tests;

public class VoiceCommandsTests
{
    static readonly SavedLight Film = new("Film Night 2", new White(20, 0), 1);

    static VoiceSetup Build(string start = "lamp", Dictionary<string, string>? own = null, params SavedLight[] saved) =>
        VoiceCommands.Build(start, own ?? [], VoiceCommands.List(StateStore.DefaultModeNames, saved));

    public static TheoryData<string, LampAction> Examples => new()
    {
        { "lamp on", new LampAction.LampOn() },
        { "lamp off", new LampAction.LampOff() },
        { "lamp twenty percent", new LampAction.Level(20) },
        { "lamp make it one hundred percent", new LampAction.Level(100) },
        { "lamp half", new LampAction.Level(50) },
        { "lamp warmer", new LampAction.Warmer() },
        { "lamp cooler", new LampAction.Colder() },
        { "lamp warm", LampAction.Warm },
        { "lamp make it warm", LampAction.Warm },
        { "lamp pink", new LampAction.GoTo(2) },
        { "lamp next color", new LampAction.NextGlow() },
        { "lamp this is orange", new LampAction.Seen(0) },
        { "lamp it is pink", new LampAction.Seen(2) },
        { "lamp fix", new LampAction.Fix() },
        { "lamp one second", new LampAction.GoTo(3) },
        { "lamp very quick", new LampAction.GoTo(5) },
        { "lamp off in thirty minutes", new LampAction.Sleep(30) },
        { "lamp off in half an hour", new LampAction.Sleep(30) },
        { "lamp off in one hour", new LampAction.Sleep(60) },
        { "lamp timer four hours", new LampAction.Sleep(240) },
        { "lamp cancel timer", new LampAction.CancelSleep() },
    };

    [Theory, MemberData(nameof(Examples))]
    public void TheDefaultsDoWhatTheySay(string phrase, LampAction action) => Assert.Equal([action], Build().Phrases[phrase]);

    [Fact] public void TheDefaultsHaveNoProblems() => Assert.Empty(Build(saved: Film).Problems);

    [Fact] public void MuchTakesThreeSteps() =>
        Assert.Equal([new LampAction.Brighter(), new LampAction.Brighter(), new LampAction.Brighter()], Build().Phrases["lamp much brighter"]);

    [Fact] public void EveryPhraseBeginsWithTheStartPhraseAndIsPlainWords() =>
        Assert.All(Build("Hey, Computer!").Phrases.Keys, p => Assert.Matches("^(hey|computer)( [a-z']+)+$", p));

    [Fact] public void TheStartPhraseCanBeSeveralWords()
    {
        var phrases = Build("Lamp make it").Phrases;
        Assert.Equal([LampAction.Warm], phrases["lamp make it warm"]);
        Assert.DoesNotContain("lamp warm", phrases.Keys);
    }

    /// <summary>Otherwise "off" in a conversation would switch the lamp.</summary>
    [Theory]
    [InlineData("")]
    [InlineData(" , ")]
    [InlineData("лампа")]
    public void WithoutAUsableStartPhraseTheDefaultStays(string start) => Assert.All(Build(start).Phrases.Keys, p => Assert.StartsWith("lamp ", p));

    [Fact] public void AnUnusableStartPhraseIsReported() => Assert.Contains(VoiceCommands.StartId, Build("лампа").Problems.Keys);

    [Fact] public void OwnSentencesReplaceTheDefaultsOfTheirControlOnly()
    {
        var phrases = Build(own: new() { ["Warm"] = "Make it cosy, evening light!", [VoiceCommands.SavedId(Film.Name)] = "movie time" }, saved: Film).Phrases;
        Assert.Equal([LampAction.Warm], phrases["lamp make it cosy"]);
        Assert.Equal([LampAction.Warm], phrases["lamp evening light"]);
        Assert.Equal([Film.ToAction()], phrases["lamp movie time"]);
        Assert.DoesNotContain("lamp warm", phrases.Keys); Assert.DoesNotContain("lamp film night two", phrases.Keys);
        Assert.Contains("lamp cold", phrases.Keys);
    }

    [Fact] public void OwnSentencesCanHaveTheNumberAnywhere()
    {
        var phrases = Build(own: new() { ["Percent"] = "give me # of light", ["Sleep"] = "good night in #" }).Phrases;
        Assert.Equal([new LampAction.Level(35)], phrases["lamp give me thirty five of light"]);
        Assert.Equal([new LampAction.Sleep(120)], phrases["lamp good night in two hours"]);
    }

    [Theory]
    [InlineData("Percent", "very bright")]
    [InlineData("Warm", "# warm")]
    [InlineData("Warm", "тепло")]
    public void MistakesAreReportedAndLeftOut(string id, string sentence)
    {
        var setup = Build(own: new() { [id] = sentence });
        Assert.Equal([id], setup.Problems.Keys); Assert.Equal(Build(own: new() { [id] = "" }).Phrases.Keys, setup.Phrases.Keys);
    }

    [Fact] public void OneSentenceForTwoControlsGoesToTheOneItWasWrittenFor()
    {
        var setup = Build(own: new() { ["Night"] = "warm" });
        Assert.Equal([new LampAction.Night()], setup.Phrases["lamp warm"]);
        Assert.Equal([LampAction.Warm], setup.Phrases["lamp make it warm"]);
        Assert.Contains("Night", Assert.Single(setup.Problems, p => p.Key == "Warm").Value);
    }

    [Fact] public void ANameNeverTakesASentenceFromAButton()
    {
        var setup = Build(saved: new SavedLight("Off", new White(100, 0), null));
        Assert.Equal([new LampAction.LampOff()], setup.Phrases["lamp off"]); Assert.Contains(VoiceCommands.SavedId("Off"), setup.Problems.Keys);
    }

    [Fact] public void ANameInAnotherLanguageCanStillGetASentence()
    {
        var evening = new SavedLight("Вечір", null, 1);
        Assert.Equal(Build().Phrases.Count, Build(saved: evening).Phrases.Count); Assert.Empty(Build(saved: evening).Problems);
        Assert.Equal([evening.ToAction()], Build(own: new() { [VoiceCommands.SavedId("Вечір")] = "evening" }, saved: evening).Phrases["lamp evening"]);
    }

    [Fact] public void TheLeastClearWordDecidesHowSureItIs() =>
        Assert.Equal(("lamp off", 0.4), VoiceCommands.Understood("""{"result":[{"conf":0.4,"end":1,"start":0,"word":"lamp"},{"conf":1.0,"end":2,"start":1,"word":"off"}],"text":"lamp off"}"""));

    [Fact] public void TheLogShowsEveryWord() =>
        Assert.Equal("lamp 0.40/0.25s off 1.00/0.50s", VoiceCommands.Details("""{"result":[{"conf":0.4,"end":1.25,"start":1,"word":"lamp"},{"conf":1.0,"end":2,"start":1.5,"word":"off"}],"text":"lamp off"}"""));

    [Fact] public void SilenceIsNothing() => Assert.Null(VoiceCommands.Understood("""{"text":""}"""));
}
