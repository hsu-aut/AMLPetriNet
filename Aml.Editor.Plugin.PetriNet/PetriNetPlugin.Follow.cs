// Following the plant (2026-11-28, idea 21 of the AMLOpcUa programme): the net runs along the
// plant. Values of the document change (an OPC UA plugin such as AMLOpcUa keeps them live, or
// the user types them); a value bound to a transition that "comes" (a switch turning true, a
// counter stepping up) fires the transition in the run on the canvas, or, where the net does not
// allow it, is a deviation: marked red on the canvas and listed under it. The document is not
// changed by following, as it is not by Simulate. Binding a transition to a value writes a link
// into the document, one undo step. The rules: docs/follow-plant.md.

using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Editor.Plugin.PetriNet.Diagnostics;
using Aml.Editor.Plugin.PetriNet.Follow;
using Aml.Engine.CAEX;
using Aml.Engine.CAEX.Extensions;
using Aml.Editor.Plugin.WPFBase;
using Aml.Editor.Plugin.Contracts;
using Microsoft.Win32;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet;

public partial class PetriNetPlugin
{
    private bool _following;
    private ValueWatch? _followWatch;
    private PlantFollower? _follower;
    private readonly ObservableCollection<PlantEventRow> _plantRows = new();

    /// <summary>The element last selected on the canvas (PNML id), for Bind Signal.</summary>
    private string? _canvasSelection;

    /// <summary>
    /// The transition selected on the canvas, worked out once per selection (or document, net, binding
    /// change): the menu asks on every requery of the editor, and working it out reads the whole net.
    /// </summary>
    private (InternalElementType Net, InternalElementType Element, string Name)? _selectedTransition;
    private bool _selectedHasOwnBinding;

    /// <summary>For tests: whether the net follows the plant now.</summary>
    internal bool Following => _following;

    private void WireFollowing()
    {
        FollowPlantItem.Command = new RelayCommand<object>(_ => ExecuteFollowPlant(), _ => MenuItems().CanSimulate);
        FollowMarkingItem.Command = new RelayCommand<object>(_ => ExecuteFollowMarking(), _ => MenuItems().CanSimulate);
        BindSignalItem.Command = new RelayCommand<object>(_ => ExecuteBindSignal(), _ => _selectedTransition != null);
        UnbindSignalItem.Command = new RelayCommand<object>(_ => ExecuteUnbindSignal(), _ => _selectedTransition != null && _selectedHasOwnBinding);
        PlantGrid.ItemsSource = _plantRows;
    }

