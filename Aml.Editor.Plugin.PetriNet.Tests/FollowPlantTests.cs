using System.IO;
using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>
/// Following the plant (2026-11-28, idea 21 of the AMLOpcUa programme): a transition is bound to a
/// signal of the document, by a link or by its name; a signal that comes fires it.
/// </summary>
[Collection("Engine")]
public class SignalBindingsTests
{
    private static string Example(string name)
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Aml.Editor.Plugin.PetriNet.sln")))
                return Path.Combine(dir.FullName, "examples", name);
        throw new DirectoryNotFoundException("The repository root was not found.");
    }

    /// <summary>The quality gate net, and a hierarchy "Plant" beside it for the values.</summary>
    private static (CAEXDocument Doc, InternalElementType Net, InternalElementType Plant) QualityGate()
    {
        var doc = CAEXDocument.LoadFromFile(Example("quality-gate.aml"));
        var ih = doc.CAEXFile.InstanceHierarchy.First(h => CaexToPtNet.ContainsNet(h));
        var net = CaexToPtNet.NetElements(ih)[0];
        var plant = doc.CAEXFile.InstanceHierarchy.Append("Plant").InternalElement.Append("Station");
        return (doc, net, plant);
    }

    private static InternalElementType Value(InternalElementType parent, string name, string value = "false")
    {
        var e = parent.InternalElement.Append(name);
        e.Attribute.Append("Value").Value = value;
        return e;
    }

    private static InternalElementType Transition(InternalElementType net, string name) =>
        net.InternalElement.First(e => e.Name == name);

    [Fact]
    public void A_transition_follows_the_one_value_of_its_name()
    {
        var (doc, net, plant) = QualityGate();
        var inspect = Value(plant, "Inspect");

        var found = SignalBindings.Of(net);

        var binding = Assert.Single(found.Bindings);
        Assert.Equal(("Inspect", inspect.ID, "name"), (binding.TransitionName, binding.Value.ID, binding.How));
        var ih = (InstanceHierarchyType)net.CAEXParent!;
        Assert.Equal(CaexToPtNet.Read(ih)[0].Transitions.First(t => t.Name == "Inspect").Id, binding.TransitionId);
    }

    [Fact]
    public void Two_values_of_the_same_name_bind_none_and_say_so()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Inspect");
        Value(plant.InternalElement.Append("Other"), "Inspect");

        var found = SignalBindings.Of(net);

        Assert.Empty(found.Bindings);
        Assert.Contains(found.Problems, p => p.Contains("Inspect"));
    }

    [Fact]
    public void Binding_by_hand_writes_a_link_that_wins_over_the_name()
    {
        var (_, net, plant) = QualityGate();
        Value(plant, "Approve");
        var ok = Value(plant, "ResultOK");

        SignalBindings.Bind(Transition(net, "Approve"), ok);
        var found = SignalBindings.Of(net);

        var binding = Assert.Single(found.Bindings);
        Assert.Equal(("Approve", ok.ID, "link"), (binding.TransitionName, binding.Value.ID, binding.How));
    }

    [Fact]
    public void A_binding_removed_leaves_the_transition_as_before()
    {
        var (_, net, plant) = QualityGate();
        var ok = Value(plant, "ResultOK");
        var approve = Transition(net, "Approve");
        var interfacesBefore = approve.ExternalInterface.Count;

        SignalBindings.Bind(approve, ok);
        Assert.True(SignalBindings.Unbind(approve));

        Assert.Empty(SignalBindings.Of(net).Bindings);
        Assert.Equal(interfacesBefore, approve.ExternalInterface.Count);
        Assert.Empty(ok.ExternalInterface);
    }

    [Fact]
    public void A_binding_survives_writing_the_net_back()
    {
        var (doc, net, plant) = QualityGate();
        var ok = Value(plant, "ResultOK");
        SignalBindings.Bind(Transition(net, "Approve"), ok);
        var ih = (InstanceHierarchyType)net.CAEXParent!;

        PtNetUpdater.UpdateInPlace(doc, ih, CaexToPtNet.Read(ih)[0]);

        Assert.Equal("link", Assert.Single(SignalBindings.Of(CaexToPtNet.NetElements(ih)[0]).Bindings).How);
        Assert.Empty(CaexToPtNet.Read(ih)[0].Warnings);
    }

    [Fact]
    public void The_values_offered_for_binding_are_the_elements_with_a_value_outside_the_nets()
    {
        var (doc, _, plant) = QualityGate();
        var speed = Value(plant, "Speed", "12");

        var offered = SignalBindings.Candidates(doc);

        Assert.Equal(new[] { speed.ID }, offered.Select(e => e.ID).ToArray());
    }

    // Review 2026-11-28 (I2): what others linked to a transition stays.
    [Fact]
    public void Binding_and_unbinding_leave_the_links_of_others_alone()
    {
        var (_, net, plant) = QualityGate();
        var approve = Transition(net, "Approve");
        var sensor = plant.InternalElement.Append("Sensor");
        var theirs = approve.ExternalInterface.Append("Sensor");
        theirs.RefBaseClassPath = SignalBindings.SignalClass;
        var sensorSide = sensor.ExternalInterface.Append("Out");
        sensorSide.RefBaseClassPath = SignalBindings.SignalClass;
        var link = net.InternalLink.Append("TheirLink");
        link.RefPartnerSideA = theirs.ID;
        link.RefPartnerSideB = sensorSide.ID;
        var ok = Value(plant, "ResultOK");

        SignalBindings.Bind(approve, ok);
        Assert.True(SignalBindings.Unbind(approve));

        Assert.Contains(net.InternalLink, l => l.Name == "TheirLink");
        Assert.Contains(approve.ExternalInterface, i => i.Name == "Sensor");
        Assert.Contains(sensor.ExternalInterface, i => i.Name == "Out");
        Assert.False(SignalBindings.Unbind(approve));
    }

    // Review 2026-11-28 (M5): the interface class as the document knows it, here through its alias.
    [Fact]
    public void A_bound_interface_names_its_class_through_the_documents_alias()
    {
        var (_, net, plant) = QualityGate();
        var ok = Value(plant, "ResultOK");

        SignalBindings.Bind(Transition(net, "Approve"), ok);

        Assert.StartsWith("AutomationMLBaseLibrariesAMLEd22_11_0@", Transition(net, "Approve").ExternalInterface.Last().RefBaseClassPath);
    }

    // The example of docs/follow-plant.md: every transition of the drilling station follows a value, two by a link, one by its name.
    [Fact]
    public void The_drilling_station_example_binds_every_transition()
    {
        var doc = CAEXDocument.LoadFromFile(Example(Path.Combine("follow-plant", "drilling-station.aml")));
        var ih = doc.CAEXFile.InstanceHierarchy.First(h => CaexToPtNet.ContainsNet(h));

        var found = SignalBindings.Of(CaexToPtNet.NetElements(ih)[0]);

        Assert.Empty(found.Problems);
        Assert.Equal(
            new[] { ("Drill", "Drill", "name"), ("Load", "PartPresent", "link"), ("Unload", "PartsProduced", "link") },
            found.Bindings.Select(b => (b.TransitionName, b.Value.Name, b.How)).OrderBy(b => b.TransitionName).ToArray());
        Assert.Equal(new[] { "Drill", "PartPresent", "PartsProduced" }, SignalBindings.Candidates(doc).Select(e => e.Name).OrderBy(n => n).ToArray());
    }

    // Review 2026-12-01: the example was written by hand and once had its links after the RoleRequirements.
    [Fact]
    public void The_drilling_station_example_is_valid_caex()
    {
        var root = Path.GetDirectoryName(Example("x"))!;
        var schemas = new System.Xml.Schema.XmlSchemaSet();
        schemas.Add("http://www.dke.de/CAEX", Path.Combine(root, "..", "libraries", "CAEX_ClassModel_V.3.0.xsd"));
        var errors = new List<string>();
        var settings = new System.Xml.XmlReaderSettings { ValidationType = System.Xml.ValidationType.Schema, Schemas = schemas };
        settings.ValidationEventHandler += (_, e) => errors.Add($"{e.Severity}: {e.Message}");

        using (var reader = System.Xml.XmlReader.Create(Path.Combine(root, "follow-plant", "drilling-station.aml"), settings))
            while (reader.Read()) { }

        Assert.Empty(errors);
    }
}

