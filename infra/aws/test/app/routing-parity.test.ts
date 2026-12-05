// Routing parity over the whole app: the bus `teampulse` holds exactly routing.json's rules, with the
// same match and targets as the local dispatcher (FR-026, R10, T063).
import assert from 'node:assert/strict';
import { it } from 'node:test';
import { readRouting } from '../../src/config/shared-files.ts';
import { resourcesOf, synthApp } from '../helpers.ts';

it('has one rule per routing.json entry on the bus, and no other', () => {
  const eventing = synthApp().templates.eventing;
  const [busId] = resourcesOf(eventing, 'AWS::Events::EventBus').find(([, b]) => b.Properties!.Name === 'teampulse')!;
  const functions = Object.fromEntries(resourcesOf(eventing, 'AWS::Lambda::Function').map(([id, f]) => [id, f.Properties!.FunctionName]));
  const queues = Object.fromEntries(resourcesOf(eventing, 'AWS::SQS::Queue').map(([id, q]) => [id, q.Properties!.QueueName]));

  const onBus = resourcesOf(eventing, 'AWS::Events::Rule').filter(([, r]) => JSON.stringify(r.Properties!.EventBusName) === JSON.stringify({ Ref: busId }));
  const actual = onBus
    .map(([, r]) => {
      const p = r.Properties!;
      const targets = (p.Targets as { Arn: { 'Fn::GetAtt': [string, string] }; InputTransformer?: unknown; Input?: unknown }[]).map((t) => {
        assert.equal(t.InputTransformer, undefined, 'routing targets get the event itself');
        assert.equal(t.Input, undefined, 'routing targets get the event itself');
        const id = t.Arn['Fn::GetAtt'][0];
        return id in functions ? `lambda:${functions[id]}` : `sqs:${queues[id]}`;
      });
      return { name: p.Name, pattern: p.EventPattern, targets: targets.sort() };
    })
    .sort((a, b) => String(a.name).localeCompare(String(b.name)));

  const expected = readRouting()
    .map((rule) => ({
      name: rule.name,
      pattern: { source: [rule.source], 'detail-type': [rule.detailType] },
      targets: rule.targets.map((t) => (t.type === 'lambda' ? `lambda:${t.function}` : `sqs:${t.queue}`)).sort(),
    }))
    .sort((a, b) => a.name.localeCompare(b.name));

  assert.deepEqual(actual, expected);
});
