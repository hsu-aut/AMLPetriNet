# Following the plant

## What it is for

A Petri net says in which order a plant may do its steps: a pallet is loaded before it is
drilled, and drilled before it leaves. Following the plant holds the real plant against that
model while it runs. Each step the plant reports fires its transition in the net; a step the net
does not allow at that moment is a deviation, and the net says which place lacked tokens. That
shows two things: where the plant leaves its intended sequence (a part counted out that was
never drilled, a sensor that skipped a step), and where the model is wrong about the plant.
It is close to conformance checking by token replay, done live on the net in the document
instead of on a log afterwards, with one difference: by default a refused step is not forced. The net
stays where it was, so after a skipped step the later steps that depend on it are refused too
(see Force Deviating Steps below).
A transition that follows no signal fires by itself when it is enabled and nothing else could
take its tokens (each of its input places feeds it alone); where the net has a choice, the plant
decides and nothing fires. A transition without input places and one that gives back all it
takes never fire by themselves, nor does one whose name fits two values (it needs a binding).
These steps are listed as "fired without a signal", before or after the signal that made them
possible. They settle before each signal, after each repetition of a counter and after it, so a
silent step at the very start waits for the first signal. A row of more than 100 steps in a
row stops there, and the list says it may be a cycle.

## Force Deviating Steps

By default a refused step leaves the net where it was, so every later step that depends on it is
refused too, and one skipped step looks like many deviations. With **Net ▾ › Force Deviating
Steps** checked, a refused step is fired all the same: it takes the tokens that are there and
adds those it makes, the tokens it lacked are counted as missing, and the list says
`forced, 1 token missing`. The net then goes on where the plant went. The status line adds the
sum of the missing tokens. This is conformance checking by token replay; the missing tokens
tell how far the plant went from the net. A forced run no longer shows what the model allows,
so a forced step clears the run's history: the steps before it can no longer be stepped back
either. Stop Following and start again to begin at the initial marking.

## Follow Marking

Follow Plant replays steps: a signal fires a transition. Where the plant publishes its own marking (a soft PLC
that executes the same net and writes the tokens of each place as OPC UA values), the replay can drift, since a
value is sampled about once a second and fused places (the same place in several nets) do not take part in it.
**Follow Marking** takes the published marking as the truth: the place shows exactly the number its value holds.

A place follows a value by a link, as a transition follows a signal:

- the place carries an ExternalInterface named exactly `FollowMarking`, of the class `SignalInterface`;
- an InternalLink (anywhere in the document) joins it to a `SignalInterface` of an element outside the nets that has
  a `Value` attribute (`xs:unsignedInt`): the number of tokens now.

Each place has its own link. Places of different nets that are one place (a fusion) each link to the same element;
the plugin does not merge anything by a `Fusion` attribute. A place without a link keeps its marking and the list
says so. Other places of the net keep the initial marking until their value says otherwise.

A value is read as a whole number from 0 to 1,000,000 without a sign or decimal point ("3", not "3.0" or "+3"); an OPC UA
node that delivers a float must be published as an integer. A step fired by hand on the canvas puts the plant's marking back
at once; a reset of the run on the canvas does not, the next change of a value does. A place linked to two values follows the
first and the list says so. Links of CAEX 2.15 ("ElementID:InterfaceName") are not read, the interface needs an ID.

Start it in the Net menu. The run starts at the initial marking and takes over the value of each bound place at
once; later changes of a value set that place. A value that is no whole number, 0 or more, is listed and the place
keeps its last marking. Following ends as it does for Follow Plant (see below), and the document is not changed.
Transitions are not fired by following the marking: the canvas shows the plant's tokens, and which transitions
are enabled follows from them.

Protocol: `setMarking {places: [{id, count}], session}` (host to page, the PNML ids of the places); the page
answers `markingSet {session, count, ids}` with the number of places set and the ids it does not know as places.

## Try it without a plant

[`examples/follow-plant/drilling-station.aml`](../examples/follow-plant/drilling-station.aml)
holds a drilling station: two pallets circulate, the station takes one at a time
(**Load**, **Drill**, **Unload**). The hierarchy `Plant` holds the station's three signals, each
a `Value` you can change by hand:

| Value | Kind | Fires | Bound |
|---|---|---|---|
| `PartPresent` | switch | Load | by a link |
| `Drill` | switch | Drill | by its name |
| `PartsProduced` | counter | Unload | by a link |

1. Open the document in the AutomationML Editor and show the net in AMLPetriNet.
2. **Net ▾ › Follow Plant**. The status line says `Following the plant: 0 steps, 0 deviations.`
   and names the three bindings (`Load ← PartPresent, Drill ← Drill, Unload ← PartsProduced`).
3. Select `Plant › DrillingStation › PartPresent` and open the **Attributes** pane. Its table
   view (the grid button in its toolbar) shows `Value` as a box; tick it. **Load** fires: a
   pallet moves to *Clamped*, *Station free* empties.
