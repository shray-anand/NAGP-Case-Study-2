// The ECS cluster `teampulse` and its Service Connect namespace `teampulse.local` (R6, D2). Container
// Insights stays off: it is billed per metric (plan, Constraints).
import { ContainerInsights, Cluster } from 'aws-cdk-lib/aws-ecs';
import type { IVpc } from 'aws-cdk-lib/aws-ec2';
import { NamespaceType, type INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import { Construct } from 'constructs';
import { CLUSTER_NAME, SERVICE_CONNECT_NAMESPACE } from '../../config/names.ts';

/** The cluster every service and the bootstrap task run in. */
export class TeamPulseCluster extends Construct {
  /** The cluster. */
  readonly cluster: Cluster;
  /** The Cloud Map HTTP namespace Service Connect uses. */
  readonly namespace: INamespace;

  /** Creates the cluster and its namespace. */
  constructor(scope: Construct, id: string, vpc: IVpc) {
    super(scope, id);
    this.cluster = new Cluster(this, 'Cluster', {
      clusterName: CLUSTER_NAME,
      vpc,
      containerInsightsV2: ContainerInsights.DISABLED,
    });
    this.namespace = this.cluster.addDefaultCloudMapNamespace({
      name: SERVICE_CONNECT_NAMESPACE,
      type: NamespaceType.HTTP,
      useForServiceConnect: true,
    });
  }
}
