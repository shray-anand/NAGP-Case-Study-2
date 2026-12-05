// The three security groups of system design 9.2 (data-model.md section 4.2, R4): only CloudFront
// reaches the ALB, only the ALB and other tasks reach a task, only tasks reach the database.
import { Peer, Port, SecurityGroup, type IVpc } from 'aws-cdk-lib/aws-ec2';
import { Construct } from 'constructs';
import { SERVICE_PORT } from '../../config/names.ts';

/** `alb-sg`, `svc-sg` and `db-sg`. */
export class SecurityGroups extends Construct {
  /** `alb-sg`: HTTP from CloudFront's origin-facing ranges only. */
  readonly alb: SecurityGroup;
  /** `svc-sg`: 8080 from the ALB and from other tasks. */
  readonly services: SecurityGroup;
  /** `db-sg`: 5432 from the tasks. */
  readonly database: SecurityGroup;

  /** Creates the groups; `cloudFrontPrefixListId` is looked up at deploy time (R4). */
  constructor(scope: Construct, id: string, vpc: IVpc, cloudFrontPrefixListId: string) {
    super(scope, id);
    this.alb = new SecurityGroup(this, 'Alb', {
      vpc,
      description: 'alb-sg: HTTP from CloudFront only (D3)',
      allowAllOutbound: false,
    });
    this.services = new SecurityGroup(this, 'Services', {
      vpc,
      description: 'svc-sg: the ECS tasks',
      allowAllOutbound: true,
    });
    this.database = new SecurityGroup(this, 'Database', {
      vpc,
      description: 'db-sg: RDS, from the tasks only',
      allowAllOutbound: false,
    });

    // D3: CloudFront's ranges only; the prefix list counts as about 55 of the 60 rules allowed.
    this.alb.addIngressRule(Peer.prefixList(cloudFrontPrefixListId), Port.tcp(80), 'CloudFront origin-facing');
    this.alb.addEgressRule(this.services, Port.tcp(SERVICE_PORT), 'To the tasks');
    this.services.addIngressRule(this.alb, Port.tcp(SERVICE_PORT), 'From the ALB');
    this.services.addIngressRule(this.services, Port.tcp(SERVICE_PORT), 'Between tasks (Service Connect)');
    this.database.addIngressRule(this.services, Port.tcp(5432), 'From the tasks');
  }
}
