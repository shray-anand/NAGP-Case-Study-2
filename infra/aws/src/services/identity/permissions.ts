// Identity's roles (data-model.md section 8 Identity rows, R11): the task role has no policy, because
// Identity calls no AWS API; the execution role gets what its task definition needs.
import { Construct } from 'constructs';
import { TaskRoles } from '../../building-blocks/task-roles.ts';

/** Identity's execution and task roles. */
export class IdentityPermissions extends Construct {
  /** The roles. */
  readonly roles: TaskRoles;

  /** Creates the roles with an empty task role. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    this.roles = new TaskRoles(this, 'Roles', 'identity', []);
  }
}
