/**
 * Following the plant: a signal of the plant came for a transition (the host found the
 * binding and the edge, see Follow/ in the plugin). The run of the modeler's simulation fires
 * the transition when the net allows it; when it does not, the plant did something the net
 * does not expect, and the answer says which input places lacked tokens.
 *
 * Plain functions over the simulation and the element registry, so that they can be tested
 * without a browser.
 */

const nameOf = (element) => element?.businessObject?.name || element?.id || '?';

/** The weight of an arc as the net reads it (`Number`, as PetriNet.js does): a positive whole number, 1 when unreadable. */
function weightOf(arc) {
  const raw = arc?.businessObject?.inscription;
  const n = raw === undefined || raw === null || raw === '' ? 1 : Number(raw);
  return Number.isInteger(n) && n > 0 ? n : 1;
}

/**
 * One signal for `transitionId`, `count` times. Returns how often it fired, how often the
 * net refused it, and why it refused the first time. With `force`, a refused step is fired
 * all the same: the tokens that were missing are taken as far as there are any and counted in
 * `missing`, so that the net goes on where the plant went, and later steps are not refused for it.
 */
export function followSignal(simulation, elementRegistry, transitionId, count = 1, { force = false } = {}) {
  const transition = elementRegistry.get(transitionId);
  if (!transition || transition.type !== 'ptn:Transition') {
    return { fired: 0, refused: count, reason: 'is not a transition of the net shown', missing: 0 };
  }
  let fired = 0;
  let reason = null;
  let missing = 0;
  for (let i = 0; i < count; i++) {
    if (simulation.fire(transitionId)) {
      fired++;
      continue;
    }
    reason ??= whyNot(simulation, transition);
    if (force) missing += forceFire(simulation, transition);
  }
  return { fired, refused: count - fired, reason, missing };
}

/** Fires a transition the net does not allow: takes what is there, adds what it makes. Returns the tokens that were missing. */
export function forceFire(simulation, transition) {
  const marking = simulation.marking;
  if (!marking) return 0;
  let missing = 0;
  for (const arc of transition.incoming ?? []) {
    if (arc.source?.type !== 'ptn:Place') continue;
    const has = marking.get(arc.source.id) ?? 0;
    const needs = weightOf(arc);
    missing += Math.max(0, needs - has);
    marking.set(arc.source.id, Math.max(0, has - needs));
  }
  for (const arc of transition.outgoing ?? []) {
    if (arc.target?.type !== 'ptn:Place') continue;
    marking.set(arc.target.id, (marking.get(arc.target.id) ?? 0) + weightOf(arc));
  }
  return simulation.setMarking(marking) ? missing : 0;
}

/**
 * Following the marking: sets the tokens of places as the plant publishes them. A place the net does not
 * have (or a count that is no whole number, 0 or more) is skipped and named in `unknown`. The step history of
 * the run is cleared by it, as by any change of the marking from outside.
 */
export function applyMarking(simulation, elementRegistry, places) {
  const marking = simulation.marking;
  const unknown = [];
  if (!marking) return { applied: 0, unknown: (places ?? []).map((p) => p?.id).filter((id) => typeof id === 'string') };
  const next = new Map(marking);
  let applied = 0;
  for (const place of places ?? []) {
    const element = typeof place?.id === 'string' ? elementRegistry.get(place.id) : null;
    if (!element || element.type !== 'ptn:Place' || !Number.isInteger(place.count) || place.count < 0) {
      if (typeof place?.id === 'string') unknown.push(place.id);
      continue;
    }
    next.set(place.id, place.count);
    applied++;
  }
  if (applied > 0) simulation.setMarking(next);
  return { applied, unknown };
}

/** Which input places hold fewer tokens than their arc asks: "Checking has 0 of 1". */
function whyNot(simulation, transition) {
  const short = (transition.incoming ?? [])
    .filter((arc) => arc.source?.type === 'ptn:Place')
    .map((arc) => ({ place: arc.source, has: simulation.markingOf(arc.source.id) ?? 0, needs: weightOf(arc) }))
    .filter(({ has, needs }) => has < needs)
    .map(({ place, has, needs }) => `${nameOf(place)} has ${has} of ${needs}`);
  return short.length ? short.join('; ') : 'cannot fire in this marking';
}

/** How many steps without a signal one settling fires at most; a cycle of silent steps would go on for ever. */
export const SETTLE_LIMIT = 100;

/**
 * Steps nobody reports. A transition that follows no signal fires by itself when it is enabled and
 * nothing else could take its tokens: each input place feeds this transition alone. Where the
 * net has a choice, the plant decides and nothing fires. A transition without input places (a
 * source) and one that gives back all it takes (a loop) never fire by themselves, since they are
 * enabled for ever. Returns what fired, as `[{ id, name, count }]`, and whether the limit stopped
 * it with a step still enabled.
 */
export function settleSilent(simulation, elementRegistry, silentIds, limit = SETTLE_LIMIT) {
  const fired = new Map();
  const silent = (silentIds ?? [])
    .map((id) => elementRegistry.get(id))
    .filter((t) => t?.type === 'ptn:Transition' && ownsItsInputs(t) && !givesBackWhatItTakes(t));
  let steps = 0;
  const fireIt = (t) => {
    if (!simulation.fire(t.id)) return false;
    steps++;
    const row = fired.get(t.id) ?? { id: t.id, name: nameOf(t), count: 0 };
    row.count++;
    fired.set(t.id, row);
    return true;
  };
  let progress = true;
  while (progress && steps < limit) {
    progress = false;
    for (const t of silent) {
      if (steps < limit && fireIt(t)) progress = true;
    }
  }
  // At the limit: only a step that still fires makes it a cycle (exactly `limit` steps may be all there were).
  const capped = steps >= limit && silent.some(fireIt);
  return { settled: [...fired.values()], capped };
}

/** Every input place of the transition feeds no other transition, and it has input places. */
function ownsItsInputs(transition) {
  const incoming = transition.incoming ?? [];
  return incoming.length > 0 && incoming.every((arc) =>
    (arc.source?.outgoing ?? []).every((out) => out.target === transition));
}

/** Every input place gets at least as many tokens back as the transition takes. */
function givesBackWhatItTakes(transition) {
  return (transition.incoming ?? []).every((arc) =>
    (transition.outgoing ?? []).some((out) => out.target === arc.source && weightOf(out) >= weightOf(arc)));
}

/** Adds the steps of `more` to `into`, one row per transition. */
export function mergeSettled(into, more) {
  for (const step of more) {
    const row = into.find((r) => r.id === step.id);
    if (row) row.count += step.count;
    else into.push({ ...step });
  }
  return into;
}

/** How long a refused transition stays marked red. */
export const DEVIATION_MS = 3000;
export const DEVIATION_CLASS = 'ptn-deviation';
