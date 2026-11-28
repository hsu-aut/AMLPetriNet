using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using Xunit;

namespace Aml.Editor.Plugin.PetriNet.Tests;

/// <summary>
/// Live values (2026-11-28): the viewer follows the values of the open document as the editor,
/// or another plugin such as AMLOpcUa, changes them. Many changes at once come as one batch,
/// the newest value per attribute.
/// </summary>
[Collection("Engine")]
public class ValueWatchTests
{
    private static (CAEXDocument Doc, InternalElementType Arm) Plant()
    {
        var doc = CAEXDocument.New_CAEXDocument();
        var station = doc.CAEXFile.InstanceHierarchy.Append("Plant").InternalElement.Append("ST10");
        var arm = station.InternalElement.Append("SwivelArm");
        arm.Attribute.Append("Value").Value = "0";
        return (doc, arm);
    }

    [Fact]
    public void A_value_changed_in_the_document_is_reported_with_its_element_and_attribute()
    {
        var (doc, arm) = Plant();
        var later = new List<Action>();
        var seen = new List<IReadOnlyList<ValueChange>>();
        using var watch = new ValueWatch(doc, seen.Add, later.Add);

        arm.Attribute["Value"]!.Value = "90";
        arm.Attribute["Value"]!.Value = "112.5";
        foreach (var a in later.ToList()) a();

        var change = Assert.Single(Assert.Single(seen));
        Assert.Equal(new ValueChange(arm.ID, "Value", "112.5"), change);
    }

    [Fact]
    public void A_nested_attribute_is_named_by_its_path()
    {
        var (doc, arm) = Plant();
        var limits = arm.Attribute.Append("Limits");
        var high = limits.Attribute.Append("High");
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        using var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);

        high.Value = "1400";
        foreach (var a in later.ToList()) a();

        Assert.Equal(new ValueChange(arm.ID, "Limits/High", "1400"), Assert.Single(seen));
    }

    [Fact]
    public void Changes_of_names_or_new_elements_are_no_value_changes()
    {
        var (doc, arm) = Plant();
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        using var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);

        arm.Name = "Arm";
        arm.InternalElement.Append("Gripper");
        foreach (var a in later.ToList()) a();

        Assert.Empty(seen);
    }

    // Probe on the robot cell (2026-11-28): CAEX 2.15 has no XML namespace, and no change was heard.
    [Fact]
    public void A_value_of_a_CAEX_2_15_document_is_reported_as_well()
    {
        var doc = CAEXDocument.New_CAEXDocument(CAEXDocument.CAEXSchema.CAEX2_15);
        var arm = doc.CAEXFile.InstanceHierarchy.Append("Plant").InternalElement.Append("Arm");
        arm.Attribute.Append("Value").Value = "0";
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        using var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);

        arm.Attribute["Value"]!.Value = "45";
        foreach (var a in later.ToList()) a();

        Assert.Equal(new ValueChange(arm.ID, "Value", "45"), Assert.Single(seen));
    }

    // Review 2026-11-28 (I3): an attribute of an interface is not the element's own.
    [Fact]
    public void An_attribute_of_an_interface_is_no_value_of_the_element()
    {
        var (doc, arm) = Plant();
        var signal = arm.ExternalInterface.Append("Signal");
        var value = signal.Attribute.Append("Value");
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        using var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);

        value.Value = "42";
        foreach (var a in later.ToList()) a();

        Assert.Empty(seen);
    }

    // Review 2026-11-28 (M2): a value removed is reported as none; a unit or data type is no value.
    [Fact]
    public void A_value_removed_is_reported_as_none_and_a_unit_is_no_value()
    {
        var (doc, arm) = Plant();
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        using var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);

        arm.Attribute["Value"]!.Unit = "rpm";
        arm.Attribute["Value"]!.AttributeDataType = "xs:double";
        foreach (var a in later.ToList()) a();
        Assert.Empty(seen);

        arm.Attribute["Value"]!.Value = null;
        foreach (var a in later.ToList()) a();
        Assert.Equal(new ValueChange(arm.ID, "Value", null), Assert.Single(seen));
    }

    [Fact]
    public void After_disposing_nothing_is_reported()
    {
        var (doc, arm) = Plant();
        var later = new List<Action>();
        var seen = new List<ValueChange>();
        var watch = new ValueWatch(doc, c => seen.AddRange(c), later.Add);
        watch.Dispose();

        arm.Attribute["Value"]!.Value = "90";
        foreach (var a in later.ToList()) a();

        Assert.Empty(seen);
    }
}
