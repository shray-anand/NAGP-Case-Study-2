// The DatabaseBootstrap custom resource's handlers (D31, R7, data-model.md section 11): run the
// db-bootstrap task on Create and Update, and wait until it stops with exit code 0.
import { DescribeTasksCommand, ECSClient, RunTaskCommand } from '@aws-sdk/client-ecs';

/** The properties the stack passes to the custom resource. */
export interface BootstrapProperties {
  /** The cluster `teampulse`. */
  readonly Cluster: string;
  /** The bootstrap task definition's ARN. */
  readonly TaskDefinitionArn: string;
  /** The app subnets' IDs. */
  readonly Subnets: string[];
  /** `svc-sg`, which `db-sg` admits. */
  readonly SecurityGroup: string;
  /** `ENABLED` in the assignment variant, so the task can pull its image and read its secrets. */
  readonly AssignPublicIp: 'ENABLED' | 'DISABLED';
}

/** The part of a Provider framework event the handlers read. */
export interface BootstrapEvent {
  /** `Create`, `Update` or `Delete`. */
  readonly RequestType: 'Create' | 'Update' | 'Delete';
  /** The resource's physical ID on Update and Delete. */
  readonly PhysicalResourceId?: string;
  /** The stack's properties. */
  readonly ResourceProperties: BootstrapProperties;
  /** What `onEvent` returned, passed on to `isComplete` by the framework. */
  readonly Data?: { readonly TaskArn?: string };
}

/** The resource's physical ID, the same on every run, so an Update never replaces it. */
export const PHYSICAL_ID = 'teampulse-db-bootstrap';

/** Starts the task on Create and Update; Delete does nothing (the databases go with the instance). */
export async function onEvent(event: BootstrapEvent, client = new ECSClient({})): Promise<{ PhysicalResourceId: string; Data?: { TaskArn: string } }> {
  if (event.RequestType === 'Delete') {
    return { PhysicalResourceId: event.PhysicalResourceId ?? PHYSICAL_ID };
  }
  const p = event.ResourceProperties;
  const result = await client.send(
    new RunTaskCommand({
      cluster: p.Cluster,
      taskDefinition: p.TaskDefinitionArn,
      launchType: 'FARGATE',
      count: 1,
      startedBy: 'db-bootstrap',
      networkConfiguration: {
        awsvpcConfiguration: { subnets: p.Subnets, securityGroups: [p.SecurityGroup], assignPublicIp: p.AssignPublicIp },
      },
    }),
  );
  const taskArn = result.tasks?.[0]?.taskArn;
  if (taskArn === undefined) {
    const reasons = (result.failures ?? []).map((f) => `${f.reason ?? 'unknown'} ${f.detail ?? ''}`.trim());
    throw new Error(`db-bootstrap did not start: ${reasons.join('; ') || 'no task returned'}`);
  }
  return { PhysicalResourceId: PHYSICAL_ID, Data: { TaskArn: taskArn } };
}

/** Complete when the task has stopped with exit code 0; fails with the stop reason otherwise. */
export async function isComplete(event: BootstrapEvent, client = new ECSClient({})): Promise<{ IsComplete: boolean }> {
  if (event.RequestType === 'Delete') {
    return { IsComplete: true };
  }
  const taskArn = event.Data?.TaskArn;
  if (taskArn === undefined) {
    throw new Error('db-bootstrap: no task to wait for');
  }
  const task = (await client.send(new DescribeTasksCommand({ cluster: event.ResourceProperties.Cluster, tasks: [taskArn] }))).tasks?.[0];
  if (task === undefined || task.lastStatus !== 'STOPPED') {
    return { IsComplete: false };
  }
  const exitCode = task.containers?.[0]?.exitCode;
  if (exitCode === 0) {
    return { IsComplete: true };
  }
  throw new Error(
    `db-bootstrap failed: exit code ${exitCode ?? 'none'}, ${task.stoppedReason ?? 'no reason'}; see /teampulse/db-bootstrap`,
  );
}
