// The shape every service class exposes to the monitoring stack (R18, Liskov substitution): its ECS
// service, its log group and, for the five public services, its target group.
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ILogGroup } from 'aws-cdk-lib/aws-logs';

/** A deployed TeamPulse microservice, as the alarms and the dashboard see it (R12). */
export interface TeamPulseService {
  /** The service's name, `identity` … `notification`. */
  readonly name: string;
  /** The ECS service. */
  readonly service: FargateService;
  /** `/teampulse/services/<name>`, which its containers write to. */
  readonly logGroup: ILogGroup;
  /** The ALB target group; undefined for the worker, which has no route. */
  readonly targetGroup: ApplicationTargetGroup | undefined;
}
