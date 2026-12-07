// The Identity service in AWS (FR-018, FR-021): composes its container, roles, route and scaling on
// the shared building blocks. Everything Identity gets comes through IdentityDependencies.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { identityEnvironment, identitySecrets } from './container.ts';
import type { IdentityDependencies } from './dependencies.ts';
import { IdentityPermissions } from './permissions.ts';
import { identityRoute } from './routing.ts';
import { identityScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Identity: sign-in, registration, teams and roles. */
export class IdentityService extends Construct implements TeamPulseService {
  /** `identity`. */
  readonly name = 'identity';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/identity`. */
  readonly logGroup: ILogGroup;
  /** Its ALB target group. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates Identity from its dependencies only. */
  constructor(scope: Construct, id: string, deps: IdentityDependencies) {
    super(scope, id);
    const permissions = new IdentityPermissions(this, 'Permissions');
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: identityEnvironment(this, deps),
      secrets: identitySecrets(deps),
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: true,
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    this.targetGroup = identityRoute(this, deps.route, deployment.service).targetGroup;
    identityScaling(this, deployment.service, this.targetGroup);
  }
}
