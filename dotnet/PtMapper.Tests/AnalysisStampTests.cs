using Aml.Engine.CAEX;
using PtMapper.Conversion;
using PtMapper.Conversion.Models;
using Xunit;

namespace PtMapper.Tests;

/// <summary>
/// The analysis stamp: the fingerprint that tells whether a stored result still
/// describes the net, the writer, the updater's housekeeping and the round trip
/// check.
/// </summary>
public class AnalysisStampTests
{
    private const string Mps500 = "BridgingExample_MPS500.aml";
    private const string Hierarchy = "IH_PT_BehaviorView";

    private static PtNet Net(int marking = 1, int weight = 1)
    {
        var net = new PtNet { Id = "n", Name = "Net" };
        net.Places.Add(new PtPlace { Id = "p1", Name = "P1", InitialMarking = marking, Bounds = new PtBounds(0, 0, 50, 50) });
        net.Transitions.Add(new PtTransition { Id = "t1", Name = "T1", Bounds = new PtBounds(100, 0, 50, 50) });
        net.Arcs.Add(new PtArc { Id = "a1", Name = "A1", SourceId = "p1", TargetId = "t1", Weight = weight });
        return net;
    }

    private static PtAnalysisStamp Stamp(string? sound = "true", int? bound = 3, string? provenBy = "Bounded") => new(
        new[] { "state machine", "free choice" }, "true", bound, "false", "unknown", sound, provenBy,
        25, true, "20000 markings, 2000 ms", new DateTime(2026, 11, 17, 8, 30, 0, DateTimeKind.Utc),
        "AMLPetriNet 0.1.19, petrinetjs 0.7.0");

    private static (CAEXDocument Doc, InstanceHierarchyType Ih) Seeded(PtNet? net = null)
    {
        var doc = CAEXDocument.New_CAEXDocument();
        var ih = PtNetToCaex.AppendInto(doc, net ?? Net(), "PetriNets");
        return (doc, ih);
    }

    private static InternalElementType NetElement(InstanceHierarchyType ih) => ih.InternalElement.Single();

    private static string Snapshot(CAEXDocument doc) => doc.CAEXFile.Node.ToString();

    private static (CAEXDocument Doc, InstanceHierarchyType Ih) LoadMps500()
    {
        var doc = CAEXDocument.LoadFromFile(TestFiles.Paper(Mps500));
        return (doc, doc.CAEXFile.InstanceHierarchy[Hierarchy]);
    }

    private static AttributeType Container(InstanceHierarchyType ih) =>
        NetElement(ih).Attribute.Single(a => a.Name == PtNames.Attributes.AnalysisResult);

    // ── fingerprint ─────────────────────────────────────────────────────────

    [Fact]
    public void TheFingerprintIgnoresWhatDoesNotChangeBehaviour()
    {
        var reference = PtNetFingerprint.Of(Net());
        Assert.StartsWith("sha256:", reference);

        var other = Net();
        other.Id = "another";
        other.Name = "Renamed";
        other.Places[0].Name = "Else";
        other.Places[0].Bounds = new PtBounds(500, 500, 60, 60);
        other.Places[0].LabelOffset = new PtPoint(3, 4);
        other.Transitions[0].Name = null;
        other.Transitions[0].IsSilent = true;
        other.Arcs[0].Name = "x";
        other.Arcs[0].Waypoints.Add(new PtPoint(70, 70));
        Assert.Equal(reference, PtNetFingerprint.Of(other));

        // Arc ids and the order of the lists do not count either.
        var arcRenamed = Net();
        arcRenamed.Arcs[0].Id = "zzz";
        Assert.Equal(reference, PtNetFingerprint.Of(arcRenamed));
    }

    [Fact]
    public void TheFingerprintChangesWithWhatChangesBehaviour()
    {
        var reference = PtNetFingerprint.Of(Net());

        Assert.NotEqual(reference, PtNetFingerprint.Of(Net(marking: 2)));
        Assert.NotEqual(reference, PtNetFingerprint.Of(Net(weight: 2)));

        var reversed = Net();
        reversed.Arcs[0].SourceId = "t1";
        reversed.Arcs[0].TargetId = "p1";
        Assert.NotEqual(reference, PtNetFingerprint.Of(reversed));

        var extraNode = Net();
        extraNode.Transitions.Add(new PtTransition { Id = "t2" });
        Assert.NotEqual(reference, PtNetFingerprint.Of(extraNode));

        var renamedNode = Net();
        renamedNode.Places[0].Id = "p9";
        renamedNode.Arcs[0].SourceId = "p9";
        Assert.NotEqual(reference, PtNetFingerprint.Of(renamedNode));
    }

