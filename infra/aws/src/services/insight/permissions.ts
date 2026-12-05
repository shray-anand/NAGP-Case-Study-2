// Insight's roles (data-model.md section 8 Insight rows, R11): get and query on its two tables.
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** Insight's execution and task roles. */
export class InsightPermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles with read access to both insight tables. */
  constructor(scope: Construct, id: string, userDailyTable: ITable, teamDailyTable: ITable) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'insight', [
      new PolicyStatement({
        actions: ['dynamodb:GetItem', 'dynamodb:Query'],
        resources: [userDailyTable.tableArn, teamDailyTable.tableArn],
      }),
    ]);
  }
}
