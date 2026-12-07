// The Insight service in AWS (FR-018): composes its container, roles, route and scaling on the shared
// building blocks, from InsightDependencies only.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { insightEnvironment } from './container.ts';
import type { InsightDependencies } from './dependencies.ts';
import { InsightPermissions } from './permissions.ts';
import { insightRoute } from './routing.ts';
import { insightScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Insight: a member's own analytics and the team aggregates (D25). */
export class InsightService extends Construct implements TeamPulseService {
  /** `insight`. */
  readonly name = 'insight';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/insight`. */
  readonly logGroup: ILogGroup;
  /** Its ALB target group. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates Insight from its dependencies only. */
  constructor(scope: Construct, id: string, deps: InsightDependencies) {
    super(scope, id);
    const permissions = new InsightPermissions(this, 'Permissions', deps.userDailyTable, deps.teamDailyTable);
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: insightEnvironment(this, deps),
      secrets: {},
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: true,
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    this.targetGroup = insightRoute(this, deps.route, deployment.service).targetGroup;
    insightScaling(this, deployment.service, this.targetGroup);
  }
}
