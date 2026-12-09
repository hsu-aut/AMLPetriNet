import { test } from 'node:test';
import assert from 'node:assert/strict';
import { applyMarking, forceFire, followSignal, mergeSettled, settleSilent } from './follow.js';

// A stand-in for the modeler's simulation: Waiting --a1--> Inspect --a2--> Checking.
function net(tokens) {
  const waiting = { id: 'waiting', type: 'ptn:Place', businessObject: { name: 'Waiting' } };
  const inspect = { id: 'inspect', type: 'ptn:Transition', businessObject: { name: 'Inspect' } };
  inspect.incoming = [{ id: 'a1', source: waiting, businessObject: { inscription: '2' } }];
  const marking = new Map([['waiting', tokens]]);
  const simulation = {
    fire(id) {
      if (id !== 'inspect' || marking.get('waiting') < 2) return false;
      marking.set('waiting', marking.get('waiting') - 2);
      return true;
    },
    markingOf: (id) => marking.get(id) ?? 0,
  };
  const registry = { get: (id) => ({ waiting, inspect })[id] };
  return { simulation, registry, marking };
}

test('a signal fires its transition when the net allows it', () => {
  const { simulation, registry, marking } = net(2);

  assert.deepEqual(followSignal(simulation, registry, 'inspect'), { fired: 1, refused: 0, reason: null, missing: 0 });
  assert.equal(marking.get('waiting'), 0);
});

test('a signal the net does not allow is refused, with the place that lacks tokens', () => {
  const { simulation, registry } = net(1);

  assert.deepEqual(followSignal(simulation, registry, 'inspect'), { fired: 0, refused: 1, reason: 'Waiting has 1 of 2', missing: 0 });
});

test('a counter that came three times fires as often as the net allows', () => {
  const { simulation, registry } = net(4);

  assert.deepEqual(followSignal(simulation, registry, 'inspect', 3), { fired: 2, refused: 1, reason: 'Waiting has 0 of 2', missing: 0 });
});

test('a binding to something that is no transition of the net shown is refused', () => {
  const { simulation, registry } = net(2);

  assert.equal(followSignal(simulation, registry, 'waiting').reason, 'is not a transition of the net shown');
  assert.equal(followSignal(simulation, registry, 'gone').fired, 0);
});

// Two silent transitions in a row: Start --s1--> Middle --s2--> End, and a place Shared that two transitions take from.
function chain() {
  const marking = new Map([['start', 1], ['middle', 0], ['end', 0], ['shared', 1]]);
  const place = (id) => ({ id, type: 'ptn:Place', businessObject: { name: id }, outgoing: [] });
  const transition = (id) => ({ id, type: 'ptn:Transition', businessObject: { name: id }, incoming: [], outgoing: [] });
  const elements = Object.fromEntries(['start', 'middle', 'end', 'shared'].map((id) => [id, place(id)]));
  const link = (from, to) => {
    const arc = { id: `${from.id}>${to.id}`, source: from, target: to, businessObject: {} };
    from.outgoing.push(arc);
    if (to.type === 'ptn:Transition') to.incoming.push(arc);
  };
  const t = Object.fromEntries(['s1', 's2', 'c1', 'c2'].map((id) => [id, transition(id)]));
  link(elements.start, t.s1); link(t.s1, elements.middle);
  link(elements.middle, t.s2); link(t.s2, elements.end);
  link(elements.shared, t.c1); link(elements.shared, t.c2);
  const inputs = { s1: ['start'], s2: ['middle'], c1: ['shared'], c2: ['shared'] };
  const outputs = { s1: 'middle', s2: 'end' };
  const simulation = {
    fire(id) {
      if (!inputs[id] || !inputs[id].every((p) => marking.get(p) >= 1)) return false;
      inputs[id].forEach((p) => marking.set(p, marking.get(p) - 1));
      if (outputs[id]) marking.set(outputs[id], marking.get(outputs[id]) + 1);
      return true;
    },
  };
  return { simulation, registry: { get: (id) => ({ ...elements, ...t })[id] }, marking };
}

test('silent steps fire one after the other until nothing is enabled', () => {
  const { simulation, registry, marking } = chain();

  const result = settleSilent(simulation, registry, ['s1', 's2']);

  assert.deepEqual(result.settled.map((r) => [r.id, r.count]), [['s1', 1], ['s2', 1]]);
  assert.equal(result.capped, false);
  assert.equal(marking.get('end'), 1);
});

test('a silent step does not fire where another transition could take its tokens', () => {
  const { simulation, registry, marking } = chain();

  assert.deepEqual(settleSilent(simulation, registry, ['c1', 'c2']).settled, []);
  assert.equal(marking.get('shared'), 1);
});

test('a cycle of silent steps stops at the limit and says so', () => {
  const { simulation, registry } = chain();
  simulation.fire = () => true;

  const result = settleSilent(simulation, registry, ['s1'], 5);

  assert.deepEqual([result.settled[0].count, result.capped], [6, true]);   // the limit, and the step that showed it was not the last
});

