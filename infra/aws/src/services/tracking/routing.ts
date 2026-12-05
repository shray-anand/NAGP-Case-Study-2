// Event Tracking's route on the ALB: `/api/tracking/*`, priority 30 (data-model.md section 6, R5).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import type { PublicApiRoute } from '../service-runtime.ts';

/** The listener rule's priority (data-model.md section 6, Rule priority column). */
export const TRACKING_RULE_PRIORITY = 30;

/** The path prefixes Event Tracking serves. */
export const TRACKING_PATHS = ['/api/tracking/*'] as const;

/** Adds Event Tracking's target group and listener rule. */
export function trackingRoute(scope: Construct, route: PublicApiRoute, service: FargateService): LoadBalancerRoute {
  return new LoadBalancerRoute(scope, 'Route', {
    route,
    vpc: service.cluster.vpc,
    service,
    priority: TRACKING_RULE_PRIORITY,
    pathPatterns: TRACKING_PATHS,
  });
}
