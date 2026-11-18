# Plan: reduction rules before the search

Status: planned, not built. Written 2026-11-18 against PetriNet.js 0.9.0.

**Goal.** A net whose state space is too large for the search is made smaller first, by rules
that are known to keep boundedness and liveness, and the search runs on the smaller net. The
verdicts "bounded" and "live" then hold for the original net as well. Nothing is claimed that
the rules do not keep.

**Not in scope.** Reachability questions about a given marking, the bound itself (the number),
per-element findings, deadlock freedom beyond what "live" gives. Coloured or timed nets.

## 1. Why

Today the structure theorems (invariants, siphons and traps, net classes) decide many large
nets, and a complete search decides the small ones. In between sit nets that are neither of
those classes nor small: long sequential parts and duplicated places inflate the state space
without adding behaviour. A reduction removes exactly that.

Honest expectation: it helps nets with chains of steps and with copies (pipelines, workflow
nets, protocols). It does little for dining philosophers or readers and writers, which are
already small and have no series parts. The plan measures this on the twelve example nets
before anything is shown to a user.

## 2. The rules

Only ordinary nets take part: every arc weight is 1, and no place and transition are joined by
more than one arc (the net model adds such arcs up to a weight of 2, and ELP would then be wrong:
p with one token, t, arcs p to t twice and t to p). Anything else is left alone. Names follow Murata, "Petri nets:
properties, analysis and applications" (Proc. IEEE 1989), section on reduction; the exact
side conditions are written out here because the code must implement these and not a memory
of the paper.

| Rule | Condition | Replacement |
|---|---|---|
| FSP, fuse series places | transition t with preset {p1}, postset {p2}; p1 has postset {t}; p2 has preset {t} and at least one consumer; p1 and p2 differ | one place p with M0(p) = M0(p1) + M0(p2), preset of p1, postset of p2; t removed |
| FST, fuse series transitions | place p with preset {t1}, postset {t2}; t1 has postset {p} and at least one input; t2 has preset {p}; t1 and t2 differ; M0(p) = 0 | one transition t with preset of t1 and postset of t2; p removed |
| FPP, fuse parallel places | places p1, p2 with equal presets, equal postsets, M0(p1) = M0(p2) | p2 removed |
| FPT, fuse parallel transitions | transitions t1, t2 with equal presets and equal postsets | t2 removed |
| ELP, eliminate self-loop place | place p whose every arc is a loop (preset = postset), M0(p) >= 1 | p removed |

What each keeps (claim to be confirmed by the test in section 4, not taken on trust):
bounded (both directions) and live (both directions) of the whole net. The number of
tokens a place can hold changes under FSP, so the bound is never reported from a reduced net.

A rule is only applied when its condition holds after the earlier rules, until none applies
or a cap on the number of steps is reached. Each application records what it removed and
added.

Rules that are left out on purpose: elimination of self-loop transitions (it removes a
transition whose own liveness is then unanswerable), and every rule for weighted arcs.

Two side conditions were found by the differential test of section 4 and are not in
Murata's informal figures (the agglomerations of Berthelot name divergence freeness, which a source
transition breaks): without a consumer for p2, FSP can hide that t dies out for good (p1 without a
producer, p2 without a consumer, and an independent live part of the net would then make the
reduced net look live); without an input for t1, FST hides that a source transition fills p without
end, and boundedness is lost. A review confirmed both with minimal counterexamples, and found FPP,
FPT and ELP correct. The consumer condition of FSP is stricter than needed (it is enough that p1
has a producer or p2 has a consumer); it stays, because a stricter rule costs little.
ELP also removes a place without any arc, whatever its marking.

## 3. Where it plugs in

- New pure module `src/net/reduce.js`: `reduce(net) -> { net, steps }`. No DOM, no state.
  The worker imports it, so `workerSource.js` is rebuilt.
- `analyse.js`: only when the search of the net as drawn stops at its limit (`complete` is
  false because of markings or time), the reduced net is searched with the same limits. If
  that search is complete, `bounded` and `live` fill the verdicts that are still null (an unbounded place or a
  deadlock the partial search of the net as drawn already found stays, and a disagreement is a bug of a rule),
  `bound` stays null, and
  `proof` names the rules ("reduction: FSP x3, FPP x1"). Soundness of a workflow net is
  decided on the closed net the same way.
- Findings about single elements (deadlock markings, paths, PT12 to PT21) still come from
  the net as drawn and stay as they are: the reduced net has other elements. One information
  finding says the verdicts come from a reduced net and how many steps it took.
- `findings.summary`, `ptmap analyze`, the stamp: `ProvenBy` already carries free text per
  verdict; it names the rules. No new attribute.

## 4. How it is shown correct

1. Unit tests per rule: a net that matches, a net that violates each side condition in turn,
   the replacement as data.
2. Differential test, the gate: 3000 random nets (small enough for a complete search, mixed
   marked graphs, state machines, free choice, with series parts and copies planted).
   For each, the verdicts "bounded" and "live" from the complete search of the original equal
   those from the complete search of the reduced net. One mismatch stops the plan and the rule
   concerned is dropped or its condition is tightened.
3. The twelve example nets: how much each shrinks, and that their expected findings do not
   change.
4. A net no search can finish (a chain of 40 steps with a copy at each step, and a choice at
   the end) decided only through the reduction, compared with a hand-worked answer.

## 5. Order of work

1. `reduce.js` with the five rules and their unit tests.
2. The differential test, with a seeded generator so a failure can be replayed.
3. The hook in `analyse.js` and the information finding; browser check in the worker.
4. Measure on the examples, then decide whether it is worth showing (a line in the
   findings list) or stays a quiet fallback.
5. Opus review of the commit range, with the rules and conditions of section 2 as the task.

## 6. Open

- Whether a rule that keeps liveness only when the net is also bounded exists among the five.
  The differential test would show it; if it does, the verdict "live" from a reduced net
  needs "bounded" first.
- Whether FPT should be limited to nets without a workflow start and end, because it
  removes a transition the user may want a finding about.
