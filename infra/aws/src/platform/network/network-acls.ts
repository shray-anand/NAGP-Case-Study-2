// The network ACLs of data-model.md section 4.3 (system design 9.2, R4): `nacl-data` on the data
// subnets in both variants, `nacl-app` on the app subnets in the assignment variant only (D13).
import {
  AclCidr,
  AclTraffic,
  Action,
  NetworkAcl,
  TrafficDirection,
  type IVpc,
  type SubnetSelection,
} from 'aws-cdk-lib/aws-ec2';
import { Construct } from 'constructs';
import type { Egress } from '../../config/settings.ts';
import { SERVICE_PORT } from '../../config/names.ts';

/** The public and app subnets, which the ALB reaches the tasks from (`10.0.0.0/22`). */
export const PUBLIC_AND_APP_CIDR = '10.0.0.0/22';

/** The app subnets, the only peers of the data subnets (`10.0.2.0/23`). */
export const APP_CIDR = '10.0.2.0/23';

/** The ACLs that back the security groups at the subnet boundary (FR-012). */
export class NetworkAcls extends Construct {
  /** `nacl-data`, on both data subnets. */
  readonly data: NetworkAcl;
  /** `nacl-app`, on both app subnets; undefined in the production variant, which keeps the default. */
  readonly app: NetworkAcl | undefined;

  /** Creates the ACLs for the given variant and associates them with their subnets. */
  constructor(scope: Construct, id: string, vpc: IVpc, subnets: { app: SubnetSelection; data: SubnetSelection }, egress: Egress) {
    super(scope, id);

    this.data = new NetworkAcl(this, 'Data', { vpc, subnetSelection: subnets.data, networkAclName: 'nacl-data' });
    this.data.addEntry('PostgresFromApp', {
      ruleNumber: 100,
      direction: TrafficDirection.INGRESS,
      cidr: AclCidr.ipv4(APP_CIDR),
      traffic: AclTraffic.tcpPort(5432),
      ruleAction: Action.ALLOW,
    });
    // NACLs are stateless: return traffic to the tasks' ephemeral ports.
    this.data.addEntry('ReturnToApp', {
      ruleNumber: 100,
      direction: TrafficDirection.EGRESS,
      cidr: AclCidr.ipv4(APP_CIDR),
      traffic: AclTraffic.tcpPortRange(1024, 65535),
      ruleAction: Action.ALLOW,
    });

    if (egress === 'nat-gateway') {
      this.app = undefined;
      return;
    }
    this.app = new NetworkAcl(this, 'App', { vpc, subnetSelection: subnets.app, networkAclName: 'nacl-app' });
    this.app.addEntry('ServiceFromVpc', {
      ruleNumber: 100,
      direction: TrafficDirection.INGRESS,
      cidr: AclCidr.ipv4(PUBLIC_AND_APP_CIDR),
      traffic: AclTraffic.tcpPort(SERVICE_PORT),
      ruleAction: Action.ALLOW,
    });
    // Tasks have public addresses in this variant: nothing outside the VPC reaches 8080 (SC-005).
    this.app.addEntry('ServiceFromInternet', {
      ruleNumber: 110,
      direction: TrafficDirection.INGRESS,
      cidr: AclCidr.anyIpv4(),
      traffic: AclTraffic.tcpPort(SERVICE_PORT),
      ruleAction: Action.DENY,
    });
    // NACLs are stateless: return traffic from AWS APIs, ECR and RDS.
    this.app.addEntry('ReturnTraffic', {
      ruleNumber: 120,
      direction: TrafficDirection.INGRESS,
      cidr: AclCidr.anyIpv4(),
      traffic: AclTraffic.tcpPortRange(1024, 65535),
      ruleAction: Action.ALLOW,
    });
    this.app.addEntry('AllOut', {
      ruleNumber: 100,
      direction: TrafficDirection.EGRESS,
      cidr: AclCidr.anyIpv4(),
      traffic: AclTraffic.allTraffic(),
      ruleAction: Action.ALLOW,
    });
  }
}
