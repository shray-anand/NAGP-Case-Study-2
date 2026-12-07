// The Habit service in AWS (FR-018, FR-021): composes its container, roles, route, Service Connect
// server and scaling on the shared building blocks, from HabitDependencies only.
import type { FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import type { TeamPulseService } from '../../building-blocks/teampulse-service.ts';
import { habitEnvironment, habitSecrets, habitServiceConnect } from './container.ts';
import type { HabitDependencies } from './dependencies.ts';
import { HabitPermissions } from './permissions.ts';
import { habitRoute } from './routing.ts';
import { habitScaling } from './scaling.ts';
import { serviceImage } from '../service-runtime.ts';

/** Habit: private and team-shared habits. */
export class HabitService extends Construct implements TeamPulseService {
  /** `habit`. */
  readonly name = 'habit';
  /** The ECS service. */
  readonly service: EcsFargateService;
  /** `/teampulse/services/habit`. */
  readonly logGroup: ILogGroup;
  /** Its ALB target group. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates Habit from its dependencies only. */
  constructor(scope: Construct, id: string, deps: HabitDependencies) {
    super(scope, id);
    const permissions = new HabitPermissions(this, 'Permissions', deps.bus);
    const deployment = new FargateService(this, 'Deployment', {
      name: this.name,
      runtime: deps.runtime,
      image: serviceImage(deps.runtime),
      environment: habitEnvironment(this, deps),
      secrets: habitSecrets(deps),
      executionRole: permissions.roles.executionRole,
      taskRole: permissions.roles.taskRole,
      loadBalanced: true,
      serviceConnect: habitServiceConnect(deps.serviceConnectNamespace),
    });
    this.service = deployment.service;
    this.logGroup = deployment.logGroup;
    this.targetGroup = habitRoute(this, deps.route, deployment.service).targetGroup;
    habitScaling(this, deployment.service, this.targetGroup);
  }
}