public class SignalEdgesTests
{
    [Fact]
    public void A_switch_comes_when_it_turns_true_and_its_first_value_only_starts_it()
    {
        var edges = new SignalEdges();

        Assert.Equal(0, edges.Take("v", "true").Steps);
        Assert.Equal(0, edges.Take("v", "false").Steps);
        Assert.Equal(1, edges.Take("v", "true").Steps);
        Assert.Equal(0, edges.Take("v", "true").Steps);
    }

    [Fact]
    public void A_counter_comes_once_per_step_up_at_most_fifty_at_a_time()
    {
        var edges = new SignalEdges();
        edges.Take("c", "10");

        Assert.Equal(3, edges.Take("c", "13").Steps);
        Assert.Equal(0, edges.Take("c", "2").Steps);       // reset: counts on from here
        Assert.Equal(1, edges.Take("c", "3").Steps);
        var jump = edges.Take("c", "203");
        Assert.Equal((50, true), (jump.Steps, jump.Capped));
    }

    [Fact]
    public void A_number_with_a_fraction_is_no_signal()
    {
        var edges = new SignalEdges();
        edges.Take("x", "1.5");

        var next = edges.Take("x", "2.5");
        Assert.Equal(0, next.Steps);
        Assert.NotNull(next.Note);
    }

    [Fact]
    public void A_value_removed_starts_it_anew()
    {
        var edges = new SignalEdges();
        edges.Take("v", "false");
        edges.Take("v", null);

        Assert.Equal(0, edges.Take("v", "true").Steps);
    }

    // Review 2026-11-28 (M8): an emptied value is none, not a value of the wrong kind.
    [Fact]
    public void An_empty_value_is_none()
    {
        var edges = new SignalEdges();
        edges.Take("v", "false");

        Assert.Null(edges.Take("v", "").Note);
        Assert.Equal(0, edges.Take("v", "true").Steps);
    }
}
