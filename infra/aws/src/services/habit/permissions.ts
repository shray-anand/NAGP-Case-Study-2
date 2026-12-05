// Habit's roles (data-model.md section 8 Habit rows, R11): its outbox publishes to the bus.
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** Habit's execution and task roles. */
export class HabitPermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles; the task role may put events on the bus only. */
  constructor(scope: Construct, id: string, bus: IEventBus) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'habit', [
      new PolicyStatement({ actions: ['events:PutEvents'], resources: [bus.eventBusArn] }),
    ]);
  }
}
