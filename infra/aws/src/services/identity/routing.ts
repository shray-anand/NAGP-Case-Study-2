// Identity's route on the ALB: `/api/identity/*`, priority 10 (data-model.md section 6, R5).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import type { PublicApiRoute } from '../service-runtime.ts';

/** The listener rule's priority (data-model.md section 6, Rule priority column). */
export const IDENTITY_RULE_PRIORITY = 10;

/** The path prefixes Identity serves, as the local gateway routes them. */
export const IDENTITY_PATHS = ['/api/identity/*'] as const;

/** Adds Identity's target group and listener rule. */
export function identityRoute(scope: Construct, route: PublicApiRoute, service: FargateService): LoadBalancerRoute {
  return new LoadBalancerRoute(scope, 'Route', {
    route,
    vpc: service.cluster.vpc,
    service,
    priority: IDENTITY_RULE_PRIORITY,
    pathPatterns: IDENTITY_PATHS,
  });
}
