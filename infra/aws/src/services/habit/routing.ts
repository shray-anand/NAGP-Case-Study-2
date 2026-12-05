// Habit's route on the ALB: `/api/habits` and `/api/habits/*`, priority 20 (data-model.md section 6, R5).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import type { PublicApiRoute } from '../service-runtime.ts';

/** The listener rule's priority (data-model.md section 6, Rule priority column). */
export const HABIT_RULE_PRIORITY = 20;

/** The path prefixes Habit serves; the bare prefix too, as the local gateway's exact match. */
export const HABIT_PATHS = ['/api/habits', '/api/habits/*'] as const;

/** Adds Habit's target group and listener rule. */
export function habitRoute(scope: Construct, route: PublicApiRoute, service: FargateService): LoadBalancerRoute {
  return new LoadBalancerRoute(scope, 'Route', {
    route,
    vpc: service.cluster.vpc,
    service,
    priority: HABIT_RULE_PRIORITY,
    pathPatterns: HABIT_PATHS,
  });
}
