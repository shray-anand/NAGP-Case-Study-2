// The S3 and DynamoDB gateway endpoints, routed from the app subnets only (system design 9.2, R4).
// Gateway endpoints are free; interface endpoints are left out for cost (plan, Constraints). The site
// proxy reads the static build through the S3 one (D36).
import { GatewayVpcEndpointAwsService, type IGatewayVpcEndpoint, type IVpc, type SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import { Construct } from 'constructs';

/** Adds the two gateway endpoints to the app subnets' route tables. */
export class GatewayEndpoints extends Construct {
  /** The S3 endpoint, which the static site bucket's policy names when the ALB is the edge (D36). */
  readonly s3: IGatewayVpcEndpoint;

  /** Creates both endpoints on the given subnets. */
  constructor(scope: Construct, id: string, vpc: IVpc, appSubnets: SubnetSelection) {
    super(scope, id);
    this.s3 = vpc.addGatewayEndpoint('S3', { service: GatewayVpcEndpointAwsService.S3, subnets: [appSubnets] });
    vpc.addGatewayEndpoint('DynamoDb', { service: GatewayVpcEndpointAwsService.DYNAMODB, subnets: [appSubnets] });
  }
}
