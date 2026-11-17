using System.Text.Json;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using PtMapper.Tool.Analysis;
using Xunit;

namespace PtMapper.Tests;

/// <summary>ptmap analyze --write: the analysis result goes into the AML document, on request and nowhere else.</summary>
public class StampWriteTests
{
    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeRunner(string answer) : IAnalysisRunner
    {
        public string Run(string requestJson, int timeoutSeconds) => answer;
    }

    private sealed class ThrowingRunner : IAnalysisRunner
    {
        public string Run(string requestJson, int timeoutSeconds) => throw new AnalysisFailedException("boom");
    }

    private const string Verdicts =
        """{"bounded":true,"bound":2,"live":false,"deadlockFree":false,"sound":null,"proof":{"bounded":"place-invariants"}}""";

    private static string Answer(string verdicts = Verdicts) =>
        $$"""{"core":"9.9.9","kind":"analyse","rules":{},"results":[{"key":"0","problem":null,"complete":true,"stopped":null,"markings":7,"unbounded":[],"classes":["marked-graph"],"findings":[],"verdicts":{{verdicts}}}]}""";

    private static string Copy(string name = "QualityGate.aml")
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory("ptmap-stamp-").FullName, name);
        File.Copy(Path.Combine(AnalyzeTests.RepoRoot(), "examples", "editor-test", name), path);
        return path;
    }

    private static (int Exit, string Out, string Err) Run(IAnalysisRunner runner, TimeProvider? time, params string[] args)
    {
        var output = new StringWriter();
        var error = new StringWriter();
        var exit = AnalyzeCommand.Run(args, output, error, runner, time);
        return (exit, output.ToString(), error.ToString());
    }

    private static string AttributeOf(string aml, string name)
    {
        var document = CAEXDocument.LoadFromString(aml);
        var net = document.CAEXFile.InstanceHierarchy.SelectMany(h => h.InternalElement).First();
        var stamp = net.Attribute["AnalysisResult"]!;
        return stamp.Attribute[name]!.Value;
    }

    [Fact]
    public void WriteNeedsAnAmlFile()
    {
        var pnml = Path.Combine(Directory.CreateTempSubdirectory("ptmap-stamp-").FullName, "n.pnml");
        File.WriteAllText(pnml, Pnml.Write(new PtMapper.Conversion.Models.PtNet { Id = "n" }));
        var target = Path.Combine(Path.GetDirectoryName(pnml)!, "out.aml");
        var (exit, _, err) = Run(new FakeRunner(Answer()), null, pnml, "--write", target);
        Assert.Equal(ExitCodes.Usage, exit);
        Assert.Contains("AML", err);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void TheStampHoldsWhatTheCoreDecided()
    {
        var file = Copy();
        var target = Path.Combine(Path.GetDirectoryName(file)!, "out.aml");
        var (exit, _, err) = Run(new FakeRunner(Answer()), new FixedTime(new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero)), file, "--write", target);
        Assert.True(exit is ExitCodes.Ok or ExitCodes.Warnings or ExitCodes.Errors, err);

        var text = File.ReadAllText(target);
        Assert.Equal("true", AttributeOf(text, "Bounded"));
        Assert.Equal("2", AttributeOf(text, "Bound"));
        Assert.Equal("false", AttributeOf(text, "Live"));
        Assert.Equal("false", AttributeOf(text, "DeadlockFree"));
        Assert.Equal("7", AttributeOf(text, "Markings"));
        Assert.Equal("marked-graph", AttributeOf(text, "NetClass"));
        Assert.Equal("2026-11-17T08:00:00Z", AttributeOf(text, "AnalysedAt"));
        Assert.Equal("bounded: place-invariants", AttributeOf(text, "ProvenBy"));
        Assert.Contains("petrinetjs 9.9.9", AttributeOf(text, "AnalysedBy"));
        Assert.StartsWith("sha256:", AttributeOf(text, "NetFingerprint"));
    }

    [Fact]
    public void WithAFixedClockTheFileIsTheSameEveryTime()
    {
        var file = Copy();
        var directory = Path.GetDirectoryName(file)!;
        var time = new FixedTime(new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero));
        Run(new FakeRunner(Answer()), time, file, "--write", Path.Combine(directory, "a.aml"));
        Run(new FakeRunner(Answer()), time, file, "--write", Path.Combine(directory, "b.aml"));
        Assert.Equal(File.ReadAllBytes(Path.Combine(directory, "a.aml")), File.ReadAllBytes(Path.Combine(directory, "b.aml")));
    }

    [Fact]
    public void TheOutputMayBeTheInputAndASecondRunLeavesOneStamp()
    {
        var file = Copy();
        var time = new FixedTime(new DateTimeOffset(2026, 11, 17, 8, 0, 0, TimeSpan.Zero));
        Run(new FakeRunner(Answer()), time, file, "--write", file);
        var (_, json, _) = Run(new FakeRunner(Answer()), time, file, "--format", "json", "--write", file);

        var net = JsonDocument.Parse(json).RootElement.GetProperty("nets")[0];
        Assert.Equal("current", net.GetProperty("stored").GetString());
        Assert.Equal(1, JsonDocument.Parse(json).RootElement.GetProperty("written").GetInt32());
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "Name=\"AnalysisResult\""));
    }

    [Fact]
    public void ADocumentWithoutAStampSaysNone()
    {
        var (_, json, _) = Run(new FakeRunner(Answer()), null, Copy(), "--format", "json");
        Assert.Equal("none", JsonDocument.Parse(json).RootElement.GetProperty("nets")[0].GetProperty("stored").GetString());
    }

    [Fact]
    public void AFailureWritesNothing()
    {
        var file = Copy();
        var target = Path.Combine(Path.GetDirectoryName(file)!, "out.aml");
        Assert.Equal(ExitCodes.Failure, Run(new ThrowingRunner(), null, file, "--write", target).Exit);
        Assert.False(File.Exists(target));
        Assert.Equal(ExitCodes.Input, Run(new FakeRunner(Answer()), null, Path.Combine(Path.GetDirectoryName(file)!, "missing.aml"), "--write", target).Exit);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void TheExitCodeIsTheSameWithAndWithoutWrite()
    {
        var file = Copy();
        var plain = Run(new FakeRunner(Answer()), null, file).Exit;
        var written = Run(new FakeRunner(Answer()), null, file, "--write", Path.Combine(Path.GetDirectoryName(file)!, "w.aml")).Exit;
        Assert.Equal(plain, written);
    }

    [SkippableFact]
    public void TheQualityGateGetsTheVerdictsOfTheCore()
    {
        var runner = AnalyzeTests.RealRunner();
        var file = Copy();
        var target = Path.Combine(Path.GetDirectoryName(file)!, "stamped.aml");
        var (exit, _, _) = Run(runner, null, file, "--write", target);
        Assert.Equal(ExitCodes.Warnings, exit);

        var text = File.ReadAllText(target);
        Assert.Equal("false", AttributeOf(text, "DeadlockFree"));
        Assert.Equal("true", AttributeOf(text, "SearchComplete"));
        Assert.Equal("25", AttributeOf(text, "Markings"));
        Assert.Equal("true", AttributeOf(text, "Bounded"));

        // The stamped document is the document: the round trip through PNML changes nothing else.
        var roundTrip = PtRoundTripCheck.Run(CAEXDocument.LoadFromFile(target));
        Assert.True(roundTrip.Passed, roundTrip.ToString());
    }

    [Fact]
    public void WriteAndOutputMayNotBeTheSameFileAndAFailedOutputLeavesTheDocumentAlone()
    {
        var file = Copy();
        var directory = Path.GetDirectoryName(file)!;
        var target = Path.Combine(directory, "stamped.aml");
        Assert.Equal(ExitCodes.Usage, Run(new FakeRunner(Answer()), null, file, "--write", target, "--output", target).Exit);

        // The report cannot be written (no such folder): exit 2, and the document was not written either.
        var bad = Path.Combine(directory, "no-such-folder", "r.json");
        Assert.Equal(ExitCodes.Input, Run(new FakeRunner(Answer()), null, file, "--write", target, "--format", "json", "--output", bad).Exit);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public void ABundleWithoutVerdictsIsRefusedWhenAResultIsToBeWritten()
    {
        var file = Copy();
        var target = Path.Combine(Path.GetDirectoryName(file)!, "stamped.aml");
        var answer = """{"core":"0.8.0","results":[{"key":"0","problem":null,"complete":true,"stopped":null,"markings":3,"unbounded":[],"classes":[],"findings":[]}]}""";
        var (exit, _, err) = Run(new FakeRunner(answer), null, file, "--write", target);
        Assert.Equal(ExitCodes.Failure, exit);
        Assert.Contains("too old", err);
        Assert.False(File.Exists(target));
    }
}
