// `npm run reminders -w @teampulse/aws -- --date YYYY-MM-DD [--schedule <name>]` (contracts/
// deployer-interface.md, FR-029, D28): sends the message the scheduled rule would have sent that day.
import { randomUUID } from 'node:crypto';
import { SendMessageCommand, SQSClient } from '@aws-sdk/client-sqs';
import { readSchedules, type ScheduleEntry } from '../src/config/shared-files.ts';
import { reminderMessage, type ReminderValues } from '../../local/smoke/src/reminder-message.ts';
import { StepError, checkPrerequisites, main, readOutputs, requireOutput } from './aws.ts';
import { STACK_NAMES } from '../src/config/names.ts';

/** The message builder the cloud check shares, from the smoke harness (contracts/cloud-verification.md). */
export { reminderMessage, type ReminderValues };

/** The reminders command's arguments. */
export interface ReminderArguments {
  /** The day, `YYYY-MM-DD`. */
  readonly date: string;
  /** The schedule, `reminder-due-daily` by default. */
  readonly schedule: ScheduleEntry;
}

/** Parses `--date` and `--schedule` against `schedules.json`. */
export function parseReminderArguments(args: readonly string[], schedules: readonly ScheduleEntry[] = readSchedules()): ReminderArguments {
  let date: string | undefined;
  let name = 'reminder-due-daily';
  for (let i = 0; i < args.length; i++) {
    const arg = args[i]!;
    if (arg === '--date' && args[i + 1] !== undefined) {
      date = args[++i]!;
    } else if (arg === '--schedule' && args[i + 1] !== undefined) {
      name = args[++i]!;
    } else {
      throw new StepError('reading the arguments', `unknown argument ${arg}: use --date YYYY-MM-DD [--schedule <name>]`);
    }
  }
  if (date === undefined || !/^\d{4}-\d{2}-\d{2}$/.test(date) || Number.isNaN(Date.parse(`${date}T00:00:00Z`))) {
    throw new StepError('reading the arguments', '--date YYYY-MM-DD is required');
  }
  const schedule = schedules.find((s) => s.name === name);
  if (schedule === undefined) {
    throw new StepError('reading the arguments', `schedules.json has no schedule "${name}"`);
  }
  return { date, schedule };
}

if (import.meta.main) {
  await main(sendReminder);
}

/** Sends one schedule message for the date to the schedule's queue. */
async function sendReminder(): Promise<number> {
  const args = parseReminderArguments(process.argv.slice(2));
  const caller = await checkPrerequisites();
  if (args.schedule.target.queue !== 'notification') {
    throw new StepError('finding the queue', `${args.schedule.name} targets ${args.schedule.target.queue}, which has no output`);
  }
  const queueUrl = requireOutput(await readOutputs([STACK_NAMES.eventing]), 'NotificationQueueUrl');
  const id = randomUUID();
  const body = reminderMessage(args.schedule, { id, date: args.date, account: caller.account, region: caller.region });
  await new SQSClient({}).send(new SendMessageCommand({ QueueUrl: queueUrl, MessageBody: JSON.stringify(body) }));
  console.log(`Sent ${args.schedule.name} for ${args.date} (correlation ID ${id}).`);
  return 0;
}
