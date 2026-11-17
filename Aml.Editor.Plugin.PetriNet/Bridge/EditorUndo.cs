using Aml.Engine.CAEX;
using Aml.Engine.Services;
using Aml.Editor.Plugin.PetriNet.Diagnostics;

namespace Aml.Editor.Plugin.PetriNet.Bridge;

/// <summary>
/// Makes a change to the open document one step of the editor's undo, where the editor has an undo service.
/// Without one (a test, another host) the change simply runs.
/// </summary>
public static class EditorUndo
{
    public static void Transaction(CAEXDocument document, string name, Action change)
    {
        var undo = ServiceLocator.UndoRedoService;
        if (undo == null)
        {
            change();
            return;
        }

        undo.BeginTransaction(document, name, null);
        try
        {
            change();
        }
        finally
        {
            // Always ended: a transaction left open would swallow every later change into this one.
            try { undo.EndTransaction(document); }
            catch (Exception ex) { PluginLog.Warn("Ending the undo transaction failed: " + ex.Message); }
        }
    }
}
