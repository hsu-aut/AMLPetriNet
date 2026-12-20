using System.IO;
using Aml.Engine.CAEX;
using PtMapper.Conversion;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>Condition and Actions as the plugin shows them for a selected element.</summary>
[Collection("Engine")]
public class ElementNotesTests
{
    private static (InternalElementType Net, string TransitionId, string PlaceId) QualityGate()
    {
        string? root = null;
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null && root == null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "Aml.Editor.Plugin.PetriNet.sln"))) root = dir.FullName;
        var doc = CAEXDocument.LoadFromFile(Path.Combine(root!, "examples", "quality-gate.aml"));
        var ih = doc.CAEXFile.InstanceHierarchy.First(h => CaexToPtNet.ContainsNet(h));
        var net = CaexToPtNet.NetElements(ih)[0];
        var read = CaexToPtNet.Read(ih)[0];
        return (net, read.Transitions[0].Id, read.Places[0].Id);
    }

    private static void Set(InternalElementType e, string name, string value)
    {
        var a = e.Attribute.Append(name);
        a.AttributeDataType = "xs:string";
        a.Value = value;
    }

    [Fact]
    public void An_element_without_the_attributes_has_no_notes()
    {
        var (net, t, p) = QualityGate();

        Assert.Empty(ElementNotes.Of(net, t));
        Assert.Empty(ElementNotes.Of(net, p));
    }

    [Fact]
    public void Condition_and_Actions_are_read_as_the_document_holds_them()
    {
        var (net, t, p) = QualityGate();
        Set(CaexToPtNet.FindElement(net, t)!, "Condition", "T#2500ms & !STATION_1B1");
        Set(CaexToPtNet.FindElement(net, p)!, "Actions", "STATION_1M1,STATION_1M2");

        Assert.Equal([new ElementNote("Condition", "T#2500ms & !STATION_1B1")], ElementNotes.Of(net, t));
        Assert.Equal([new ElementNote("Actions", "STATION_1M1,STATION_1M2")], ElementNotes.Of(net, p));
    }

    [Fact]
    public void An_empty_value_is_left_out_and_both_attributes_come_in_a_fixed_order()
    {
        var (net, t, _) = QualityGate();
        var element = CaexToPtNet.FindElement(net, t)!;
        Set(element, "Actions", "A1");
        Set(element, "Condition", "x");
        Assert.Equal(["Condition", "Actions"], ElementNotes.Of(net, t).Select(n => n.Name));

        element.Attribute["Condition"]!.Value = "  ";
        Assert.Equal(["Actions"], ElementNotes.Of(net, t).Select(n => n.Name));
    }

    [Fact]
    public void A_line_names_the_element_and_keeps_to_one_line()
    {
        var line = ElementNotes.Line("Drill", [new ElementNote("Condition", "a\r\n& b"), new ElementNote("Actions", "M1")]);

        Assert.Equal("Drill:  Condition = a  & b   |   Actions = M1", line);
    }

    [Fact]
    public void An_id_the_net_does_not_have_gives_no_notes()
    {
        var (net, _, _) = QualityGate();

        Assert.Empty(ElementNotes.Of(net, "no-such-element"));
    }

    [Fact]
    public void The_strip_text_names_the_element_as_the_canvas_does_and_is_empty_without_notes()
    {
        var (net, t, p) = QualityGate();
        var transition = CaexToPtNet.FindElement(net, t)!;
        Set(transition, "Condition", "x");
        var shown = CaexToPtNet.Read((InstanceHierarchyType)net.CAEXParent)[0].FindNode(t)!.Name ?? transition.Name;

        Assert.Equal($"{shown}:  Condition = x", ElementNotes.Describe(net, t));
        Assert.Null(ElementNotes.Describe(net, p));
        Assert.Null(ElementNotes.Describe(net, "no-such-element"));
    }
}
