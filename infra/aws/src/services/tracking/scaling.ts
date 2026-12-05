// Event Tracking's scaling: 1 to 2 tasks on CPU and on requests per target (R6).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { Construct } from 'constructs';
import { ServiceScaling } from '../../building-blocks/service-scaling.ts';

/** Scales Event Tracking on CPU and on requests. */
export function trackingScaling(scope: Construct, service: FargateService, targetGroup: ApplicationTargetGroup): ServiceScaling {
  return new ServiceScaling(scope, 'Scaling', service, targetGroup);
}
