using Aml.Engine.CAEX;

namespace PtMapper.Conversion;

/// <summary>
/// Where a document says the libraries it points at can be found: the AutomationML base libraries, Rainer Drath's
/// ObjectReferences and the diagram interchange library. A full address, because an editor that follows
/// a reference needs one (Drath, 2026-12-07); a file name only works next to the library file.
/// What is written into a new document is <see cref="Current"/>; the plugin sets it from its settings.
/// </summary>
/// <remarks>
/// The first two addresses are public shares of the AutomationML e.V. server. The access token in them is
/// part of the address and is written into every document that points at the library.
/// </remarks>
public sealed record LibraryLocations(string AmlBase, string ObjectReferences, string DiagramInterchange)
{
    public static LibraryLocations Default { get; } = new(
        "https://9t4kqL7NX8JsW6o@automationml.ovgu.de/public.php/webdav/AutomationML_Base_Libraries_AMLEd2_2.11.0.aml",
        "https://9t4kqL7NX8JsW6o@automationml.ovgu.de/public.php/webdav/AutomationML_ObjectReferences_AttributeTypeLib_AMLEd2_1.1.1-beta.aml",
        "https://aml.fpbjs.net/OMG_DD_AttributeTypeLib_v0.1.aml");

    private static LibraryLocations _current = Default;

    /// <summary>What new references are written with. Set once at start, from the settings.</summary>
    public static LibraryLocations Current
    {
        get => Volatile.Read(ref _current);
        set => Volatile.Write(ref _current, (value ?? Default).Resolved());
    }

    /// <summary>The same with every empty address replaced by its default.</summary>
    public LibraryLocations Resolved() => new(
        string.IsNullOrWhiteSpace(AmlBase) ? Default.AmlBase : AmlBase.Trim(),
        string.IsNullOrWhiteSpace(ObjectReferences) ? Default.ObjectReferences : ObjectReferences.Trim(),
        string.IsNullOrWhiteSpace(DiagramInterchange) ? Default.DiagramInterchange : DiagramInterchange.Trim());

    /// <summary>The address for the library an alias stands for, or null for a library that is not one of the three.</summary>
    public string? PathFor(string alias) =>
        alias == AmlBase_Alias ? Resolved().AmlBase
        : alias == ObjectReferencesLibrary.Alias ? Resolved().ObjectReferences
        : alias == DiagramInterchangeLibrary.Alias ? Resolved().DiagramInterchange
        : null;

    private const string AmlBase_Alias = PtMapper.Conversion.AmlBase.Alias;

    /// <summary>Sets the address of every reference of the document that points at one of the three libraries. Returns how many it changed.</summary>
    public int ApplyTo(CAEXFileType caex)
    {
        ArgumentNullException.ThrowIfNull(caex);
        var changed = 0;
        foreach (var reference in caex.ExternalReference)
        {
            var path = reference.Alias is { } alias ? PathFor(alias) : null;
            if (path == null || reference.Path == path) continue;
            reference.Path = path;
            changed++;
        }
        return changed;
    }
}