test('a transition without input places never fires by itself', () => {
  const source = { id: 'src', type: 'ptn:Transition', businessObject: { name: 'src' }, incoming: [], outgoing: [] };
  let fires = 0;
  const simulation = { fire: () => { fires++; return true; } };

  const result = settleSilent(simulation, { get: () => source }, ['src']);

  assert.deepEqual([result.settled, result.capped, fires], [[], false, 0]);
});

test('a transition that gives back all it takes never fires by itself', () => {
  const place = { id: 'p', type: 'ptn:Place', businessObject: { name: 'p' }, outgoing: [] };
  const loop = { id: 'loop', type: 'ptn:Transition', businessObject: { name: 'loop' }, incoming: [], outgoing: [] };
  const take = { source: place, target: loop, businessObject: {} };
  const back = { source: loop, target: place, businessObject: {} };
  loop.incoming.push(take); loop.outgoing.push(back); place.outgoing.push(take);
  let fires = 0;

  const result = settleSilent({ fire: () => { fires++; return true; } }, { get: () => loop }, ['loop']);

  assert.deepEqual([result.settled, fires], [[], 0]);
});

test('exactly the limit of steps is no cycle', () => {
  const place = { id: 'p', type: 'ptn:Place', businessObject: { name: 'p' }, outgoing: [] };
  const sink = { id: 'sink', type: 'ptn:Transition', businessObject: { name: 'sink' }, incoming: [], outgoing: [] };
  const arc = { source: place, target: sink, businessObject: {} };
  sink.incoming.push(arc); place.outgoing.push(arc);
  let tokens = 5;

  const result = settleSilent({ fire: () => tokens > 0 && !!tokens-- }, { get: () => sink }, ['sink'], 5);

  assert.deepEqual([result.settled[0].count, result.capped], [5, false]);
});

test('settled steps of one transition are merged into one row', () => {
  assert.deepEqual(mergeSettled([{ id: 'a', name: 'A', count: 1 }], [{ id: 'a', name: 'A', count: 2 }, { id: 'b', name: 'B', count: 1 }]),
    [{ id: 'a', name: 'A', count: 3 }, { id: 'b', name: 'B', count: 1 }]);
});

test('a forced step takes what is there, counts what lacked and goes on', () => {
  const { simulation, registry, marking } = net(1);
  simulation.marking = new Map(marking);
  simulation.setMarking = (m) => { for (const [k, v] of m) marking.set(k, v); return true; };

  const result = followSignal(simulation, registry, 'inspect', 1, { force: true });

  assert.deepEqual([result.fired, result.refused, result.missing], [0, 1, 1]);
  assert.equal(marking.get('waiting'), 0);
});

test('without force a refused step leaves the net where it was', () => {
  const { simulation, registry, marking } = net(1);

  assert.equal(followSignal(simulation, registry, 'inspect').missing, 0);
  assert.equal(marking.get('waiting'), 1);
});

test('an arc weight is read as the net reads it', () => {
  const { simulation, registry, marking } = net(1);
  registry.get('inspect').incoming[0].businessObject.inscription = '0x3';
  simulation.marking = new Map(marking);
  simulation.setMarking = (m) => { for (const [k, v] of m) marking.set(k, v); return true; };

  assert.equal(forceFire(simulation, registry.get('inspect')), 2);
});

test('the marking of the plant is set as it is, nothing is replayed', () => {
  const places = new Map([['p1', { id: 'p1', type: 'ptn:Place' }], ['p2', { id: 'p2', type: 'ptn:Place' }], ['t', { id: 't', type: 'ptn:Transition' }]]);
  const marking = new Map([['p1', 1], ['p2', 0]]);
  const simulation = { marking, setMarking(m) { marking.clear(); for (const [k, v] of m) marking.set(k, v); return true; } };
  const registry = { get: (id) => places.get(id) };

  const result = applyMarking(simulation, registry, [{ id: 'p1', count: 0 }, { id: 'p2', count: 3 }, { id: 't', count: 1 }, { id: 'gone', count: 1 }, { id: 'p1x', count: -1 }]);

  assert.deepEqual([...marking], [['p1', 0], ['p2', 3]]);
  assert.deepEqual(result, { applied: 2, unknown: ['t', 'gone', 'p1x'] });
});

test('a count that is no whole number is not set', () => {
  const places = new Map([['p1', { id: 'p1', type: 'ptn:Place' }]]);
  const marking = new Map([['p1', 2]]);
  const simulation = { marking, setMarking(m) { marking.clear(); for (const [k, v] of m) marking.set(k, v); return true; } };

  const result = applyMarking(simulation, { get: (id) => places.get(id) }, [{ id: 'p1', count: 1.5 }]);

  assert.equal(marking.get('p1'), 2);
  assert.deepEqual(result, { applied: 0, unknown: ['p1'] });
});
