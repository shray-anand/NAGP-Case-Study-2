// Challenge's route on the ALB: `/api/challenges` and `/api/challenges/*`, priority 40 (data-model.md section 6, R5).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import type { PublicApiRoute } from '../service-runtime.ts';

/** The listener rule's priority (data-model.md section 6, Rule priority column). */
export const CHALLENGE_RULE_PRIORITY = 40;

/** The path prefixes Challenge serves; the bare prefix too, as the local gateway's exact match. */
export const CHALLENGE_PATHS = ['/api/challenges', '/api/challenges/*'] as const;

/** Adds Challenge's target group and listener rule. */
export function challengeRoute(scope: Construct, route: PublicApiRoute, service: FargateService): LoadBalancerRoute {
  return new LoadBalancerRoute(scope, 'Route', {
    route,
    vpc: service.cluster.vpc,
    service,
    priority: CHALLENGE_RULE_PRIORITY,
    pathPatterns: CHALLENGE_PATHS,
  });
}
