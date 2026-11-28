import { test } from 'node:test';
import assert from 'node:assert/strict';
import { followSignal } from './follow.js';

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

  assert.deepEqual(followSignal(simulation, registry, 'inspect'), { fired: 1, refused: 0, reason: null });
  assert.equal(marking.get('waiting'), 0);
});

test('a signal the net does not allow is refused, with the place that lacks tokens', () => {
  const { simulation, registry } = net(1);

  assert.deepEqual(followSignal(simulation, registry, 'inspect'), { fired: 0, refused: 1, reason: 'Waiting has 1 of 2' });
});

test('a counter that came three times fires as often as the net allows', () => {
  const { simulation, registry } = net(4);

  assert.deepEqual(followSignal(simulation, registry, 'inspect', 3), { fired: 2, refused: 1, reason: 'Waiting has 0 of 2' });
});

test('a binding to something that is no transition of the net shown is refused', () => {
  const { simulation, registry } = net(2);

  assert.equal(followSignal(simulation, registry, 'waiting').reason, 'is not a transition of the net shown');
  assert.equal(followSignal(simulation, registry, 'gone').fired, 0);
});
