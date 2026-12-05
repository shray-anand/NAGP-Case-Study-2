// One scheduled rule per schedules.json entry on the default bus (FR-029, D28, R10), writing slice 8's
// routed-event-shaped message straight to its queue through an input transformer.
import { EventField, Rule, RuleTargetInput, Schedule } from 'aws-cdk-lib/aws-events';
import { SqsQueue } from 'aws-cdk-lib/aws-events-targets';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import type { ScheduleEntry } from '../../config/shared-files.ts';

/** What the schedules connect. */
export interface SchedulesProps {
  /** The entries of `schedules.json`. */
  readonly schedules: readonly ScheduleEntry[];
  /** Expression overrides from `schedule:<name>` (data-model.md section 1). */
  readonly expressions: Readonly<Record<string, string>>;
  /** The target queues by name. */
  readonly queues: ReadonlyMap<string, IQueue>;
}

/**
 * The message a schedule writes (specs/007-notifications-reminders R10): the scheduled event's id
 * becomes eventId and correlationId, its time occurredAt and scheduledAt.
 */
export function scheduledMessage(schedule: ScheduleEntry): RuleTargetInput {
  const id = EventField.fromPath('$.id');
  const time = EventField.fromPath('$.time');
  return RuleTargetInput.fromObject({
    version: '0',
    id,
    'detail-type': schedule.detailType,
    source: schedule.source,
    account: EventField.fromPath('$.account'),
    time,
    region: EventField.fromPath('$.region'),
    resources: [],
    detail: { eventId: id, schemaVersion: schedule.schemaVersion, occurredAt: time, correlationId: id, data: { scheduledAt: time } },
  });
}

/** The scheduled rules. */
export class Schedules extends Construct {
  /** The rules by schedule name. */
  readonly byName: ReadonlyMap<string, Rule>;

  /** Creates one rule per schedule, named as the entry. */
  constructor(scope: Construct, id: string, props: SchedulesProps) {
    super(scope, id);
    const rules = new Map<string, Rule>();
    for (const schedule of props.schedules) {
      const queue = props.queues.get(schedule.target.queue);
      if (queue === undefined) {
        throw new Error(`schedule ${schedule.name} targets ${schedule.target.queue}, which the Eventing stack doesn't create`);
      }
      rules.set(
        schedule.name,
        // Scheduled rules can only live on the default bus.
        new Rule(this, schedule.name, {
          ruleName: schedule.name,
          schedule: Schedule.expression(props.expressions[schedule.name] ?? schedule.expression),
          targets: [new SqsQueue(queue, { message: scheduledMessage(schedule) })],
        }),
      );
    }
    this.byName = rules;
  }
}
