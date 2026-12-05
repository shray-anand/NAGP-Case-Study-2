// The internet-facing ALB in the public subnets (D3, R5): one HTTP listener whose default answer is
// 403, so only the services' rules, which require the origin header, forward anything.
import type { ISecurityGroup, IVpc, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import {
  ApplicationLoadBalancer,
  ApplicationProtocol,
  ListenerAction,
  type ApplicationListener,
} from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import { Construct } from 'constructs';

/** The ALB and its listener. */
export class LoadBalancer extends Construct {
  /** The ALB. */
  readonly loadBalancer: ApplicationLoadBalancer;
  /** The HTTP listener the services' rules attach to. */
  readonly listener: ApplicationListener;

  /** Creates the ALB with `alb-sg` and the listener. */
  constructor(scope: Construct, id: string, vpc: IVpc, subnets: SubnetSelection, securityGroup: ISecurityGroup) {
    super(scope, id);
    this.loadBalancer = new ApplicationLoadBalancer(this, 'Alb', {
      vpc,
      vpcSubnets: subnets,
      internetFacing: true,
      securityGroup,
      dropInvalidHeaderFields: true,
    });
    this.listener = this.loadBalancer.addListener('Http', {
      port: 80,
      protocol: ApplicationProtocol.HTTP,
      // alb-sg admits CloudFront only; the listener mustn't open 0.0.0.0/0 on top (R4).
      open: false,
      defaultAction: ListenerAction.fixedResponse(403, { contentType: 'text/plain', messageBody: 'Forbidden' }),
    });
  }
}
