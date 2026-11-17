# Plugin 0.2.0

The plugin before this was 0.1.19. This version adds the first thing that writes
into the AML document on request, twelve classic nets to start from, and reports
for CI. An analysis, a run and the state space still never write by themselves.

## What is new since 0.1.19

- **Write Analysis Result** in the Net menu analyses the net and writes what it
  found into the document, as the attribute `AnalysisResult` of the net: the class,
  bounded (with the bound), live, deadlock free, sound for a workflow net, the
  number of markings, whether the search was complete and with which limits. It is
  one step of the editor's undo. A hash of the net is stored with the result, so
  the plugin and `ptmap` can tell when the net has changed since: the findings list
  then says the result is out of date, and an Update that changes the net removes
  it. The result is an instance attribute, so the ISO_PT library and every
  document that uses it stay as they were.
- **New Net from Example** adds one of twelve classic nets as a new instance
  hierarchy: mutual exclusion, producer and consumer (with and without a limit),
  dining philosophers (with a deadlock and without), readers and writers, traffic
  lights, a machine that breaks down, a machine that is lost or that fills a bin,
  and a sound and an unsound workflow net. Each has a drawn layout, a short text
  and a recorded answer of Analyse. The web application has the same nets in its
  menu and on its start card.
- **Export LaTeX** in the Net menu writes the net as a TikZ picture with the `petri` library, laid out as on the canvas, for a paper. The web application has Download TeX.
- **Links and pictures** (web application): Copy link gives a link that opens the net without a server; Download PNG and SVG write pictures that carry the net inside, and opening such a picture (or pasting the link) gives the net back.
- **State Space and Properties** in the Net menu open those panels of the canvas.
- **Take a marking.** A run's marking can become the initial marking of the net,
  in one undoable step.
- **Search further.** When a search stopped at its limit, one click repeats it with
  ten times the limits, and Stop brings back the earlier answer.
- **Why.** For "not live" and "not sound" the list can load the firings into the
  marking where the net is lost, to be stepped through.
- **`ptmap analyze --write out.aml`** stores the same result in a document from the
  command line; `--format sarif` and `--format junit` write reports for GitHub
  code scanning and for CI dashboards, and `--output` writes any report to a file
  without a byte order mark. **`ptmap explore`** writes the state space of a net as
  DOT or CSV.
- The analysis states verdicts as data (bounded, bound, live, deadlock free,
  sound), and a workflow net drawn at its start is no longer called live.

The modeler package PetriNet.js, which this plugin carries, also has a `petrinetjs` command (analyze, explore, tex) for PNML files without .NET, and a library of twelve example nets.

## Fixes

- A search that failed or was ended from outside no longer loses the earlier
  answer. An edit during a further search drops everything, as any edit does.
- A question in the state space view while a further search runs joins that
  search instead of ending it.

## Requirements

AutomationML Editor 6.4 or later and the WebView2 runtime. The steps to install
the package are in the [README](../README.md#install-the-plugin). The plugin is
switched on in the Plugins menu of the editor.

## Limits

Place/transition nets as in ISO/IEC 15909-1 only. `Write Analysis Result` was not
tried in a running editor before this release: the undo step and the interplay
with Ctrl+Z on the canvas are the first things to check.
