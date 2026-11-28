# Following the plant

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
| host to page | `plantEvent {transition, count, signal, session}` | the signal bound to the transition (PNML id) came `count` times (1 to 50) |
| page to host | `followed {transition, signal, session, fired, refused, reason, notRunning}` | how often the run fired it, how often the net refused it, and why (input places that lacked tokens); `notRunning` when there was no run |
| host to page | `simulate {active: true, restart: true}` | a run starts anew at the initial marking, also when one is going |

A late answer of an earlier session (by `session`) is not counted.
