// The RDS PostgreSQL instance (R7, data-model.md section 5 RDS master row): 18.6 for parity with the
// local image, db.t4g.micro, encrypted, single-AZ, in the data subnets, TLS forced, no final snapshot.
import { Duration, RemovalPolicy } from 'aws-cdk-lib';
import { InstanceClass, InstanceSize, InstanceType, type ISecurityGroup, type IVpc, type SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import {
  Credentials,
  DatabaseInstance,
  DatabaseInstanceEngine,
  ParameterGroup,
  PostgresEngineVersion,
  StorageType,
} from 'aws-cdk-lib/aws-rds';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import { Construct } from 'constructs';

/** The master user, whose password only `db-bootstrap` sees (D31). */
export const MASTER_USERNAME = 'teampulse_admin';

/** The engine: the local `postgres:18.6` image's version (Principle V). */
export const POSTGRES_VERSION = PostgresEngineVersion.of('18.6', '18');

/** Where the database is placed. */
export interface DatabaseProps {
  /** The VPC. */
  readonly vpc: IVpc;
  /** The data subnets, which have no route out. */
  readonly subnets: SubnetSelection;
  /** `db-sg`. */
  readonly securityGroup: ISecurityGroup;
}

/** The one RDS instance that hosts the four service databases. */
export class Database extends Construct {
  /** The instance. */
  readonly instance: DatabaseInstance;
  /** The master user's generated secret. */
  readonly masterSecret: ISecret;

  /** Creates the instance and its parameter group. */
  constructor(scope: Construct, id: string, props: DatabaseProps) {
    super(scope, id);
    const engine = DatabaseInstanceEngine.postgres({ version: POSTGRES_VERSION });
    const parameterGroup = new ParameterGroup(this, 'Parameters', {
      engine,
      description: 'TeamPulse: TLS required (R7)',
      parameters: { 'rds.force_ssl': '1' },
      removalPolicy: RemovalPolicy.DESTROY,
    });
    this.instance = new DatabaseInstance(this, 'Instance', {
      engine,
      instanceType: InstanceType.of(InstanceClass.T4G, InstanceSize.MICRO),
      allocatedStorage: 20,
      storageType: StorageType.GP3,
      storageEncrypted: true,
      multiAz: false,
      publiclyAccessible: false,
      vpc: props.vpc,
      vpcSubnets: props.subnets,
      securityGroups: [props.securityGroup],
      parameterGroup,
      credentials: Credentials.fromGeneratedSecret(MASTER_USERNAME),
      backupRetention: Duration.days(1),
      deleteAutomatedBackups: true,
      autoMinorVersionUpgrade: false,
      deletionProtection: false,
      // FR-004: no final snapshot; teardown leaves nothing billable.
      removalPolicy: RemovalPolicy.DESTROY,
    });
    this.masterSecret = this.instance.secret!;
  }
}