    /// <summary>Works out the selected transition anew; after a click on the canvas, a document or net change, a binding written.</summary>
    private void RefreshSelectedTransition()
    {
        try
        {
            _selectedTransition = SelectedTransition();
            _selectedHasOwnBinding = _selectedTransition is { } t && SignalBindings.HasOwnBinding(t.Element);
        }
        catch (Exception ex)
        {
            _selectedTransition = null;
            _selectedHasOwnBinding = false;
            PluginLog.Debug("Working out the selected transition failed: " + ex.Message);
        }
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private void ExecuteFollowPlant()
    {
        if (_following)
        {
            StopFollowing("Stopped following the plant.", endRun: true);
            return;
        }
        if (_pendingPnml != null)
        {
            SetStatus("Write the diagram back with Update first: following reads which transition follows which signal from the document.");
            return;
        }
        if (_document == null || CurrentNetElement() is not { } netIE || _bridge == null) return;

        var follower = _follower ?? new PlantFollower(() => DateTime.Now);
        if (_follower == null) follower.Added += OnPlantRow;
        _plantRows.Clear();
        var bindings = follower.Start(netIE);
        foreach (var problem in bindings.Problems) PluginLog.Warn(problem);
        if (bindings.Bindings.Count == 0)
        {
            SetStatus("No transition of this net follows a signal. Select one and use Bind Signal, or give a value of the document the transition's name."
                + (bindings.Problems.Count > 0 ? " " + bindings.Problems[0] : ""));
            return;
        }
        // Always anew at the initial marking, also when a run is going: following the plant starts there.
        if (!_bridge.RestartSimulation())
        {
            SetStatus("The modeler is not ready yet.");
            return;
        }

        _follower = follower;
        _marker = null;
        _following = true;
        _followWatch = new ValueWatch(_document, OnFollowValues, a => Dispatcher.BeginInvoke(DispatcherPriority.Background, a));
        SetPlantPanel(true);
        UpdateFollowing();
        PluginLog.Info($"Following the plant with {bindings.Bindings.Count} transition(s): "
            + string.Join(", ", bindings.Bindings.Select(b => $"{b.TransitionName} <- {b.Value.Name} ({b.How})")) + ".");
        SetStatus(follower.Status + " " + string.Join(", ", bindings.Bindings.Select(b => $"{b.TransitionName} ← {b.Value.Name}")));
        Modeler.Focus();
    }

    /// <summary>Ends following; <paramref name="endRun"/> also ends the run (the user stopped it), else the run ended by itself.</summary>
    private void StopFollowing(string? status, bool endRun)
    {
        if (!_following) return;
        _following = false;
        _followWatch?.Dispose();
        _followWatch = null;
        // Ended quietly: the status line says that following ended, not that a simulation did.
        if (endRun && _simulating && _bridge?.SetSimulation(false) == true) _silentStops++;
        if (endRun) SetSimulating(false);
        UpdateFollowing();
        if (_marker != null)
        {
            PluginLog.Info($"Stopped following the marking: {_marker.Changes} change(s).");
            if (status != null) SetStatus(status.Replace("the plant", "the marking") + " " + _marker.Status.Replace("Following the marking: ", "It took "));
            return;
        }
        if (_follower != null) PluginLog.Info($"Stopped following the plant: {_follower.Steps} step(s), {_follower.Deviations} deviation(s).");
        if (status != null) SetStatus(status + (_follower != null ? " " + _follower.Status.Replace("Following the plant: ", "It took ") : ""));
    }

    private void OnFollowValues(IReadOnlyList<ValueChange> changes)
    {
        // On the editor's dispatcher: nothing may escape into the editor.
        try
        {
            if (_following && _marker != null && _bridge != null)
            {
                var places = _marker.Take(changes);
                if (places.Count > 0 && !_bridge.SendMarking(places, _marker.Session)) PluginLog.Warn("A marking could not be sent: the modeler is not ready.");
                return;
            }
            if (!_following || _follower == null || _bridge == null) return;
            foreach (var signal in _follower.Take(changes))
                if (!_bridge.SendPlantEvent(signal.Transition, signal.Count, signal.Signal, _follower.Session, _follower.Silent, ForceStepsItem.IsChecked))
                    PluginLog.Warn($"A signal for {signal.Transition} could not be sent: the modeler is not ready.");
        }
        catch (Exception ex)
        {
            PluginLog.Error("Following the plant: a value change failed", ex);
        }
    }

    private void OnFollowed(PlantFollowed followed)
    {
        try
        {
            if (!_following || _follower == null || _marker != null) return;
            _follower.Took(followed);
            if (followed.Refused > 0 && !followed.NotRunning) PluginLog.Warn($"Deviation: {followed.Transition} ({followed.Signal}) {followed.Reason}.");
            SetStatus(_follower.Status);
        }
        catch (Exception ex)
        {
            PluginLog.Error("Following the plant: an answer of the modeler failed", ex);
        }
    }

    /// <summary>A row of the list, shown under the canvas; the view keeps as many as the list does.</summary>
    private void OnPlantRow(PlantEventRow row)
    {
        _plantRows.Add(row);
        while (_plantRows.Count > PlantFollower.MaxRows) _plantRows.RemoveAt(0);
        if (FollowStatus is { } status) PlantSummary.Text = status;
        // Only while the list is shown: on a hidden tab, ScrollIntoView asks the editor's dock to bring the plugin
        // to the front, so every plant step took the view away from the plugin the user was looking at.
        if (PlantGrid.IsVisible) PlantGrid.ScrollIntoView(row);
    }

    private void UpdateFollowing()
    {
        FollowPlantItem.Header = _following ? "Stop Following" : "Follow Plant";
        FollowPlantItem.IsChecked = _following && _marker == null;
        FollowMarkingItem.Header = _following ? "Stop Following" : "Follow Marking";
        FollowMarkingItem.IsChecked = _following && _marker != null;
        if (FollowStatus is { } status) PlantSummary.Text = _following ? status : status.Replace("Following the", "Followed the");
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }

    private void SetPlantPanel(bool visible)
    {
        PlantPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        PlantSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        // A share of the height, not pixels: in a small pane a fixed height left the canvas no room (editor run 2026-11-28).
        PlantRow.Height = visible ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    private void ClosePlantButton_Click(object sender, RoutedEventArgs e) => SetPlantPanel(false);

    private void SavePlantEventsButton_Click(object sender, RoutedEventArgs e)
    {
        var csv = _marker != null ? _marker.Csv() : _follower?.Csv();
        if (csv == null) return;
        var dialog = new SaveFileDialog
        {
            Filter = "CSV (*.csv)|*.csv|All files (*.*)|*.*",
            FileName = "plant-events.csv",
            Title = "Save the events of following the plant",
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            File.WriteAllText(dialog.FileName, csv, new System.Text.UTF8Encoding(true));
            SetStatus("Events saved: " + Path.GetFileName(dialog.FileName));
        }
        catch (Exception ex)
        {
            PluginLog.Error("Could not write the events", ex);
            SetStatus("Could not write the events: " + ex.Message);
        }
    }

    /// <summary>The net element shown on the canvas.</summary>
    private InternalElementType? CurrentNetElement()
    {
        var hierarchy = CurrentHierarchy();
        if (hierarchy == null) return null;
        var nets = CaexToPtNet.NetElements(hierarchy);
        return _selectedNetIndex >= 0 && _selectedNetIndex < nets.Count ? nets[_selectedNetIndex] : nets.FirstOrDefault();
    }

    /// <summary>The transition selected on the canvas, as an element of the document; null for anything else.</summary>
    private (InternalElementType Net, InternalElementType Element, string Name)? SelectedTransition()
    {
        if (_document == null || _pendingPnml != null || string.IsNullOrEmpty(_canvasSelection) || CurrentNetElement() is not { } netIE) return null;
        if (netIE.CAEXParent is not InstanceHierarchyType ih) return null;
        var index = CaexToPtNet.NetElements(ih).FindIndex(n => n.Node == netIE.Node);
        var nets = CaexToPtNet.Read(ih);
        if (index < 0 || index >= nets.Count) return null;
        var transition = nets[index].Transitions.FirstOrDefault(t => t.Id == _canvasSelection);
        if (transition == null || CaexToPtNet.FindElement(netIE, transition.Id) is not { } element) return null;
        return (netIE, element, transition.Name ?? element.Name);
    }

    private void ExecuteBindSignal()
    {
        if (_document == null || SelectedTransition() is not { } t) return;
        var candidates = SignalBindings.Candidates(_document);
        if (candidates.Count == 0)
        {
            SetStatus("The document holds no value to follow: an element with a Value attribute outside the nets, such as one an OPC UA plugin binds.");
            return;
        }
        var window = new BindSignalWindow(t.Name, candidates) { Owner = Window.GetWindow(this) };
        if (window.ShowDialog() != true || window.Chosen is not { } value) return;
        EditorUndo.Transaction(_document, $"Bind signal of {t.Name}", () => SignalBindings.Bind(t.Element, value));
        RefreshSelectedTransition();
        PluginLog.Info($"Transition '{t.Name}' follows '{value.Name}' now.");
        SetStatus($"'{t.Name}' follows the signal '{value.Name}'. Ctrl+Z in the editor takes it back."
            + (_following ? " Follow the plant again to take it in." : ""));
    }

    private void ExecuteUnbindSignal()
    {
        if (_document == null || SelectedTransition() is not { } t) return;
        var removed = false;
        EditorUndo.Transaction(_document, $"Remove signal binding of {t.Name}", () => removed = SignalBindings.Unbind(t.Element));
        RefreshSelectedTransition();
        SetStatus(removed ? $"The binding Bind Signal wrote on '{t.Name}' is removed. Ctrl+Z in the editor takes it back." : $"'{t.Name}' has no binding written by Bind Signal.");
    }
}

/// <summary>Which value a transition follows: the elements with a Value outside the nets, filterable by name.</summary>
public sealed class BindSignalWindow : Window
{
    private readonly ListBox _list = new() { MinHeight = 160, MaxHeight = 360 };
    private readonly IReadOnlyList<InternalElementType> _all;

    internal InternalElementType? Chosen => (_list.SelectedItem as ListBoxItem)?.Tag as InternalElementType;

    public BindSignalWindow(string transition, IReadOnlyList<InternalElementType> candidates)
    {
        _all = candidates;
        Title = "Bind Signal";
        Width = 520;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var filter = new TextBox { Margin = new Thickness(0, 6, 0, 6) };
        System.Windows.Automation.AutomationProperties.SetName(filter, "Filter");
        System.Windows.Automation.AutomationProperties.SetName(_list, "Values");
        var ok = new Button { Content = "OK", Width = 80, IsDefault = true, IsEnabled = false, Margin = new Thickness(0, 0, 6, 0) };
        var cancel = new Button { Content = "Cancel", Width = 80, IsCancel = true };
        _list.SelectionChanged += (_, _) => ok.IsEnabled = _list.SelectedItem != null;
        _list.MouseDoubleClick += (_, e) =>
        {
            if (ItemsControl.ContainerFromElement(_list, e.OriginalSource as DependencyObject) is ListBoxItem) DialogResult = true;
        };
        ok.Click += (_, _) => DialogResult = true;
        filter.TextChanged += (_, _) => Fill(filter.Text);
        Fill("");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 8, 0, 0) };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = $"Transition '{transition}' fires when this value comes: a switch turning true, or a counter stepping up. "
                 + "Values bound to an OPC UA node come first.",
            TextWrapping = TextWrapping.Wrap,
        });
        panel.Children.Add(filter);
        panel.Children.Add(_list);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => filter.Focus();
    }

    private void Fill(string filter)
    {
        _list.Items.Clear();
        foreach (var e in _all
                     .Where(e => filter.Length == 0 || e.Name?.Contains(filter, StringComparison.OrdinalIgnoreCase) == true)
                     .OrderBy(e => Bound(e) ? 0 : 1).ThenBy(e => e.Name ?? "", StringComparer.OrdinalIgnoreCase))
        {
            var value = e.Attribute["Value"]?.Value;
            var text = $"{e.Name}    {PathOf(e)}" + (value is { Length: > 0 } ? $"    = {value}" : "") + (Bound(e) ? "    (OPC UA)" : "");
            _list.Items.Add(new ListBoxItem { Content = text, Tag = e });
        }
    }

    private static bool Bound(InternalElementType e) => e.Attribute["NodeId"] != null;

    private static string PathOf(InternalElementType e)
    {
        var names = new List<string>();
        for (var node = e.Node; node != null && node.Name.LocalName is "InternalElement" or "InstanceHierarchy"; node = node.Parent)
            names.Insert(0, (string?)node.Attribute("Name") ?? "");
        return string.Join("/", names);
    }
}
