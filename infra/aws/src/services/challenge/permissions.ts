// Challenge's roles (data-model.md section 8 Challenge rows, R11): its outbox publishes to the bus,
// and its reads get and query `challenge-progress`.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** Challenge's execution and task roles. */
export class ChallengePermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles with the bus and table statements. */
  constructor(scope: Construct, id: string, bus: IEventBus, progressTable: ITable) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'challenge', [
      new PolicyStatement({ actions: ['events:PutEvents'], resources: [bus.eventBusArn] }),
      new PolicyStatement({ actions: ['dynamodb:GetItem', 'dynamodb:Query'], resources: [progressTable.tableArn] }),
    ]);
  }
}
