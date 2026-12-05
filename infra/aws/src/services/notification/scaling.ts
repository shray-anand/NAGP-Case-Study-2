// The worker's scaling: 1 to 2 tasks on CPU only, since it has no ALB target (R6).
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import { ServiceScaling } from '../../building-blocks/service-scaling.ts';

/** Scales the worker on CPU. */
export function notificationScaling(scope: Construct, service: FargateService): ServiceScaling {
  return new ServiceScaling(scope, 'Scaling', service);
}
