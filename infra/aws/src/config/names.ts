// The deployment's fixed names and its tag (data-model.md section 3, R13). One deployment per account
// and region, so these names are fixed; everything else gets a generated name.

/** The tag on every taggable resource, which the leftovers report lists by (FR-007, R13). */
export const PROJECT_TAG = { key: 'project', value: 'teampulse' } as const;

/** The seven stacks in deployment order (D30). */
export const STACK_NAMES = {
  registry: 'TeamPulse-Registry',
  network: 'TeamPulse-Network',
  data: 'TeamPulse-Data',
  eventing: 'TeamPulse-Eventing',
  services: 'TeamPulse-Services',
  frontend: 'TeamPulse-Frontend',
  monitoring: 'TeamPulse-Monitoring',
} as const;

/** The six microservices, each with its own image, repository, ECS service and roles (Principle II). */
export const SERVICE_NAMES = ['identity', 'habit', 'tracking', 'challenge', 'insight', 'notification'] as const;

/** One of the six microservices. */
export type ServiceName = (typeof SERVICE_NAMES)[number];

/** The four services with a database of their own on RDS (D31). */
export const DATABASE_SERVICES = ['identity', 'habit', 'tracking', 'challenge'] as const;

/** One of the four services with a database. */
export type DatabaseService = (typeof DATABASE_SERVICES)[number];

/** The ECR repository of a service, `teampulse/<service>` (FR-020). */
export function repositoryName(service: ServiceName): string {
  return `teampulse/${service}`;
}

/** The ECS cluster (R6). */
export const CLUSTER_NAME = 'teampulse';

/** The Service Connect namespace that Event Tracking finds Habit through (D2, R6). */
export const SERVICE_CONNECT_NAMESPACE = 'teampulse.local';

/** The custom EventBridge bus, as `routing.json` names it. */
export const BUS_NAME = 'teampulse';

/** The three Lambda consumers, named as in `routing.json` (R10). */
export const FUNCTION_NAMES = ['streak-processor', 'challenge-processor', 'analytics-aggregator'] as const;

/** One of the three Lambda consumers. */
export type FunctionName = (typeof FUNCTION_NAMES)[number];

/** The worker's queue and its dead-letter queue (data-model.md section 9). */
export const QUEUE_NAMES = { notification: 'notification', notificationDeadLetter: 'notification-dlq' } as const;

/** A consumer's dead-letter queue, `<function>-dlq` (D22). */
export function deadLetterQueueName(fn: FunctionName): string {
  return `${fn}-dlq`;
}

/** The five DynamoDB tables, as `tables.json` defines them (D33). */
export const TABLE_NAMES = {
  trackingStreaks: 'tracking-streaks',
  challengeProgress: 'challenge-progress',
  insightUserDaily: 'insight-user-daily',
  insightTeamDaily: 'insight-team-daily',
  notificationReminders: 'notification-reminders',
} as const;

/** A service's log group, `/teampulse/services/<service>` (R12). */
export function serviceLogGroupName(service: string): string {
  return `/teampulse/services/${service}`;
}

/** A consumer's log group, `/aws/lambda/<function>` (R10). */
export function functionLogGroupName(fn: string): string {
  return `/aws/lambda/${fn}`;
}

/** The notification entries' log group, written only by the worker (D27). */
export const NOTIFICATION_LOG_GROUP = '/teampulse/notifications';

/** The log group the task-stop rule writes to (R12). */
export const TASK_STOPS_LOG_GROUP = '/teampulse/ecs/task-stops';

/** The database bootstrap task's log group (D31). */
export const DB_BOOTSTRAP_LOG_GROUP = '/teampulse/db-bootstrap';

/** The rule on the default bus that records stopped tasks (R12). */
export const TASK_STOPS_RULE_NAME = 'teampulse-ecs-task-stops';

/** The CloudWatch dashboard (R12). */
export const DASHBOARD_NAME = 'TeamPulse';

/** The metric namespace of the two metric filters (R12). */
export const METRIC_NAMESPACE = 'TeamPulse';

/** An alarm's name, `teampulse-<kind>[-<target>]` (data-model.md section 10). */
export function alarmName(kind: string, target?: string): string {
  return target === undefined ? `teampulse-${kind}` : `teampulse-${kind}-${target}`;
}

/** The header CloudFront adds and the ALB rules require (D3, R5). */
export const ORIGIN_HEADER = 'X-Origin-Verify';

/** The port every service listens on. */
export const SERVICE_PORT = 8080;
