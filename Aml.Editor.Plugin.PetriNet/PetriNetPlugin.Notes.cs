using System.Windows;
using Aml.Editor.Plugin.PetriNet.Diagnostics;
using Aml.Engine.CAEX;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet;

public partial class PetriNetPlugin
{
    /// <summary>
    /// The strip under the canvas shows Condition and Actions of the element selected there. It is a strip of the
    /// host and not a drawing in the page, because a WPF element cannot be laid over the WebView2.
    /// </summary>
    private void RefreshNotes()
    {
        try
        {
            if (_document == null || _pendingPnml != null || string.IsNullOrEmpty(_canvasSelection) || CurrentNetElement() is not { } netIE
                || CaexToPtNet.FindElement(netIE, _canvasSelection) is not { } element)
            {
                HideNotes();
                return;
            }
            var notes = ElementNotes.Of(element);
            if (notes.Count == 0) { HideNotes(); return; }
            NotesText.Text = ElementNotes.Line(element.Name ?? _canvasSelection, notes);
            NotesBar.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            HideNotes();
            PluginLog.Debug("Showing Condition and Actions failed: " + ex.Message);
        }
    }

    private void HideNotes()
    {
        NotesText.Text = "";
        NotesBar.Visibility = Visibility.Collapsed;
    }
}
