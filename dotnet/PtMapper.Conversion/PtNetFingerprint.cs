using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PtMapper.Conversion.Models;

namespace PtMapper.Conversion;

/// <summary>
/// A hash of what decides how a net behaves, used to tell whether an analysis
/// result written into a document still describes the net next to it.
///
/// It covers the places with their initial markings, the transitions and the
/// arcs with their ends and weights. It leaves out names, layout, arc ids, the
/// net id and IsSilent, none of which changes behaviour, so moving or renaming
/// something keeps a result valid. It is not a hash of the PNML text, which
/// changes whenever a node moves.
/// </summary>
public static class PtNetFingerprint
{
    public const string Prefix = "sha256:";

    private const string Header = "PtNetFingerprint 1";

    public static string Of(PtNet net)
    {
        ArgumentNullException.ThrowIfNull(net);

        var lines = new List<string>();
        foreach (var place in net.Places)
            lines.Add($"P\t{place.Id}\t{place.InitialMarking.ToString(CultureInfo.InvariantCulture)}");
        foreach (var transition in net.Transitions)
            lines.Add($"T\t{transition.Id}");
        foreach (var arc in net.Arcs)
            lines.Add($"A\t{arc.SourceId}\t{arc.TargetId}\t{arc.Weight.ToString(CultureInfo.InvariantCulture)}");
        lines.Sort(StringComparer.Ordinal);

        var text = Header + "\n" + string.Join("\n", lines);
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(text));
        return Prefix + Convert.ToHexString(hash).ToLowerInvariant();
    }
}
