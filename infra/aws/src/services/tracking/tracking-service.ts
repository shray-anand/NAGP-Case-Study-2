// The Event Tracking service in AWS (FR-018, FR-021): composes its container, roles, route, Service
// Connect client and scaling on the shared building blocks, from TrackingDependencies only.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { trackingEnvironment, trackingSecrets, trackingServiceConnect } from './container.ts';
import type { TrackingDependencies } from './dependencies.ts';
import { TrackingPermissions } from './permissions.ts';
import { trackingRoute } from './routing.ts';
import { trackingScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Event Tracking: activity entries, the history and the streak reads. */
export class TrackingService extends Construct implements TeamPulseService {
  /** `tracking`. */
  readonly name = 'tracking';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/tracking`. */
  readonly logGroup: ILogGroup;
  /** Its ALB target group. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates Event Tracking from its dependencies only. */
  constructor(scope: Construct, id: string, deps: TrackingDependencies) {
    super(scope, id);
    const permissions = new TrackingPermissions(this, 'Permissions', deps.bus, deps.streaksTable);
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: trackingEnvironment(this, deps),
      secrets: trackingSecrets(deps),
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: true,
      serviceConnect: trackingServiceConnect(deps.serviceConnectNamespace),
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    this.targetGroup = trackingRoute(this, deps.route, deployment.service).targetGroup;
    trackingScaling(this, deployment.service, this.targetGroup);
  }
}
