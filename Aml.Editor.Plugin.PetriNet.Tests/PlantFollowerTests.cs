using System.IO;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>Following the plant: from the document's values to signals for the page, and the list of what happened.</summary>
[Collection("Engine")]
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

    // Review 2026-11-28 (I1): an answer from a page without a run is no deviation of the plant.
    [Fact]
    public void A_signal_the_page_could_not_take_is_no_deviation()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var id = follower.Start(net).Bindings[0].TransitionId;

        follower.Took(new PlantFollowed(id, "Inspect", 0, 1, "the net is not running") { NotRunning = true });

        Assert.Equal(0, follower.Deviations);
        Assert.False(Assert.Single(follower.Rows).Deviation);
    }

    // Review 2026-11-28 (M6): what kept a transition from a signal is in the list and the table.
    [Fact]
    public void Binding_problems_are_rows_of_the_list()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        Value(plant.InternalElement.Append("Other"), "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        follower.Start(net);

        Assert.Contains(follower.Rows, r => r.Result.Contains("Inspect"));
        Assert.Contains("Inspect", follower.Csv().Split('\n')[1]);
    }

    // Review 2026-11-28 (M6): a long shift keeps the newest rows, and counts all.
    [Fact]
    public void The_list_keeps_the_newest_rows_and_counts_all()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var id = follower.Start(net).Bindings[0].TransitionId;

        for (var i = 0; i < PlantFollower.MaxRows + 10; i++) follower.Took(new PlantFollowed(id, "Inspect", 1, 0, null));

        Assert.Equal(PlantFollower.MaxRows, follower.Rows.Count);
        Assert.Equal(PlantFollower.MaxRows + 10, follower.Steps);
    }

    // Review 2026-11-28 (M3): an answer of a session before is not counted in this one.
    [Fact]
    public void An_answer_of_an_earlier_session_is_not_counted()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var id = follower.Start(net).Bindings[0].TransitionId;
        var session = follower.Session;
        follower.Start(net);

        follower.Took(new PlantFollowed(id, "Inspect", 1, 0, null) { Session = session });

        Assert.Equal(0, follower.Steps);
    }

    [Fact]
    public void The_transitions_that_follow_no_signal_go_to_the_page_and_their_steps_are_listed()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var bindings = follower.Start(net);

        var inspect = Assert.Single(bindings.Bindings).TransitionId;
        Assert.NotEmpty(follower.Silent);
        Assert.DoesNotContain(inspect, follower.Silent);

        follower.Took(new PlantFollowed(inspect, "Inspect", 1, 0, null)
        {
            Session = follower.Session,
            SettledBefore = [new SettledStep { Id = follower.Silent[0], Name = "Approve", Count = 2 }],
            Settled = [new SettledStep { Id = follower.Silent[0], Name = "Approve", Count = 1 }],
        });

        Assert.Equal(["fired without a signal 2 times", "fired", "fired without a signal"], follower.Rows.Select(r => r.Result).ToArray());
        Assert.Equal(1, follower.Steps);
    }

    [Fact]
    public void A_transition_whose_name_fits_two_values_is_not_left_to_fire_by_itself()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        Value(plant.InternalElement.Append("Other"), "Approve", "false");
        Value(plant, "Approve", "false");

        var bindings = new PlantFollower(() => Noon).Start(net);

        var approve = CaexToPtNet.Read((InstanceHierarchyType)net.CAEXParent!)[0].Transitions.First(t => t.Name == "Approve").Id;
        Assert.Contains(bindings.Problems, p => p.Contains("Approve"));
        Assert.DoesNotContain(approve, bindings.Silent);
    }

    [Fact]
    public void A_forced_step_is_listed_with_the_tokens_it_lacked_and_they_are_counted()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect", "false");
        var follower = new PlantFollower(() => Noon);
        var inspect = Assert.Single(follower.Start(net).Bindings).TransitionId;

        follower.Took(new PlantFollowed(inspect, "Inspect", 0, 1, "Waiting has 0 of 1") { Session = follower.Session, Missing = 1 });

        Assert.Contains("forced, 1 token missing", Assert.Single(follower.Rows).Result);
        Assert.EndsWith("1 deviation, 1 token missing.", follower.Status);
    }
}
