// The Network stack (D30): the VPC, gateway endpoints, NACLs and security groups of system design 9.2.
// It only composes the platform/network files.
import { Stack, type StackProps } from 'aws-cdk-lib';
import type { ISecurityGroup, IVpc, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import type { Construct } from 'constructs';
import type { Edge, Egress } from '../config/settings.ts';
import { CloudFrontPrefixList } from '../platform/network/cloudfront-prefix-list.ts';
import { GatewayEndpoints } from '../platform/network/gateway-endpoints.ts';
import { NetworkAcls } from '../platform/network/network-acls.ts';
import { SecurityGroups } from '../platform/network/security-groups.ts';
import { TeamPulseVpc } from '../platform/network/vpc.ts';

/** The Network stack's settings. */
export interface NetworkStackProps extends StackProps {
  /** The D13 variant (FR-006). */
  readonly egress: Egress;
  /** The edge variant: the CloudFront prefix list is looked up only for `cloudfront` (D36). */
  readonly edge: Edge;
}

/** `TeamPulse-Network`: what the other stacks place their resources in. */
export class NetworkStack extends Stack {
  /** The VPC. */
  readonly vpc: IVpc;
  /** The public subnets (the ALB). */
  readonly publicSubnets: SubnetSelection;
  /** The app subnets (the ECS tasks). */
  readonly appSubnets: SubnetSelection;
  /** The data subnets (RDS). */
  readonly dataSubnets: SubnetSelection;
  /** `alb-sg`. */
  readonly albSecurityGroup: ISecurityGroup;
  /** `svc-sg`. */
  readonly servicesSecurityGroup: ISecurityGroup;
  /** `db-sg`. */
  readonly databaseSecurityGroup: ISecurityGroup;
  /** The S3 gateway endpoint's ID, the only way the site proxy reads the bucket (D36). */
  readonly s3EndpointId: string;

  /** Composes the network for the given variant. */
  constructor(scope: Construct, id: string, props: NetworkStackProps) {
    super(scope, id, props);
    const network = new TeamPulseVpc(this, 'Network', props.egress);
    this.vpc = network.vpc;
    this.publicSubnets = network.publicSubnets;
    this.appSubnets = network.appSubnets;
    this.dataSubnets = network.dataSubnets;

    const endpoints = new GatewayEndpoints(this, 'GatewayEndpoints', network.vpc, network.appSubnets);
    this.s3EndpointId = endpoints.s3.vpcEndpointId;
    new NetworkAcls(this, 'NetworkAcls', network.vpc, { app: network.appSubnets, data: network.dataSubnets }, props.egress);

    const prefixListId =
      props.edge === 'cloudfront' ? new CloudFrontPrefixList(this, 'CloudFrontPrefixList').prefixListId : undefined;
    const groups = new SecurityGroups(this, 'SecurityGroups', network.vpc, prefixListId);
    this.albSecurityGroup = groups.alb;
    this.servicesSecurityGroup = groups.services;
    this.databaseSecurityGroup = groups.database;
  }
}
