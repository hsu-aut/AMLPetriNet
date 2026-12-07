using Aml.Engine.CAEX;
using PtMapper.Conversion;
using PtMapper.Conversion.Models;
using Xunit;

namespace PtMapper.Tests;

/// <summary>Where the libraries a document points at are looked for, as the document says it (Drath, 2026-12-07).</summary>
[Collection("LibraryLocations")]
public class LibraryLocationsTests
{
    private static PtNet Net()
    {
        var net = new PtNet { Id = "n1", Name = "Net" };
        net.Places.Add(new PtPlace { Id = "p1", Name = "P" });
        return net;
    }

    private static string? Path(CAEXFileType caex, string alias) => caex.ExternalReference.FirstOrDefault(r => r.Alias == alias)?.Path;

    [Fact]
    public void The_defaults_are_full_addresses()
    {
        var d = LibraryLocations.Default;

        Assert.StartsWith("https://", d.AmlBase);
        Assert.EndsWith("AutomationML_Base_Libraries_AMLEd2_2.11.0.aml", d.AmlBase);
        Assert.StartsWith("https://", d.ObjectReferences);
        Assert.Equal("https://aml.fpbjs.net/OMG_DD_AttributeTypeLib_v0.1.aml", d.DiagramInterchange);
    }

    [Fact]
    public void A_new_document_points_at_the_base_libraries_by_address()
    {
        var doc = PtNetToCaex.Convert(Net());

        Assert.Equal(LibraryLocations.Default.AmlBase, Path(doc.CAEXFile, AmlBase.Alias));
    }

    [Fact]
    public void The_address_can_be_changed_for_what_is_written_next()
    {
        var before = LibraryLocations.Current;
        try
        {
            LibraryLocations.Current = LibraryLocations.Default with { AmlBase = @"C:\libs\Base.aml" };
            var doc = PtNetToCaex.Convert(Net());

            Assert.Equal(@"C:\libs\Base.aml", Path(doc.CAEXFile, AmlBase.Alias));
        }
        finally { LibraryLocations.Current = before; }
    }

    [Fact]
    public void ApplyTo_sets_the_addresses_in_an_open_document_and_counts_what_changed()
    {
        var doc = PtNetToCaex.Convert(Net());
        var caex = doc.CAEXFile;
        var locations = LibraryLocations.Default with { AmlBase = "https://example.org/base.aml" };

        Assert.Equal(1, locations.ApplyTo(caex));
        Assert.Equal("https://example.org/base.aml", Path(caex, AmlBase.Alias));
        Assert.Equal(0, locations.ApplyTo(caex));
    }

    [Fact]
    public void ApplyTo_leaves_references_of_other_libraries_alone()
    {
        var doc = PtNetToCaex.Convert(Net());
        var other = doc.CAEXFile.ExternalReference.Append();
        other.Alias = "Mine";
        other.Path = "mine.aml";

        LibraryLocations.Default.ApplyTo(doc.CAEXFile);

        Assert.Equal("mine.aml", Path(doc.CAEXFile, "Mine"));
    }

    [Fact]
    public void An_empty_address_means_the_default()
    {
        var locations = new LibraryLocations("", " ", null!).Resolved();

        Assert.Equal(LibraryLocations.Default, locations);
    }
}
