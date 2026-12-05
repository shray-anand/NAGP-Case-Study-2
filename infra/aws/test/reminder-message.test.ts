// The reminder message `reminders` and the cloud check send equals what the scheduled rule's input
// transformer writes (contracts/cloud-verification.md "The reminder message", FR-029, T064).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { readSchedules } from '../src/config/shared-files.ts';
import { parseReminderArguments, reminderMessage } from '../scripts/reminders.ts';
import { resourcesOf, synthApp } from './helpers.ts';

const VALUES = { id: '7b0c55c2-3f86-4a5e-9d0f-2c1b7a3e9f10', date: '2026-12-04', account: '111111111111', region: 'eu-west-1' };

/** Renders an input transformer as EventBridge does for an event with these fields. */
function render(transformer: { InputPathsMap: Record<string, string>; InputTemplate: string }, event: Record<string, unknown>): unknown {
  let body = transformer.InputTemplate;
  for (const [name, path] of Object.entries(transformer.InputPathsMap)) {
    body = body.replaceAll(`<${name}>`, JSON.stringify(event[path.replace(/^\$\./, '')]));
  }
  return JSON.parse(body);
}

describe('reminder message', () => {
  it('equals the scheduled rule rendered for the same id, time, account and region', () => {
    const eventing = synthApp().templates.eventing;
    for (const schedule of readSchedules()) {
      const [, rule] = resourcesOf(eventing, 'AWS::Events::Rule').find(([, r]) => r.Properties!.Name === schedule.name)!;
      const transformer = (rule.Properties!.Targets as { InputTransformer: { InputPathsMap: Record<string, string>; InputTemplate: string } }[])[0]!.InputTransformer;
      const scheduledEvent = { id: VALUES.id, time: '2026-12-04T17:00:00Z', account: VALUES.account, region: VALUES.region };
      assert.deepEqual(reminderMessage(schedule, VALUES), render(transformer, scheduledEvent));
    }
  });

  it('uses the schedule time on the given date', () => {
    const schedule = { ...readSchedules()[0]!, expression: 'cron(5 6 * * ? *)' };
    const message = reminderMessage(schedule, VALUES) as { time: string; detail: { occurredAt: string; data: { scheduledAt: string } } };
    assert.equal(message.time, '2026-12-04T06:05:00Z');
    assert.equal(message.detail.occurredAt, message.time);
    assert.equal(message.detail.data.scheduledAt, message.time);
  });

  it('parses --date and --schedule and refuses anything else', () => {
    assert.equal(parseReminderArguments(['--date', '2026-12-04']).schedule.name, 'reminder-due-daily');
    assert.equal(parseReminderArguments(['--date', '2026-12-04', '--schedule', 'reminder-due-daily']).date, '2026-12-04');
    assert.throws(() => parseReminderArguments([]), /--date YYYY-MM-DD is required/);
    assert.throws(() => parseReminderArguments(['--date', '2026-13-45']), /--date YYYY-MM-DD is required/);
    assert.throws(() => parseReminderArguments(['--date', '2026-12-04', '--schedule', 'nope']), /no schedule "nope"/);
    assert.throws(() => parseReminderArguments(['--when', 'today']), /unknown argument --when/);
  });
});
