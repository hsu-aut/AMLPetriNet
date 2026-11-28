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

/** The weight of an arc as the modeler reads it: a positive whole number, 1 when unreadable. */
function weightOf(arc) {
  const n = Number.parseInt(arc?.businessObject?.inscription ?? '', 10);
  return Number.isFinite(n) && n > 0 ? n : 1;
}

/**
 * One signal for `transitionId`, `count` times. Returns how often it fired, how often the
 * net refused it, and why it refused the first time.
 */
export function followSignal(simulation, elementRegistry, transitionId, count = 1) {
  const transition = elementRegistry.get(transitionId);
  if (!transition || transition.type !== 'ptn:Transition') {
    return { fired: 0, refused: count, reason: 'is not a transition of the net shown' };
  }
  let fired = 0;
  let reason = null;
  for (let i = 0; i < count; i++) {
    if (simulation.fire(transitionId)) {
      fired++;
      continue;
    }
    reason ??= whyNot(simulation, transition);
  }
  return { fired, refused: count - fired, reason };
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

/** How long a refused transition stays marked red. */
export const DEVIATION_MS = 3000;
export const DEVIATION_CLASS = 'ptn-deviation';
