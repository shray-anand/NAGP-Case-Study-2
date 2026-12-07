// A service's route on the ALB (R5, D3, D36): an IP target group on 8080 health-checked on /health, and
// a listener rule that forwards its paths, only with CloudFront's secret origin header when it is the edge.
import { Duration } from 'aws-cdk-lib';
import type { IVpc } from 'aws-cdk-lib/aws-ec2';
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import {
  ApplicationListenerRule,
  ApplicationProtocol,
  ApplicationTargetGroup,
  ListenerAction,
  ListenerCondition,
  TargetType,
} from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import { Construct } from 'constructs';
import { ORIGIN_HEADER, SERVICE_PORT } from '../config/names.ts';
import type { PublicApiRoute } from '../services/service-runtime.ts';

/** What one route needs. */
export interface LoadBalancerRouteProps {
  /** The listener and, behind CloudFront, the origin secret. */
  readonly route: PublicApiRoute;
  /** The VPC the targets are in. */
  readonly vpc: IVpc;
  /** The service the rule forwards to. */
  readonly service: FargateService;
  /** The rule's priority, from data-model.md section 6 (Rule priority column). */
  readonly priority: number;
  /** The service's path patterns, such as `/api/habits` and `/api/habits/*`. */
  readonly pathPatterns: readonly string[];
}

/** The target group and the listener rule of one public service. */
export class LoadBalancerRoute extends Construct {
  /** The target group, also read by the request-count scaling and the dashboard. */
  readonly targetGroup: ApplicationTargetGroup;

  /** Creates the target group and the rule. */
  constructor(scope: Construct, id: string, props: LoadBalancerRouteProps) {
    super(scope, id);
    this.targetGroup = new ApplicationTargetGroup(this, 'TargetGroup', {
      vpc: props.vpc,
      port: SERVICE_PORT,
      protocol: ApplicationProtocol.HTTP,
      targetType: TargetType.IP,
      targets: [props.service],
      deregistrationDelay: Duration.seconds(10),
      healthCheck: { path: '/health', interval: Duration.seconds(15), healthyThresholdCount: 2 },
    });

    new ApplicationListenerRule(this, 'Rule', {
      listener: props.route.listener,
      priority: props.priority,
      conditions: [
        // R5: a dynamic reference, so no template holds the value. D36: no header when the ALB is the edge.
        ...(props.route.originSecret === undefined
          ? []
          : [ListenerCondition.httpHeader(ORIGIN_HEADER, [props.route.originSecret.secretValue.unsafeUnwrap()])]),
        ListenerCondition.pathPatterns([...props.pathPatterns]),
      ],
      action: ListenerAction.forward([this.targetGroup]),
    });
  }
}
