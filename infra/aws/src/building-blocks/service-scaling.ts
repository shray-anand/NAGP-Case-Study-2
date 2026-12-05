// A service's scaling (R6): 1 to 2 tasks, on CPU at 70%, and for services behind the ALB also on
// 600 requests a minute per target.
import type { FargateService } from 'aws-cdk-lib/aws-ecs';
import type { ApplicationTargetGroup } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import { Construct } from 'constructs';

/** The scaling limits and targets of system design 9.2. */
export const SCALING = { minTasks: 1, maxTasks: 2, cpuPercent: 70, requestsPerTargetPerMinute: 600 } as const;

/** Target tracking for one service. */
export class ServiceScaling extends Construct {
  /** Scales `service` on CPU, and on requests when `targetGroup` is given. */
  constructor(scope: Construct, id: string, service: FargateService, targetGroup?: ApplicationTargetGroup) {
    super(scope, id);
    const scaling = service.autoScaleTaskCount({ minCapacity: SCALING.minTasks, maxCapacity: SCALING.maxTasks });
    scaling.scaleOnCpuUtilization('Cpu', { targetUtilizationPercent: SCALING.cpuPercent });
    if (targetGroup !== undefined) {
      scaling.scaleOnRequestCount('Requests', {
        requestsPerTarget: SCALING.requestsPerTargetPerMinute,
        targetGroup,
      });
    }
  }
}
