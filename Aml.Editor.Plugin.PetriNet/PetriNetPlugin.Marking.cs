// Following the marking: the net on the canvas shows the marking the plant publishes. A place carries
// a FollowMarking interface linked to a value of the document (kept live by an OPC UA plugin) whose number
// is the tokens it holds; a change of the value sets the place. Where Follow Plant replays the steps from
// signals, this takes the plant's own marking as the truth, so fused places across nets and steps lost
// between two samples are no problem. The document is not changed. Rules: docs/follow-plant.md.

using System.Windows.Threading;
using Aml.Editor.Plugin.PetriNet.Diagnostics;
using Aml.Editor.Plugin.PetriNet.Follow;

namespace Aml.Editor.Plugin.PetriNet;

public partial class PetriNetPlugin
{
    private MarkingFollower? _marker;

    /// <summary>The status line of whatever is followed: the plant or the marking.</summary>
    private string? FollowStatus => _marker?.Status ?? _follower?.Status;

    private void ExecuteFollowMarking()
    {
        try
        {
            FollowMarkingNow();
        }
        catch (Exception ex)
        {
            PluginLog.Error("Follow Marking failed", ex);
            SetStatus("Follow Marking failed: " + ex.Message);
        }
    }

    private void FollowMarkingNow()
    {
        if (_following)
        {
            StopFollowing("Stopped following the plant.", endRun: true);
            return;
        }
        if (_pendingPnml != null)
        {
            SetStatus("Write the diagram back with Update first: following reads which place follows which value from the document.");
            return;
        }
        if (_document == null || CurrentNetElement() is not { } netIE || _bridge == null) return;

        var marker = new MarkingFollower(() => DateTime.Now);
        marker.Added += OnPlantRow;
        _plantRows.Clear();
        var now = marker.Start(netIE);
        foreach (var problem in marker.Bindings.Problems) PluginLog.Warn(problem);
        if (marker.Bindings.Bindings.Count == 0)
        {
            SetStatus("No place of this net follows a value. A place needs a SignalInterface named FollowMarking, linked to an element with a Value attribute."
                + (marker.Bindings.Problems.Count > 0 ? " " + marker.Bindings.Problems[0] : ""));
            return;
        }
        // Starts at the initial marking, then takes the plant's marking over every place that has a value.
        if (!_bridge.RestartSimulation())
        {
            SetStatus("The modeler is not ready yet.");
            return;
        }

        _marker = marker;
        _following = true;
        _followWatch = new ValueWatch(_document, OnFollowValues, a => Dispatcher.BeginInvoke(DispatcherPriority.Background, a));
        SetPlantPanel(true);
        UpdateFollowing();
        // The run starts on the page first; this message is posted after the restart and the page answers them in order.
        if (now.Count > 0) _bridge.SendMarking(now, marker.Session);
        PluginLog.Info($"Following the marking of {marker.Bindings.Bindings.Count} place(s): "
            + string.Join(", ", marker.Bindings.Bindings.Select(b => $"{b.PlaceName} <- {b.Value.Name}")) + ".");
        SetStatus(marker.Status + $" {now.Count} of them hold a value now.");
        Modeler.Focus();
    }

    private void OnMarkingSet(int session, IReadOnlyList<string> unknown)
    {
        try
        {
            if (!_following || _marker == null) return;
            _marker.Took(session, unknown);
            SetStatus(_marker.Status);
        }
        catch (Exception ex)
        {
            PluginLog.Error("Following the marking: an answer of the modeler failed", ex);
        }
    }
}
