// Notification entries in CloudWatch Logs, for the cloud check (specs/008-aws-deployment tasks T073,
// contracts/cloud-verification.md step 6, slice 8 D27). Entries are read from their own log group and
// each is checked against contracts/notifications/notification-entry.schema.json.
import { CloudWatchLogsClient, FilterLogEventsCommand, paginateDescribeLogGroups } from '@aws-sdk/client-cloudwatch-logs';
import { CheckError, expect, sleep } from './assert.ts';
import { checkJson, loadContractSchema } from './event-schema.ts';
import type { NotificationEntry } from './notifications.ts';

const client = new CloudWatchLogsClient({});
let entrySchema: ReturnType<typeof loadContractSchema> | undefined;

/** The entries' log group, `/teampulse/notifications` (set by `verify`). */
export function notificationLogGroup(): string {
  const group = process.env.NOTIFICATION_LOG_GROUP;
  expect(group, 'NOTIFICATION_LOG_GROUP is not set');
  return group;
}

/** Every entry of `userId` since `sinceMs`, each valid against the entry schema. */
export async function cloudEntries(userId: string, sinceMs: number): Promise<NotificationEntry[]> {
  entrySchema ??= loadContractSchema('notifications/notification-entry');
  const entries: NotificationEntry[] = [];
  let nextToken: string | undefined;
  do {
    const page = await client.send(
      new FilterLogEventsCommand({
        logGroupName: notificationLogGroup(),
        startTime: sinceMs,
        filterPattern: `{ $.userId = "${userId}" }`,
        nextToken,
      }),
    );
    for (const event of page.events ?? []) {
      let entry: unknown;
      try {
        entry = JSON.parse(event.message ?? '');
      } catch {
        throw new CheckError('a notification entry isn\'t JSON');
      }
      const problems = checkJson(entrySchema, entry);
      expect(problems.length === 0, `a notification entry breaks the entry schema: ${problems.join('; ')}`);
      entries.push(entry as NotificationEntry);
    }
    nextToken = page.nextToken;
  } while (nextToken);
  return entries.sort((a, b) => a.deliveredAt.localeCompare(b.deliveredAt));
}

/** Polls until `done` holds for the user's entries, or fails after `timeoutMs`. */
export async function waitForCloudEntries(
  userId: string,
  sinceMs: number,
  done: (entries: NotificationEntry[]) => boolean,
  what: string,
  timeoutMs: number,
): Promise<NotificationEntry[]> {
  const deadline = Date.now() + timeoutMs;
  for (;;) {
    const entries = await cloudEntries(userId, sinceMs);
    if (done(entries)) {
      return entries;
    }
    expect(Date.now() < deadline, `${what} not reached within ${timeoutMs / 1000} s (${entries.length} entries)`);
    await sleep(1000);
  }
}

/** The service log groups (`/teampulse/services/*`) holding the entry `notificationId`; the entries' own group is not one of them. */
export async function serviceGroupsHolding(notificationId: string, sinceMs: number): Promise<string[]> {
  const holding: string[] = [];
  for await (const page of paginateDescribeLogGroups({ client }, { logGroupNamePrefix: '/teampulse/services/' })) {
    for (const group of page.logGroups ?? []) {
      const found = await client.send(
        // The entry itself, not the ID: the worker's notification_delivered log carries the ID by design
        // (specs/007-notifications-reminders data-model.md section 13), never schemaVersion or details.
        new FilterLogEventsCommand({
          logGroupName: group.logGroupName!,
          startTime: sinceMs,
          filterPattern: `"${notificationId}" "schemaVersion" "details"`,
          limit: 1,
        }),
      );
      if ((found.events ?? []).length > 0) {
        holding.push(group.logGroupName!);
      }
    }
  }
  return holding;
}
