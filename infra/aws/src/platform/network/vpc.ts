// The VPC and its three subnet tiers in two AZs (system design 9.2, data-model.md section 4.1, R4).
// The app tier's egress is the D13 variant: the Internet Gateway, or one NAT Gateway in production.
import { IpAddresses, SubnetType, Vpc, type SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import { Construct } from 'constructs';
import type { Egress } from '../../config/settings.ts';

/** The subnet group names; the CDK allocates `10.0.0.0/24` … `10.0.5.0/24` in this order (R4). */
export const SUBNET_GROUPS = { public: 'public', app: 'app', data: 'data' } as const;

/** The VPC's address range (data-model.md section 4.1). */
export const VPC_CIDR = '10.0.0.0/16';

/** The VPC with the `public`, `app` and `data` subnet groups. */
export class TeamPulseVpc extends Construct {
  /** The VPC. */
  readonly vpc: Vpc;
  /** The public subnets, which hold the ALB (and the NAT Gateway in production). */
  readonly publicSubnets: SubnetSelection = { subnetGroupName: SUBNET_GROUPS.public };
  /** The app subnets, which hold the ECS tasks. */
  readonly appSubnets: SubnetSelection = { subnetGroupName: SUBNET_GROUPS.app };
  /** The data subnets, which hold RDS and have no route out (FR-009). */
  readonly dataSubnets: SubnetSelection = { subnetGroupName: SUBNET_GROUPS.data };

  /** Creates the VPC for the given egress variant (FR-006). */
  constructor(scope: Construct, id: string, egress: Egress) {
    super(scope, id);
    const production = egress === 'nat-gateway';
    this.vpc = new Vpc(this, 'Vpc', {
      ipAddresses: IpAddresses.cidr(VPC_CIDR),
      maxAzs: 2,
      natGateways: production ? 1 : 0,
      natGatewaySubnets: production ? { subnetGroupName: SUBNET_GROUPS.public } : undefined,
      subnetConfiguration: [
        { name: SUBNET_GROUPS.public, subnetType: SubnetType.PUBLIC, cidrMask: 24 },
        {
          name: SUBNET_GROUPS.app,
          subnetType: production ? SubnetType.PRIVATE_WITH_EGRESS : SubnetType.PUBLIC,
          cidrMask: 24,
          // Only Fargate's assignPublicIp gives a task an address (R4).
          mapPublicIpOnLaunch: production ? undefined : false,
        },
        { name: SUBNET_GROUPS.data, subnetType: SubnetType.PRIVATE_ISOLATED, cidrMask: 24 },
      ],
    });
  }
}