    [Fact]
    public void TheFingerprintIsTheSameOnEveryRouteForMps500WithGuidIds()
    {
        var (doc, ih) = LoadMps500();
        var read = CaexToPtNet.Read(ih).Single();
        Assert.Contains(read.Places, p => p.Name == "Result_OK");
        var reference = PtNetFingerprint.Of(read);

        // Through PNML.
        var viaPnml = Pnml.Read(Pnml.Write(read));
        Assert.Equal(reference, PtNetFingerprint.Of(viaPnml));

        // Through PNML into a fresh document and out again.
        var fresh = CAEXDocument.New_CAEXDocument();
        var written = PtNetToCaex.AppendInto(fresh, viaPnml, "Fresh");
        Assert.Equal(reference, PtNetFingerprint.Of(CaexToPtNet.Read(written).Single()));

        // Through an update of the original document.
        PtNetUpdater.UpdateInPlace(doc, ih, viaPnml);
        Assert.Equal(reference, PtNetFingerprint.Of(CaexToPtNet.Read(ih).Single()));
    }

    // ── WriteAnalysis ───────────────────────────────────────────────────────

    [Fact]
    public void WriteAnalysisWritesEveryChildWithTypeAndDescription()
    {
        var (doc, ih) = Seeded();
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());

        var container = Container(ih);
        Assert.Equal("xs:string", container.AttributeDataType);
        Assert.Equal("1", container.Version);
        Assert.False(string.IsNullOrWhiteSpace(container.Description));
        Assert.Null(container.RefAttributeType);

        var expected = new (string Name, string Type, string Value)[]
        {
            ("NetClass", "xs:string", "state machine, free choice"),
            ("Bounded", "xs:string", "true"),
            ("Bound", "xs:nonNegativeInteger", "3"),
            ("Live", "xs:string", "false"),
            ("DeadlockFree", "xs:string", "unknown"),
            ("Sound", "xs:string", "true"),
            ("ProvenBy", "xs:string", "Bounded"),
            ("Markings", "xs:nonNegativeInteger", "25"),
            ("SearchComplete", "xs:boolean", "true"),
            ("Limits", "xs:string", "20000 markings, 2000 ms"),
            ("NetFingerprint", "xs:string", PtNetFingerprint.Of(Net())),
            ("AnalysedAt", "xs:dateTime", "2026-11-17T08:30:00Z"),
            ("AnalysedBy", "xs:string", "AMLPetriNet 0.1.19, petrinetjs 0.7.0"),
        };

