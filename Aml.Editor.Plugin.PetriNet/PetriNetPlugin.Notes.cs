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
            // Also with unsaved edits: an element is found by its id, and one drawn since is not in the document yet.
            var line = _document != null && !string.IsNullOrEmpty(_canvasSelection) && CurrentNetElement() is { } netIE
                ? ElementNotes.Describe(netIE, _canvasSelection)
                : null;
            if (line == null) { HideNotes(); return; }
            NotesText.Text = line;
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
