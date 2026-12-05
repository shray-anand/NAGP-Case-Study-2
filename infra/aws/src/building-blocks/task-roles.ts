// The two roles of an ECS task (R11): the execution role ECS uses (image, logs, secrets), which the
// task definition grants exactly, and the task role the application uses, given explicit statements.
import { Role, ServicePrincipal, type PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { Construct } from 'constructs';

/** A service's execution and task roles. */
export class TaskRoles extends Construct {
  /** Pulls the service's image, writes its log group and reads its secrets (data-model.md section 8). */
  readonly executionRole: Role;
  /** The application's own permissions, exactly the statements given. */
  readonly taskRole: Role;

  /** Creates both roles; `taskStatements` may be empty (Identity's task role has no policy). */
  constructor(scope: Construct, id: string, service: string, taskStatements: readonly PolicyStatement[]) {
    super(scope, id);
    const principal = new ServicePrincipal('ecs-tasks.amazonaws.com');
    this.executionRole = new Role(this, 'ExecutionRole', {
      assumedBy: principal,
      description: `${service}: image pull, logs and its own secrets`,
    });
    this.taskRole = new Role(this, 'TaskRole', { assumedBy: principal, description: `${service}: application calls` });
    for (const statement of taskStatements) {
      this.taskRole.addToPolicy(statement);
    }
  }
}
