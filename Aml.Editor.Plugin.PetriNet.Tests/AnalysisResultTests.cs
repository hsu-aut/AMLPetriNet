using System.Text.Json;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Engine.CAEX;
using Aml.Engine.Services;
using PtMapper.Conversion;
using PtMapper.Conversion.Models;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>Write Analysis Result: reading the page's summary, the menu texts, and the undo step.</summary>
[Collection("Engine")]
public class AnalysisResultTests
{
    private const string Summary = """
        {"classes":["marked-graph","free-choice"],"workflow":null,
         "verdicts":{"bounded":true,"bound":2,"live":true,"deadlockFree":true,"sound":null,"proof":{"bounded":"place-invariants","live":"marked-graph"}},
         "markings":12,"complete":true,"stopped":null,"limits":{"markings":20000,"milliseconds":2000},"core":"0.9.0"}
        """;

    private static JsonElement? Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    [Fact]
    public void TheSummaryOfThePageIsReadAsItIs()
    {
        var summary = AnalysisSummary.Parse(Json(Summary))!;
        Assert.Equal(new[] { "marked-graph", "free-choice" }, summary.Classes);
        Assert.True(summary.Bounded);
        Assert.Equal(2, summary.Bound);
        Assert.True(summary.Live);
        Assert.True(summary.DeadlockFree);
        Assert.False(summary.IsWorkflow);
        Assert.Equal(12, summary.Markings);
        Assert.Equal((20000, 2000), (summary.LimitMarkings, summary.LimitMilliseconds));
        Assert.Equal("place-invariants", summary.Proof["bounded"]);
        Assert.Equal("0.9.0", summary.Core);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"markings":1}""")]
    [InlineData("""{"verdicts":{},"markings":"many","complete":true,"limits":{"markings":1}}""")]
    [InlineData("""{"verdicts":{},"markings":1,"complete":"yes","limits":{"markings":1}}""")]
    [InlineData("[]")]
    public void ASummaryThatIsNotWhatThePagePromisesIsRefused(string text) => Assert.Null(AnalysisSummary.Parse(Json(text)));

    [Fact]
    public void ANotDecidedVerdictIsUnknownInTheStampAndNoTimeLimitIsSaid()
    {
        var summary = AnalysisSummary.Parse(Json("""
            {"classes":[],"workflow":{"start":"i","end":"o","sound":null},
             "verdicts":{"bounded":null,"bound":null,"live":null,"deadlockFree":false,"sound":null,"proof":{}},
             "markings":20000,"complete":false,"stopped":"markings","limits":{"markings":20000,"milliseconds":null}}
            """))!;
        var stamp = summary.ToStamp(new DateTime(2026, 11, 17, 8, 0, 0, DateTimeKind.Utc), "AMLPetriNet 0.2.0");
        Assert.Equal("unknown", stamp.Bounded);
        Assert.Null(stamp.Bound);
        Assert.Equal("unknown", stamp.Live);
        Assert.Equal("false", stamp.DeadlockFree);
        Assert.Equal("unknown", stamp.Sound);
        Assert.False(stamp.SearchComplete);
        Assert.Equal("20000 markings, no time limit", stamp.Limits);
        Assert.Contains("incomplete", summary.Describe());
    }

    [Fact]
    public void TheStatusLineSaysWhatWasWrittenAndHowToTakeItBack()
    {
        var summary = AnalysisSummary.Parse(Json(Summary))!;
        var text = NetMenuState.AnalysisWritten("Quality gate", summary.Describe(), saved: false);
        Assert.Contains("'Quality gate'", text);
        Assert.Contains("bounded (2), live, no deadlock", text);
        Assert.Contains("Ctrl+Z", text);
        Assert.Contains("Saved.", NetMenuState.AnalysisWritten("n", "d", saved: true));
        Assert.Equal("Cannot write the result: the net breaks the rules.", NetMenuState.CannotWrite("the net breaks the rules."));
    }

    [Fact]
    public void TheEntryFollowsTheOtherTwo()
    {
        Assert.True(NetMenuState.For(true, true, true, false).CanWriteAnalysis);
        Assert.False(NetMenuState.For(true, false, true, false).CanWriteAnalysis);
    }

    [Fact]
    public void ARequestForTheResultAsksForASummary_AndTheAnswerCarriesIt()
    {
        var plain = JsonDocument.Parse(JsonSerializer.Serialize(AnalyseMessage.Create())).RootElement;
        Assert.False(plain.TryGetProperty("summary", out _));
        var asked = JsonDocument.Parse(JsonSerializer.Serialize(AnalyseMessage.CreateWithSummary())).RootElement;
        Assert.True(asked.GetProperty("summary").GetBoolean());

        var message = JsonSerializer.Deserialize<JsToHostMessage>(
            """{"type":"analysed","errors":0,"warnings":1,"information":3,"problem":null,"forResult":true,"pnml":"<pnml/>","summary":{"markings":3}}""")!;
        Assert.True(message.ForResult);
        Assert.Equal("<pnml/>", message.Pnml);
        Assert.Equal(3, message.Summary!.Value.GetProperty("markings").GetInt32());

        var ended = JsonSerializer.Deserialize<JsToHostMessage>("""{"type":"analysed","errors":0,"warnings":0,"information":0,"problem":"stopped","summary":null,"pnml":null}""")!;
        Assert.Null(ended.Pnml);
        Assert.True(ended.Summary is null || ended.Summary.Value.ValueKind == JsonValueKind.Null);
    }

    // ── one step of undo ─────────────────────────────────────────────────

    private static (CAEXDocument Document, InstanceHierarchyType Hierarchy, PtNet Net) Document()
    {
        var net = new PtNet { Id = "n", Name = "N" };
        net.Places.Add(new PtPlace { Id = "p", Name = "P", InitialMarking = 1 });
        net.Transitions.Add(new PtTransition { Id = "t", Name = "T" });
        net.Arcs.Add(new PtArc { Id = "a", SourceId = "p", TargetId = "t" });
        net.Arcs.Add(new PtArc { Id = "b", SourceId = "t", TargetId = "p" });
        var document = PtNetToCaex.Convert(net);
        var hierarchy = document.CAEXFile.InstanceHierarchy.First();
        return (document, hierarchy, CaexToPtNet.Read(hierarchy).First());
    }

    [Fact]
    public void WithoutAnUndoServiceTheChangeJustRuns()
    {
        var (document, hierarchy, net) = Document();
        var stamp = AnalysisSummary.Parse(Json(Summary))!.ToStamp(DateTime.UtcNow, "test");
        EditorUndo.Transaction(document, "Write analysis result", () => PtNetUpdater.WriteAnalysis(document, hierarchy, net, stamp));
        Assert.Equal(PtStampState.Current, PtNetUpdater.StampState(hierarchy, net));
    }

    [Fact]
    public void AnExceptionStillEndsTheTransaction()
    {
        var (document, _, _) = Document();
        var undo = UndoRedoService.Register();
        try
        {
            Assert.Throws<InvalidOperationException>(() => EditorUndo.Transaction(document, "x", () => throw new InvalidOperationException("boom")));
            // A transaction left open would swallow this one into it: beginning another one has to work.
            EditorUndo.Transaction(document, "y", () => { });
        }
        finally
        {
            UndoRedoService.UnRegister();
        }
    }

    [Fact]
    public void AnUpdateWithoutChangesIsNoUndoCommandAtAll()
    {
        // Each value written is a command of the editor's undo, and the editor rebuilds its list of undo actions
        // after each: writing the unchanged values of a net of 1200 elements took half a minute.
        var (document, hierarchy, net) = Document();
        // The first update fills in what a converted document leaves empty (names, weights); the second has nothing to write.
        PtNetUpdater.UpdateInPlace(document, hierarchy, net);
        var undo = UndoRedoService.Register();
        try
        {
            PtNetUpdater.UpdateInPlace(document, hierarchy, net);
            Assert.Empty(undo.UndoActions(document));
        }
        finally
        {
            UndoRedoService.UnRegister();
        }
    }

    [Fact]
    public void TheExamplesOfThePageAreRead()
    {
        var message = JsonSerializer.Deserialize<JsToHostMessage>(
            """{"type":"examples","examples":[{"id":"mutual-exclusion","group":"Synchronisation","title":"Mutual exclusion","description":"Two processes.","pnml":"<pnml/>"}]}""")!;
        var example = Assert.Single(message.Examples!);
        Assert.Equal(("mutual-exclusion", "Synchronisation", "Mutual exclusion"), (example.Id, example.Group, example.Title));
        Assert.Equal("<pnml/>", example.Pnml);
        Assert.Equal("examples", JsMessageType.Examples);
    }

    [Fact]
    public void ThePanelsAreAskedForByName()
    {
        var show = JsonDocument.Parse(JsonSerializer.Serialize(ShowMessage.Create(ShowMessage.StateSpace))).RootElement;
        Assert.Equal("show", show.GetProperty("type").GetString());
        Assert.Equal("stateSpace", show.GetProperty("what").GetString());
        Assert.Equal("properties", ShowMessage.Properties);
    }
}
