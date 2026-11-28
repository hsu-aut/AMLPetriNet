using System.IO;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>Following the plant: from the document's values to signals for the page, and the list of what happened.</summary>
public class PlantFollowerTests
{
    private static (CAEXDocument Doc, InternalElementType Net, InternalElementType Plant) QualityGate()
    {
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && root == null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Aml.Editor.Plugin.PetriNet.sln"))) root = dir.FullName;
        var doc = CAEXDocument.LoadFromFile(Path.Combine(root!, "examples", "quality-gate.aml"));
        var ih = doc.CAEXFile.InstanceHierarchy.First(h => CaexToPtNet.ContainsNet(h));
        var plant = doc.CAEXFile.InstanceHierarchy.Append("Plant").InternalElement.Append("Station");
        return (doc, CaexToPtNet.NetElements(ih)[0], plant);
    }

    private static InternalElementType Value(InternalElementType parent, string name, string value)
    {
        var e = parent.InternalElement.Append(name);
        e.Attribute.Append("Value").Value = value;
        return e;
    }

    private static readonly DateTime Noon = new(2026, 11, 28, 12, 0, 0);

    [Fact]
    public void A_switch_turning_true_becomes_a_signal_for_its_transition_once()
    {
        var (_, net, plant) = QualityGate();
        var inspect = Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var bindings = follower.Start(net);

        var signals = follower.Take([new ValueChange(inspect.ID, "Value", "true")]);
        var again = follower.Take([new ValueChange(inspect.ID, "Value", "true")]);

        var id = Assert.Single(bindings.Bindings).TransitionId;
        Assert.Equal(new[] { new PlantSignal(id, 1, "Inspect") }, signals);
        Assert.Empty(again);
    }

    [Fact]
    public void The_value_held_when_following_starts_is_no_signal()
    {
        var (_, net, plant) = QualityGate();
        var inspect = Value(plant, "Inspect", "true");
        var follower = new PlantFollower(() => Noon);
        follower.Start(net);

        Assert.Empty(follower.Take([new ValueChange(inspect.ID, "Value", "true")]));
    }

    [Fact]
    public void What_the_run_made_of_a_signal_is_listed_and_counted()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        Value(plant, "Approve", "false");
        var follower = new PlantFollower(() => Noon);
        var ids = follower.Start(net).Bindings.ToDictionary(b => b.TransitionName, b => b.TransitionId);

        follower.Took(new PlantFollowed(ids["Inspect"], "Inspect", 1, 0, null));
        follower.Took(new PlantFollowed(ids["Approve"], "Approve", 0, 1, "Result OK has 0 of 1"));

        Assert.Equal((1, 1), (follower.Steps, follower.Deviations));
        Assert.Equal(new[] { ("Inspect", false), ("Approve", true) }, follower.Rows.Select(r => (r.Transition, r.Deviation)).ToArray());
        Assert.Contains("Result OK has 0 of 1", follower.Rows[1].Result);
        Assert.Equal("Following the plant: 1 step, 1 deviation.", follower.Status);
    }

    [Fact]
    public void A_value_that_is_no_signal_is_said_once()
    {
        var (_, net, plant) = QualityGate();
        var inspect = Value(plant, "Inspect", "0.5");
        var follower = new PlantFollower(() => Noon);
        follower.Start(net);

        follower.Take([new ValueChange(inspect.ID, "Value", "1.5")]);
        follower.Take([new ValueChange(inspect.ID, "Value", "2.5")]);

        Assert.Single(follower.Rows, r => r.Result.Contains("no switch"));
    }

    [Fact]
    public void Changes_of_other_attributes_and_other_elements_are_no_signals()
    {
        var (_, net, plant) = QualityGate();
        var inspect = Value(plant, "Inspect", "false");
        var other = Value(plant, "Speed", "1");
        var follower = new PlantFollower(() => Noon);
        follower.Start(net);

        Assert.Empty(follower.Take([new ValueChange(inspect.ID, "Unit", "true"), new ValueChange(other.ID, "Value", "2")]));
    }

    [Fact]
    public void The_list_is_saved_as_a_table()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var id = follower.Start(net).Bindings[0].TransitionId;
        follower.Took(new PlantFollowed(id, "Inspect", 1, 0, null));

        var lines = follower.Csv().Split('\n', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal("Time;Transition;Signal;Result;Deviation", lines[0].TrimEnd('\r'));
        Assert.StartsWith("2026-11-28 12:00:00;Inspect;Inspect;fired;no", lines[1].TrimEnd('\r'));
    }
}