4. Tick `Drill` the same way. **Drill** fires.
5. Set `PartsProduced` from 0 to 1. **Unload** fires; the pallet is back in *Pallet waiting*
   and the station is free.
6. Set `PartsProduced` to 2. The station counted a part out that was never drilled: **Unload**
   is marked red for a moment, and the list under the canvas says
   `deviation: the net does not allow it, Drilled has 0 of 1`.
7. Untick `PartPresent` and tick it again. A switch fires once each time it turns true, so
   **Load** fires again.
8. **Net ▾ › Stop Following**. The list stays; its button **Save events…** writes it as CSV.

The values you changed are edits of the document; close it without saving to start again.
With a real plant, an OPC UA plugin such as AMLOpcUa writes these values instead of you.

## How it works

The net runs along the plant. **Net ▾ › Follow Plant** starts a run on the canvas at the
initial marking, also when a run was going; from then on, a signal of the document that "comes"
fires the transition bound to it. A click on a transition still fires it by hand, as in Simulate;
such firings are not in the list. Where the net does not allow that step, the plant did something the model does not
expect: the transition is marked red for a moment, and the list under the canvas says which
input place lacked tokens. The status line counts steps and deviations; **Save events…** writes
the list as CSV. The document is not changed by following, as it is not by Simulate.

The values come from the document. An OPC UA plugin such as
[AMLOpcUa](https://github.com/hsu-aut/AMLOpcUa) keeps values bound to OPC UA nodes live in the
document while its live values run; a value typed in the editor's attribute panel counts the same.
A value here is the `Value` attribute of an element (the form of an OPC UA NodeId binding with
AMLOpcUa); values AMLOpcUa keeps in other attributes (BPR DataVariables, `aml-opcua-variable`) are
not followed.
The two plugins share no code and no channel, only the document the editor hands both.

## Which signal fires which transition

**By a link.** **Net ▾ › Bind Signal…** on a transition selected on the canvas lists the elements
of the document that have a `Value` attribute (outside the Petri nets; those bound to an OPC UA
node first) and writes the binding, one step of the editor's undo:

- a `SignalInterface` named `FollowSignal` on the transition and on the value's element (the class
  `AutomationMLInterfaceClassLib/AutomationMLBaseInterface/Communication/SignalInterface`, through
  the alias of the base libraries when the document references them);
- an `InternalLink` between the two, kept in the net's element.

The mapper resolves only links of arc interfaces, so it passes this one by, and **Update** keeps it.
A link between SignalInterfaces that others made counts as a binding as well. **Bind Signal** and
**Remove Signal Binding** remove only what Bind Signal wrote: the `FollowSignal` interfaces and their
links; interfaces and links of others stay. The AML 3D Viewer links joints to values the same way
(its `docs/live-values.md`).

**By its name.** A transition without a link follows the one element with a `Value` of the
transition's name outside the nets. Two or more of that name: none, and the list says so.

## When a signal comes

- **A switch** (`true`/`false`): when it turns true.
- **A counter** (a whole number, such as `PartsProduced`): once per step up; a counter that
  jumps fires at most 50 steps at once, and the list says so.
- The value held when following starts only sets where it starts. A counter that falls (reset)
  counts on from there. A value removed or emptied starts it anew.
- Values arrive as the OPC UA plugin writes them, the newest per value (AMLOpcUa: about once a
  second). A switch that goes on and off again within that time can be missed; a counter cannot,
  so counters are the reliable signals.
- Other values (numbers with a fraction, text) fire nothing; the list says so once per value.

## When following ends

When the user stops it, when the run ends (the net is edited, Simulate is stopped), when another
net is shown, when the document is closed, or when the page of the canvas starts anew (a reload).
Bindings made while following count when it is started again. The list keeps the newest 5,000
rows; the counts in the status line count all.

## Protocol (`web/src/bridge.js`, `Bridge/BridgeMessage.cs`)

| Direction | Message | Meaning |
|---|---|---|
| host to page | `plantEvent {transition, count, signal, session, silent, force}` | `silent` lists the transitions that follow no signal; `force` is the menu item Force Deviating Steps. The signal bound to the transition (PNML id) came `count` times (1 to 50) |
| page to host | `followed {transition, signal, session, fired, refused, reason, notRunning, settledBefore, settled, settledCapped, missing}` | how often the run fired it, how often the net refused it, and why (input places that lacked tokens); `notRunning` when there was no run; `missing`, with `force`, the tokens the forced steps lacked; `settledBefore` and `settled` are the silent steps fired before and after (`[{id, name, count}]`), `settledCapped` when a row of them hit the limit |
| host to page | `simulate {active: true, restart: true}` | a run starts anew at the initial marking, also when one is going |

A late answer of an earlier session (by `session`) is not counted.
