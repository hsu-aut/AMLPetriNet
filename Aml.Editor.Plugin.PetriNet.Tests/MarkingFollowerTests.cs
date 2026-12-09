using System.IO;
using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>Following the marking: places that carry a FollowMarking interface linked to a value take its number as their tokens.</summary>
[Collection("Engine")]
public class MarkingFollowerTests
{
    private static readonly DateTime Noon = new(2026, 12, 9, 12, 0, 0);

    private static (CAEXDocument Doc, InternalElementType Net, InternalElementType Plant, List<string> Places) QualityGate()
    {
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && root == null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Aml.Editor.Plugin.PetriNet.sln"))) root = dir.FullName;
        var doc = CAEXDocument.LoadFromFile(Path.Combine(root!, "examples", "quality-gate.aml"));
        var ih = doc.CAEXFile.InstanceHierarchy.First(h => CaexToPtNet.ContainsNet(h));
        var plant = doc.CAEXFile.InstanceHierarchy.Append("Plant").InternalElement.Append("Station");
        var net = CaexToPtNet.NetElements(ih)[0];
        return (doc, net, plant, CaexToPtNet.Read(ih)[0].Places.Select(p => p.Id).ToList());
    }

    private static ExternalInterfaceType Signal(InternalElementType owner, string name)
    {
        var i = owner.ExternalInterface.Append(name);
        i.RefBaseClassPath = SignalBindings.SignalClass;
        i.ID = Guid.NewGuid().ToString();
        return i;
    }

    /// <summary>A value element holding <paramref name="value"/>, linked from the FollowMarking interface of each place.</summary>
    private static InternalElementType Mark(InternalElementType net, InternalElementType plant, string name, string value, params string[] placeIds)
    {
        var element = plant.InternalElement.Append(name);
        element.Attribute.Append("Value").Value = value;
        var side = Signal(element, "Marking");
        foreach (var id in placeIds)
        {
            var place = CaexToPtNet.FindElement(net, id)!;
            var link = plant.InternalLink.Append($"{name}{id}");
            link.RefPartnerSideA = Signal(place, MarkingBindings.InterfaceName).ID;
            link.RefPartnerSideB = side.ID;
        }
        return element;
    }

    [Fact]
    public void A_place_follows_the_value_its_interface_is_linked_to()
    {
        var (_, net, plant, places) = QualityGate();
        Mark(net, plant, "Ready", "2", places[0]);
        var follower = new MarkingFollower(() => Noon);

        var now = follower.Start(net);

        Assert.Equal([new PlaceMarking(places[0], 2)], now);
        Assert.Single(follower.Bindings.Bindings);
    }

    [Fact]
    public void Places_that_share_a_value_all_take_it()
    {
        var (_, net, plant, places) = QualityGate();
        var value = Mark(net, plant, "Shared", "1", places[0], places[1]);
        var follower = new MarkingFollower(() => Noon);
        follower.Start(net);

        var set = follower.Take([new ValueChange(value.ID, "Value", "3")]);

        Assert.Equal(2, set.Count);
        Assert.All(set, p => Assert.Equal(3, p.Count));
    }

    [Fact]
    public void An_unchanged_or_unreadable_value_sets_nothing()
    {
        var (_, net, plant, places) = QualityGate();
        var value = Mark(net, plant, "Ready", "1", places[0]);
        var follower = new MarkingFollower(() => Noon);
        follower.Start(net);

        Assert.Empty(follower.Take([new ValueChange(value.ID, "Value", "1")]));
        Assert.Empty(follower.Take([new ValueChange(value.ID, "Value", "-2")]));
        Assert.Empty(follower.Take([new ValueChange(value.ID, "Value", "true")]));
        Assert.Contains(follower.Rows, r => r.Deviation && r.Result.Contains("no marking"));
        Assert.Equal([new PlaceMarking(places[0], 0)], follower.Take([new ValueChange(value.ID, "Value", "0")]));
    }

    [Fact]
    public void A_place_without_a_link_keeps_its_marking_and_says_so()
    {
        var (_, net, plant, places) = QualityGate();
        Signal(CaexToPtNet.FindElement(net, places[0])!, MarkingBindings.InterfaceName);
        var follower = new MarkingFollower(() => Noon);

        Assert.Empty(follower.Start(net));
        Assert.Empty(follower.Bindings.Bindings);
        Assert.Single(follower.Bindings.Problems);
    }

    [Fact]
    public void A_value_of_no_binding_is_ignored()
    {
        var (_, net, plant, places) = QualityGate();
        Mark(net, plant, "Ready", "1", places[0]);
        var follower = new MarkingFollower(() => Noon);
        follower.Start(net);

        Assert.Empty(follower.Take([new ValueChange("someone-else", "Value", "5")]));
    }
}
