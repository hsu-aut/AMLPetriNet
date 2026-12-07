using System.Text.RegularExpressions;
using System.Xml.Linq;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using PtMapper.Conversion.Models;
using Xunit;

namespace PtMapper.Tests;

/// <summary>
/// Rainer Drath (2026-12-07): the AML Editor and Aml.Engine write a GUID without braces, so the mapper does too.
/// Documents written earlier keep their ids until <see cref="CaexIds.RemoveBraces"/> is asked for.
/// </summary>
public class BareIdsTests
{
    private static readonly Regex Braced = new(@"\{[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\}");

    private static PtNet Net()
    {
        var net = new PtNet { Id = "n1", Name = "Net" };
        net.Places.Add(new PtPlace { Id = "p1", Name = "P", InitialMarking = 1 });
        net.Transitions.Add(new PtTransition { Id = "t1", Name = "T" });
        net.Arcs.Add(new PtArc { Id = "a1", SourceId = "p1", TargetId = "t1" });
        return net;
    }

    /// <summary>The old form: every id in the document with braces, and what points at it.</summary>
    private static CAEXDocument BraceAll(CAEXDocument doc)
    {
        var xml = doc.CAEXFile.Node.ToString();
        var ids = doc.CAEXFile.Node.DescendantsAndSelf().Attributes("ID").Select(a => a.Value).Where(v => Guid.TryParseExact(v, "D", out _)).ToHashSet();
        foreach (var id in ids) xml = xml.Replace(id, "{" + id + "}");
        return CAEXDocument.LoadFromString(xml);
    }

    [Fact]
    public void A_new_document_has_no_braces_in_ids_or_in_what_points_to_them()
    {
        var doc = PtNetToCaex.Convert(Net());

        Assert.DoesNotMatch(Braced, doc.CAEXFile.Node.ToString());
        Assert.All(doc.CAEXFile.Node.DescendantsAndSelf().Attributes("ID"), id => Assert.DoesNotContain('{', id.Value));
    }

    [Fact]
    public void The_ids_are_stable_and_distinct()
    {
        var a = PtIds.Element("p1");

        Assert.Equal(a, PtIds.Element("p1"));
        Assert.NotEqual(a, PtIds.Element("p2"));
        Assert.True(Guid.TryParseExact(a, "D", out _));
    }

    [Fact]
    public void Braces_are_removed_from_ids_and_from_what_refers_to_them()
    {
        var doc = PtNetToCaex.Convert(Net());
        var braced = BraceAll(doc);   // test helper: the old form
        Assert.Matches(Braced, braced.CAEXFile.Node.ToString());

        var result = CaexIds.RemoveBraces(braced);

        Assert.True(result.Renamed > 0);
        Assert.Empty(result.Kept);
        Assert.DoesNotMatch(Braced, braced.CAEXFile.Node.ToString());
        Assert.Equal(0, CaexIds.CountRemovable(braced));
    }

    [Fact]
    public void Removing_braces_keeps_the_document_the_same_net()
    {
        var doc = PtNetToCaex.Convert(Net());
        var before = CaexToPtNet.Read(doc.CAEXFile.InstanceHierarchy[0])[0];
        var braced = BraceAll(doc);

        CaexIds.RemoveBraces(braced);

        var after = CaexToPtNet.Read(braced.CAEXFile.InstanceHierarchy[0])[0];
        Assert.Equal(before.Places.Select(p => p.Name), after.Places.Select(p => p.Name));
        Assert.Equal(before.Arcs.Count, after.Arcs.Count);
        Assert.Empty(after.Warnings);
    }

    [Fact]
    public void An_id_whose_bare_form_is_taken_stays_and_is_reported()
    {
        var doc = PtNetToCaex.Convert(Net());
        var net = doc.CAEXFile.InstanceHierarchy[0].InternalElement[0];
        var taken = net.InternalElement[0];
        var other = net.InternalElement[1];
        var bare = taken.ID;
        other.ID = "{" + bare + "}";

        var result = CaexIds.RemoveBraces(doc);

        Assert.Equal("{" + bare + "}", other.ID);
        Assert.Single(result.Kept);
    }

    [Fact]
    public void Things_that_are_no_guids_are_left_alone()
    {
        var doc = PtNetToCaex.Convert(Net());
        var net = doc.CAEXFile.InstanceHierarchy[0].InternalElement[0];
        net.InternalElement[0].Attribute.Append("Note").Value = "{not a guid}";

        CaexIds.RemoveBraces(doc);

        Assert.Equal("{not a guid}", net.InternalElement[0].Attribute["Note"]!.Value);
    }

    [Fact]
    public void Derived_ids_do_not_depend_on_the_owners_braces()
    {
        const string owner = "0d3be96f-332f-5cd9-a29b-2ccf13af78a5";

        Assert.Equal(PtIds.Interface(owner, "Source"), PtIds.Interface("{" + owner + "}", "Source"));
        Assert.Equal(PtIds.Link(owner, "source"), PtIds.Link("{" + owner + "}", "source"));
    }
}