        Assert.Equal(expected.Select(e => e.Name), container.Attribute.Select(a => a.Name));
        foreach (var (name, type, value) in expected)
        {
            var child = container.Attribute[name]!;
            Assert.Equal(type, child.AttributeDataType);
            Assert.Equal(value, child.Value);
            Assert.False(string.IsNullOrWhiteSpace(child.Description), name + " has no Description");
            Assert.Null(child.RefAttributeType);
        }
    }

    [Fact]
    public void OptionalChildrenAreLeftOutWhenTheyAreEmpty()
    {
        var (doc, ih) = Seeded();
        var stamp = Stamp(sound: null, bound: null, provenBy: null) with { NetClasses = Array.Empty<string>() };
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), stamp);

        var names = Container(ih).Attribute.Select(a => a.Name).ToList();
        Assert.DoesNotContain("Sound", names);
        Assert.DoesNotContain("Bound", names);
        Assert.DoesNotContain("ProvenBy", names);
        Assert.Equal("none", Container(ih).Attribute["NetClass"]!.Value);

        // Bound is only written for a net known to be bounded.
        var (doc2, ih2) = Seeded();
        PtNetUpdater.WriteAnalysis(doc2, ih2, Net(), Stamp() with { Bounded = "unknown" });
        Assert.DoesNotContain("Bound", Container(ih2).Attribute.Select(a => a.Name));
    }

    [Fact]
    public void ASecondWriteLeavesOneContainerInTheSamePlace()
    {
        var (doc, ih) = Seeded();
        var net = NetElement(ih);
        net.Attribute.Append("Before").Value = "1";
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());
        net.Attribute.Append("After").Value = "2";

        var order = net.Attribute.Select(a => a.Name).ToList();
        PtNetUpdater.WriteAnalysis(doc, ih, Net(),
            Stamp() with { Live = "true", AnalysedAt = new DateTime(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc) });

        Assert.Equal(order, net.Attribute.Select(a => a.Name));
        Assert.Single(net.Attribute, a => a.Name == "AnalysisResult");
        Assert.Equal("true", Container(ih).Attribute["Live"]!.Value);
        Assert.Equal("2027-01-02T03:04:05Z", Container(ih).Attribute["AnalysedAt"]!.Value);
        Assert.Equal(13, Container(ih).Attribute.Count());
    }

    [Fact]
    public void WriteAnalysisRefusesAForeignContainerWithoutWriting()
    {
        var (doc, ih) = Seeded();
        var foreign = NetElement(ih).Attribute.Append(PtNames.Attributes.AnalysisResult);
        foreign.Attribute.Append("Verdict").Value = "mine";
        var before = Snapshot(doc);

        Assert.Throws<InvalidOperationException>(() => PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp()));
        Assert.Equal(before, Snapshot(doc));
    }

    [Fact]
    public void WriteAnalysisRefusesADifferentNetWithoutWriting()
    {
        var (doc, ih) = Seeded();
        var before = Snapshot(doc);

        var ex = Assert.Throws<InvalidOperationException>(
            () => PtNetUpdater.WriteAnalysis(doc, ih, Net(marking: 7), Stamp()));
        Assert.Contains("Nothing was written", ex.Message);
        Assert.Equal(before, Snapshot(doc));

        Assert.Throws<InvalidOperationException>(() => PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp(), netIndex: 4));
        Assert.Equal(before, Snapshot(doc));
    }

    [Fact]
    public void WriteAnalysisRefusesUnresolvedElementsWithoutWriting()
    {
        var (doc, ih) = Seeded();
        foreach (var link in NetElement(ih).InternalLink.ToList()) link.Remove();
        var net = CaexToPtNet.Read(ih).Single();
        Assert.NotEmpty(net.Unresolved);
        var before = Snapshot(doc);

        Assert.Throws<InvalidOperationException>(() => PtNetUpdater.WriteAnalysis(doc, ih, net, Stamp()));
        Assert.Equal(before, Snapshot(doc));
    }

    [Fact]
    public void WriteAnalysisRejectsAnInvalidVerdict()
    {
        var (doc, ih) = Seeded();
        Assert.Throws<ArgumentException>(() => PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp() with { Live = "maybe" }));
    }

    [Fact]
    public void WriteAnalysisAddsNoLibraryOrAliasToMps500()
    {
        var (doc, ih) = LoadMps500();
        var libraries = LibraryLines(doc);
        var references = doc.CAEXFile.ExternalReference.Select(r => r.Alias + r.Path).ToList();
        var net = CaexToPtNet.Read(ih).Single();

        PtNetUpdater.WriteAnalysis(doc, ih, net, Stamp());

        Assert.Equal(libraries, LibraryLines(doc));
        Assert.Equal(references, doc.CAEXFile.ExternalReference.Select(r => r.Alias + r.Path).ToList());
        Assert.Equal(PtNetFingerprint.Of(net), Container(ih).Attribute["NetFingerprint"]!.Value);
        Assert.Equal(PtStampState.Current, PtNetUpdater.StampState(ih, net));
    }

    private static List<string> LibraryLines(CAEXDocument doc) =>
        doc.CAEXFile.SystemUnitClassLib.Select(l => "S " + l.Name)
            .Concat(doc.CAEXFile.RoleClassLib.Select(l => "R " + l.Name))
            .Concat(doc.CAEXFile.InterfaceClassLib.Select(l => "I " + l.Name))
            .Concat(doc.CAEXFile.AttributeTypeLib.Select(l => "A " + l.Name))
            .ToList();

    // ── UpdateInPlace ───────────────────────────────────────────────────────

    [Fact]
    public void UpdatingWithTheSameNetKeepsTheStampByteIdentical()
    {
        var (doc, ih) = Seeded();
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());
        var before = Snapshot(doc);

        var summary = PtNetUpdater.UpdateInPlace(doc, ih, Net());

        Assert.Empty(summary.Notes);
        Assert.Equal(before, Snapshot(doc));
    }

    [Fact]
    public void MovingOrRenamingKeepsTheStamp()
    {
        var (doc, ih) = Seeded();
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());
        var stamp = Container(ih).Node.ToString();

        var moved = Net();
        moved.Name = "Another name";
        moved.Places[0].Name = "Else";
        moved.Places[0].Bounds = new PtBounds(300, 300, 50, 50);
        moved.Transitions[0].Name = "Fire";
        var summary = PtNetUpdater.UpdateInPlace(doc, ih, moved);

        Assert.DoesNotContain(summary.Notes, n => n.Contains("analysis result"));
        Assert.Equal(stamp, Container(ih).Node.ToString());
    }

    [Fact]
    public void AChangedMarkingRemovesTheStampWithANote()
    {
        var (doc, ih) = Seeded();
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());

        var summary = PtNetUpdater.UpdateInPlace(doc, ih, Net(marking: 4));

        Assert.DoesNotContain(NetElement(ih).Attribute, a => a.Name == PtNames.Attributes.AnalysisResult);
        Assert.Contains("Removed the analysis result of 'Net': the net changed. Write it again from the Net menu.",
            summary.Notes);
        Assert.Equal(PtStampState.None, PtNetUpdater.StampState(ih, Net(marking: 4)));
    }

    [Fact]
    public void AForeignContainerIsLeftAloneByAnUpdate()
    {
        var (doc, ih) = Seeded();
        var foreign = NetElement(ih).Attribute.Append(PtNames.Attributes.AnalysisResult);
        foreign.Attribute.Append("Verdict").Value = "mine";
        var mine = Container(ih).Node.ToString();

        var summary = PtNetUpdater.UpdateInPlace(doc, ih, Net(marking: 4));

        Assert.DoesNotContain(summary.Notes, n => n.Contains("analysis result"));
        Assert.Equal(mine, Container(ih).Node.ToString());
    }

    [Fact]
    public void StampStateReportsOutOfDate()
    {
        var (doc, ih) = Seeded();
        Assert.Equal(PtStampState.None, PtNetUpdater.StampState(ih, Net()));
        PtNetUpdater.WriteAnalysis(doc, ih, Net(), Stamp());
        Assert.Equal(PtStampState.Current, PtNetUpdater.StampState(ih, Net()));
        Assert.Equal(PtStampState.OutOfDate, PtNetUpdater.StampState(ih, Net(weight: 2)));
    }

    // ── round trip check and PNML ───────────────────────────────────────────

    [Fact]
    public void TheRoundTripCheckPassesOnAStampedDocument()
    {
        var (doc, ih) = LoadMps500();
        PtNetUpdater.WriteAnalysis(doc, ih, CaexToPtNet.Read(ih).Single(), Stamp());

        var report = PtRoundTripCheck.Run(doc, Hierarchy);

        Assert.True(report.Passed, report.ToString());
    }

    [Fact]
    public void TheComparisonLeavesOurContainerOutOfEverythingElse()
    {
        var (plain, plainIh) = LoadMps500();
        var (stamped, stampedIh) = LoadMps500();
        PtNetUpdater.WriteAnalysis(stamped, stampedIh, CaexToPtNet.Read(stampedIh).Single(), Stamp());

        var report = PtRoundTripCheck.Compare(plain, stamped, Hierarchy);

        Assert.True(report.Passed, report.ToString());
        Assert.True(PtRoundTripCheck.Compare(stamped, plain, Hierarchy).Passed);
    }

    [Fact]
    public void AForeignContainerStillCountsAsAChange()
    {
        var (plain, _) = LoadMps500();
        var (edited, editedIh) = LoadMps500();
        var net = editedIh.InternalElement.First(e => e.Attribute[PtNames.Attributes.Identification] != null);
        net.Attribute.Append(PtNames.Attributes.AnalysisResult).Attribute.Append("Verdict").Value = "mine";

        var report = PtRoundTripCheck.Compare(plain, edited, Hierarchy);

        Assert.False(report.Passed);
    }

    [Fact]
    public void ThePnmlExportIsTheSameWithAndWithoutTheStamp()
    {
        var (doc, ih) = LoadMps500();
        var without = Pnml.Write(CaexToPtNet.Read(ih).Single());

        PtNetUpdater.WriteAnalysis(doc, ih, CaexToPtNet.Read(ih).Single(), Stamp());
        var with = Pnml.Write(CaexToPtNet.Read(ih).Single());

        Assert.Equal(without, with);
        Assert.DoesNotContain("AnalysisResult", with);
    }
}
