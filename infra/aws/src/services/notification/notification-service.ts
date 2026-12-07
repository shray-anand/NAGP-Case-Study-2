// The Notification worker in AWS (FR-018, D26–D29): composes its entry log group, container, roles and
// scaling on the shared building blocks, from NotificationDependencies only. It has no route.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { notificationEnvironment } from './container.ts';
import type { NotificationDependencies } from './dependencies.ts';
import { NotificationLog } from './notification-log.ts';
import { NotificationPermissions } from './permissions.ts';
import { notificationScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Notification: reminders, challenge updates and milestones, delivered as log entries. */
export class NotificationService extends Construct implements TeamPulseService {
  /** `notification`. */
  readonly name = 'notification';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/notification`, its operational logs. */
  readonly logGroup: ILogGroup;
  /** The worker has no ALB target group. */
  readonly targetGroup = undefined;
  /** `/teampulse/notifications`, its entries (D27). */
  readonly entries: ILogGroup;

  /** Creates the worker from its dependencies only. */
  constructor(scope: Construct, id: string, deps: NotificationDependencies) {
    super(scope, id);
    this.entries = new NotificationLog(this, 'NotificationLog').logGroup;
    const permissions = new NotificationPermissions(this, 'Permissions', {
      queue: deps.queue,
      deadLetterQueue: deps.deadLetterQueue,
      remindersTable: deps.remindersTable,
      entries: this.entries,
    });
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: notificationEnvironment(this, deps, this.entries),
      secrets: {},
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: false,
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    notificationScaling(this, deployment.service);
  }
}
