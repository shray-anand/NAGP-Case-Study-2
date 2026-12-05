// Insight's route on the ALB: `/api/insights/*`, priority 50 (data-model.md section 6, R5).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import type { PublicApiRoute } from '../service-runtime.ts';

/** The listener rule's priority (data-model.md section 6, Rule priority column). */
export const INSIGHT_RULE_PRIORITY = 50;

/** The path prefixes Insight serves. */
export const INSIGHT_PATHS = ['/api/insights/*'] as const;

/** Adds Insight's target group and listener rule. */
export function insightRoute(scope: Construct, route: PublicApiRoute, service: FargateService): LoadBalancerRoute {
  return new LoadBalancerRoute(scope, 'Route', {
    route,
    vpc: service.cluster.vpc,
    service,
    priority: INSIGHT_RULE_PRIORITY,
    pathPatterns: INSIGHT_PATHS,
  });
}
