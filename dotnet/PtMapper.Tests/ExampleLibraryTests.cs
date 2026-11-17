using System.Text.Json;
using PtMapper.Conversion;
using PtMapper.Tool.Analysis;
using Xunit;

namespace PtMapper.Tests;

/// <summary>
/// The example nets of PetriNet.js, read by a second PNML reader (this one) and analysed through ptmap: the same
/// classes, verdicts and findings as the library records, and none of the structural rules broken. Skipped where
/// Node or the installed package is missing, unless PTMAP_REQUIRE_NODE=1.
/// </summary>
public class ExampleLibraryTests
{
    private static string Folder => Path.Combine(AnalyzeTests.RepoRoot(), "web", "node_modules", "petrinetjs", "examples");

    public static IEnumerable<object[]> Ids()
    {
        var file = Path.Combine(Folder, "catalogue.json");
        if (!File.Exists(file)) return new[] { new object[] { "missing" } };
        return JsonDocument.Parse(File.ReadAllText(file)).RootElement.EnumerateArray()
            .Select(entry => new object[] { entry.GetProperty("id").GetString()! }).ToList();
    }

    /// <summary>Skips where the package is not installed, but not where CI asked that nothing be skipped.</summary>
    private static void RequireLibrary(string id)
    {
        var there = File.Exists(Path.Combine(Folder, $"{id}.pnml")) && File.Exists(Path.Combine(Folder, "expected.json"));
        if (!there && Environment.GetEnvironmentVariable("PTMAP_REQUIRE_NODE") == "1")
            Assert.Fail("The petrinetjs package with the examples is required here (PTMAP_REQUIRE_NODE=1); run npm install in web/.");
        Skip.IfNot(there, "the petrinetjs package with the examples is not installed (npm install in web/)");
    }

    /// <summary>A finding cut down to what the library compares, as one comparable text.</summary>
    private static string Canonical(JsonElement finding)
    {
        var parts = new List<string>();
        foreach (var key in new[] { "rule", "severity", "element", "bound", "live", "proof", "marking" })
        {
            if (finding.TryGetProperty(key, out var value) && value.ValueKind != JsonValueKind.Undefined) parts.Add($"{key}={value.GetRawText()}");
        }

        if (finding.TryGetProperty("classes", out var classes) && classes.ValueKind == JsonValueKind.Array)
            parts.Add("classes=" + string.Join(",", classes.EnumerateArray().Select(c => c.GetString())));
        if (finding.TryGetProperty("cover", out var cover) && cover.ValueKind == JsonValueKind.Array)
            parts.Add("cover=" + string.Join(",", cover.EnumerateArray().Select(pair => pair[0].GetString()).OrderBy(id => id, StringComparer.Ordinal)));
        return string.Join("|", parts);
    }

    [SkippableTheory]
    [MemberData(nameof(Ids))]
    public void AnExampleIsAnalysedAsTheLibraryExpects(string id)
    {
        var runner = AnalyzeTests.RealRunner();
        RequireLibrary(id);

        var expected = JsonDocument.Parse(File.ReadAllText(Path.Combine(Folder, "expected.json"))).RootElement.GetProperty(id);
        var output = new StringWriter();
        var exit = AnalyzeCommand.Run(new[] { Path.Combine(Folder, $"{id}.pnml"), "--format", "json", "--markings", "20000" }, output, new StringWriter(), runner);
        var net = JsonDocument.Parse(output.ToString()).RootElement.GetProperty("nets")[0];

        // The structural rules of ISO/IEC 15909-1: not one is broken.
        var findings = net.GetProperty("findings").EnumerateArray().ToList();
        Assert.DoesNotContain(findings, f => f.GetProperty("rule").GetString()!.CompareTo("PT12") < 0);

        Assert.Equal(expected.GetProperty("classes").EnumerateArray().Select(c => c.GetString()), net.GetProperty("classes").EnumerateArray().Select(c => c.GetString()));
        Assert.Equal(expected.GetProperty("complete").GetBoolean(), net.GetProperty("complete").GetBoolean());
        Assert.Equal(expected.GetProperty("markings").GetInt32(), net.GetProperty("markings").GetInt32());

        var wanted = expected.GetProperty("findings").EnumerateArray().Select(Canonical).OrderBy(x => x, StringComparer.Ordinal).ToList();
        var got = findings.Select(Canonical).OrderBy(x => x, StringComparer.Ordinal).ToList();
        Assert.Equal(wanted, got);

        foreach (var key in new[] { "bounded", "bound", "live", "deadlockFree", "sound" })
            Assert.Equal(expected.GetProperty("verdicts").GetProperty(key).GetRawText(), net.GetProperty("verdicts").GetProperty(key).GetRawText());

        // Exit 5 exactly when the library expects a warning.
        var warns = expected.GetProperty("findings").EnumerateArray().Any(f => f.GetProperty("severity").GetString() == "warning");
        Assert.Equal(warns ? ExitCodes.Warnings : ExitCodes.Ok, exit);
    }

    [SkippableTheory]
    [MemberData(nameof(Ids))]
    public void TheSameNetInAnAmlDocumentGivesTheSameAnswer(string id)
    {
        var runner = AnalyzeTests.RealRunner();
        var pnml = Path.Combine(Folder, $"{id}.pnml");
        RequireLibrary(id);

        // PNML into a new AML document, as ptmap to-aml writes it.
        var directory = Directory.CreateTempSubdirectory("ptmap-example-").FullName;
        var aml = Path.Combine(directory, $"{id}.aml");
        using (var stream = File.OpenRead(pnml))
        {
            var document = PtNetToCaex.Convert(Pnml.ReadAll(stream).First());
            document.SaveToFile(aml, true);
        }

        string Run(string file)
        {
            var output = new StringWriter();
            AnalyzeCommand.Run(new[] { file, "--format", "json" }, output, new StringWriter(), runner);
            var net = JsonDocument.Parse(output.ToString()).RootElement.GetProperty("nets")[0];
            return string.Join("\n", net.GetProperty("findings").EnumerateArray().Select(Canonical).OrderBy(x => x, StringComparer.Ordinal))
                + "\n" + net.GetProperty("verdicts").GetRawText();
        }

        Assert.Equal(Run(pnml), Run(aml));
    }
}
