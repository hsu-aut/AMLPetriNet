# Following the plant

The net runs along the plant. **Net ▾ › Follow Plant** starts a run on the canvas at the
initial marking; from then on, a signal of the document that "comes" fires the transition bound
to it. Where the net does not allow that step, the plant did something the model does not
expect: the transition is marked red for a moment, and the list under the canvas says which
input place lacked tokens. The status line counts steps and deviations; **Save events…** writes
the list as CSV. The document is not changed by following, as it is not by Simulate.

The values come from the document. An OPC UA plugin such as
[AMLOpcUa](https://github.com/hsu-aut/AMLOpcUa) keeps values bound to OPC UA nodes live in the
document while its live values run; a value typed in the editor's attribute panel counts the same.
The two plugins share no code and no channel, only the document the editor hands both.

## Which signal fires which transition

**By a link.** **Net ▾ › Bind Signal…** on a transition selected on the canvas lists the elements
of the document that have a `Value` attribute (outside the Petri nets; those bound to an OPC UA
node first) and writes the binding, one step of the editor's undo:

- a `SignalInterface`
  (`AutomationMLInterfaceClassLib/AutomationMLBaseInterface/Communication/SignalInterface`) on the
  transition and on the value's element;
- an `InternalLink` between the two, kept in the net's element.

The mapper resolves only links of arc interfaces, so it passes this one by, and **Update** keeps it.
**Remove Signal Binding** takes link and interfaces away again (the value's interface only when
nothing else is linked to it). The AML 3D Viewer links joints to values the same way
(its `docs/live-values.md`).

**By its name.** A transition without a link follows the one element with a `Value` of the
transition's name outside the nets. Two or more of that name: none, and the list says so.

## When a signal comes

- **A switch** (`true`/`false`): when it turns true.
- **A counter** (a whole number, such as `PartsProduced`): once per step up; a counter that
  jumps fires at most 50 steps at once, and the list says so.
- The value held when following starts only sets where it starts. A counter that falls (reset)
  counts on from there. A value removed starts it anew.
- Other values (numbers with a fraction, text) fire nothing; the list says so once per value.

## When following ends

When the user stops it, when the run ends (the net is edited, Simulate is stopped), when another
net is shown, or when the document is closed. Bindings made while following count when it is
started again.

## Protocol (`web/src/bridge.js`, `Bridge/BridgeMessage.cs`)

| Direction | Message | Meaning |
|---|---|---|
| host to page | `plantEvent {transition, count, signal}` | the signal bound to the transition (PNML id) came `count` times (1 to 50) |
| page to host | `followed {transition, signal, fired, refused, reason}` | how often the run fired it, how often the net refused it, and why (input places that lacked tokens) |

Following starts and ends the run with the existing `simulate` message.
