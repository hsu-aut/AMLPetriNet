using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Aml.Editor.Plugin.PetriNet.Bridge;
using Aml.Editor.Plugin.PetriNet.Diagnostics;
using Aml.Engine.CAEX;
using PtMapper.Conversion;

namespace Aml.Editor.Plugin.PetriNet;

/// <summary>
/// The addresses of the three libraries a document written by this plugin points at, and the ids without
/// braces. Built in code: a small window with three boxes and four buttons does not need a view of its own.
/// Drath asked for settings for the paths (2026-12-07).
/// </summary>
internal sealed class LibrariesDialog : Window
{
    private readonly PluginSettings _settings;
    private readonly CAEXDocument? _document;
    private readonly Action? _idsRenamed;
    private readonly TextBox _amlBase = Box();
    private readonly TextBox _objectReferences = Box();
    private readonly TextBox _diagramInterchange = Box();
    private readonly TextBlock _note = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };

    public LibrariesDialog(PluginSettings settings, CAEXDocument? document, Window? owner, Action? idsRenamed = null)
    {
        _settings = settings;
        _idsRenamed = idsRenamed;
        _document = document;
        Title = "Libraries and IDs";
        Owner = owner;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Width = 720;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;

        var panel = new StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new TextBlock
        {
            Text = "A document written by this plugin points at these libraries by the address below. An empty box means the default.",
            TextWrapping = TextWrapping.Wrap,
        });
        AutomationProperties.SetAutomationId(_amlBase, "AmlBaseBox");
        AutomationProperties.SetAutomationId(_objectReferences, "ObjectReferencesBox");
        AutomationProperties.SetAutomationId(_diagramInterchange, "DiagramInterchangeBox");
        AutomationProperties.SetAutomationId(_note, "ResultText");
        AddRow(panel, "AutomationML base libraries", _amlBase);
        AddRow(panel, "ObjectReferences (refObj)", _objectReferences);
        AddRow(panel, "Diagram interchange (OMG DD)", _diagramInterchange);
        Fill(_settings.LibraryLocations);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        buttons.Children.Add(Button("Save", Save, id: "SaveLibrariesButton"));
        buttons.Children.Add(Button("Defaults", () => Fill(LibraryLocations.Default), id: "DefaultsButton"));
        buttons.Children.Add(Button("Set in this document", SetInDocument, _document != null, "ApplyLocationsButton"));
        buttons.Children.Add(Button("Remove braces from ids", RemoveBraces, _document != null, "RemoveBracesButton"));
        buttons.Children.Add(Button("Close", Close, id: "CloseLibrariesButton"));
        panel.Children.Add(buttons);
        panel.Children.Add(_note);
        Content = panel;
        ShowCount();
    }

    private static TextBox Box() => new() { Margin = new Thickness(0, 2, 0, 0) };

    private static void AddRow(StackPanel panel, string label, TextBox box)
    {
        panel.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 0) });
        panel.Children.Add(box);
    }

    private static Button Button(string text, Action click, bool enabled = true, string? id = null)
    {
        var button = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Padding = new Thickness(10, 3, 10, 3), IsEnabled = enabled };
        if (id != null) AutomationProperties.SetAutomationId(button, id);
        button.Click += (_, _) => click();
        return button;
    }

    private void Fill(LibraryLocations locations)
    {
        _amlBase.Text = locations.AmlBase;
        _objectReferences.Text = locations.ObjectReferences;
        _diagramInterchange.Text = locations.DiagramInterchange;
    }

    private LibraryLocations Entered() => new LibraryLocations(_amlBase.Text, _objectReferences.Text, _diagramInterchange.Text).Resolved();

    private void ShowCount()
    {
        _note.Text = _document == null
            ? "No document is open."
            : $"{CaexIds.CountRemovable(_document)} id(s) of the open document are in braces. They stay as they are until you remove the braces.";
    }

    private void Save()
    {
        var entered = Entered();
        // What equals the default is stored as nothing, so a later change of the default reaches everyone who never chose.
        string? Store(string value, string standard) => value == standard ? null : value;
        _settings.LibraryAmlBase = Store(entered.AmlBase, LibraryLocations.Default.AmlBase);
        _settings.LibraryObjectReferences = Store(entered.ObjectReferences, LibraryLocations.Default.ObjectReferences);
        _settings.LibraryDiagramInterchange = Store(entered.DiagramInterchange, LibraryLocations.Default.DiagramInterchange);
        _settings.Save();
        LibraryLocations.Current = entered;
        _note.Text = "Saved. Documents written from now on use these addresses.";
    }

    private void SetInDocument()
    {
        if (_document == null) return;
        Save();
        var changed = 0;
        EditorUndo.Transaction(_document, "Set library addresses", () => changed = Entered().ApplyTo(_document.CAEXFile));
        _note.Text = changed == 0 ? "The open document already has these addresses." : $"{changed} reference(s) of the open document set. Save the document in the editor to keep them.";
    }

    private void RemoveBraces()
    {
        if (_document == null) return;
        var count = CaexIds.CountRemovable(_document);
        if (count == 0) { _note.Text = "No id of the open document is in braces."; return; }
        if (MessageBox.Show(this, $"Rename {count} id(s) to the form without braces, and what points at them? One step of the editor's undo.",
                "Remove braces", MessageBoxButton.OKCancel, MessageBoxImage.Question) != MessageBoxResult.OK) return;

        BraceRemoval result = null!;
        EditorUndo.Transaction(_document, "Remove braces from ids", () => result = CaexIds.RemoveBraces(_document));
        if (result.Renamed > 0) _idsRenamed?.Invoke();
        _note.Text = $"{result.Renamed} id(s) renamed."
            + (result.Kept.Count > 0 ? $" {result.Kept.Count} stayed, because the form without braces is already in use: {string.Join(", ", result.Kept.Take(3))}." : "")
            + " Save the document in the editor to keep it.";
    }
}
