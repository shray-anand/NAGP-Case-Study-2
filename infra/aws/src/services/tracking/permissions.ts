// Event Tracking's roles (data-model.md section 8 Tracking rows, R11): its outbox publishes to the
// bus, and its streak reads get and query `tracking-streaks`.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** Event Tracking's execution and task roles. */
export class TrackingPermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles with the bus and table statements. */
  constructor(scope: Construct, id: string, bus: IEventBus, streaksTable: ITable) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'tracking', [
      new PolicyStatement({ actions: ['events:PutEvents'], resources: [bus.eventBusArn] }),
      new PolicyStatement({ actions: ['dynamodb:GetItem', 'dynamodb:Query'], resources: [streaksTable.tableArn] }),
    ]);
  }
}
