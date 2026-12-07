// The Challenge service in AWS (FR-018): composes its container, roles, route and scaling on the
// shared building blocks, from ChallengeDependencies only.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { challengeEnvironment, challengeSecrets } from './container.ts';
import type { ChallengeDependencies } from './dependencies.ts';
import { ChallengePermissions } from './permissions.ts';
import { challengeRoute } from './routing.ts';
import { challengeScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Challenge: challenges, enrollments, leaderboards and badges. */
export class ChallengeService extends Construct implements TeamPulseService {
  /** `challenge`. */
  readonly name = 'challenge';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/challenge`. */
  readonly logGroup: ILogGroup;
  /** Its ALB target group. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates Challenge from its dependencies only. */
  constructor(scope: Construct, id: string, deps: ChallengeDependencies) {
    super(scope, id);
    const permissions = new ChallengePermissions(this, 'Permissions', deps.bus, deps.progressTable);
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: challengeEnvironment(this, deps),
      secrets: challengeSecrets(deps),
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: true,
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    this.targetGroup = challengeRoute(this, deps.route, deployment.service).targetGroup;
    challengeScaling(this, deployment.service, this.targetGroup);
  }
}
