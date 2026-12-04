// The event bus stand-in accepts a PutEvents batch (contracts/event-dispatcher-putevents.md).
import { randomUUID } from 'node:crypto';
import { register } from '../registry.ts';
import { expect, expectEqual } from '../assert.ts';

const DISPATCHER_URL = process.env.DISPATCHER_URL ?? 'http://event-dispatcher:8080/';

function envelope(): string {
  return JSON.stringify({
    eventId: randomUUID(),
    schemaVersion: 1,
    occurredAt: new Date().toISOString(),
    correlationId: 'smoke-dispatcher',
    data: { activityType: 'walk' },
  });
}

register('dispatcher', async (ctx) => {
  await ctx.step('a batch of 2 valid entries and 1 malformed entry gets one MalformedDetail', async () => {
    const response = await fetch(DISPATCHER_URL, {
      method: 'POST',
      headers: { 'X-Amz-Target': 'AWSEvents.PutEvents', 'Content-Type': 'application/x-amz-json-1.1' },
      body: JSON.stringify({
        Entries: [
          // An unrouted source and type only: since slice 8 every habit, tracking and challenge
          // event goes to a consumer (the Notification worker among them), so this sample's
          // placeholder data would be dead-lettered (specs/007-notifications-reminders research R11).
          { Source: 'teampulse.smoke', DetailType: 'SmokeProbe', Detail: envelope(), EventBusName: 'teampulse' },
          { Source: 'teampulse.smoke', DetailType: 'SmokeProbe', Detail: 'not json', EventBusName: 'teampulse' },
          { Source: 'teampulse.smoke', DetailType: 'SmokeProbe', Detail: envelope() },
        ],
      }),
      signal: AbortSignal.timeout(5000),
    });
    expectEqual(response.status, 200, 'status');

    const result = (await response.json()) as {
      FailedEntryCount: number;
      Entries: Array<{ EventId?: string; ErrorCode?: string }>;
    };
    expectEqual(result.FailedEntryCount, 1, 'FailedEntryCount');
    expectEqual(result.Entries.length, 3, 'result entries');
    expect(/^[0-9a-f-]{36}$/.test(result.Entries[0]?.EventId ?? ''), 'entry 1 has an EventId');
    expectEqual(result.Entries[1]?.ErrorCode, 'MalformedDetail', 'entry 2 ErrorCode');
    expect(/^[0-9a-f-]{36}$/.test(result.Entries[2]?.EventId ?? ''), 'entry 3 has an EventId');
  });
});
