// The Data stack (D30): RDS, the DynamoDB tables, every generated secret and the signing key pair.
// It only composes the platform/data files.
import { CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { ITable } from 'aws-cdk-lib/aws-dynamodb';
import type { ISecurityGroup, IVpc, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { Construct } from 'constructs';
import type { DatabaseService } from '../config/names.ts';
import type { LambdaRuntimeName } from '../config/settings.ts';
import type { TableEntry } from '../config/shared-files.ts';
import { Database } from '../platform/data/database.ts';
import { DynamoDbTables } from '../platform/data/dynamodb-tables.ts';
import { DataSecrets } from '../platform/data/secrets.ts';
import { SigningKeyPair } from '../platform/data/signing-key-pair.ts';

/** The Data stack's inputs. */
export interface DataStackProps extends StackProps {
  /** The VPC. */
  readonly vpc: IVpc;
  /** The data subnets. */
  readonly dataSubnets: SubnetSelection;
  /** `db-sg`. */
  readonly databaseSecurityGroup: ISecurityGroup;
  /** The entries of `tables.json` (D33). */
  readonly tables: readonly TableEntry[];
  /** The signing key handler's runtime (R1). */
  readonly lambdaRuntime: LambdaRuntimeName;
}

/** `TeamPulse-Data`. */
export class DataStack extends Stack {
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The RDS master secret. */
  readonly masterSecret: ISecret;
  /** Each service's database secret. */
  readonly databaseSecrets: Readonly<Record<DatabaseService, ISecret>>;
  /** The initial administrator's password. */
  readonly initialAdminSecret: ISecret;
  /** The origin header value. */
  readonly originSecret: ISecret;
  /** The private signing key. */
  readonly signingKeySecret: ISecret;
  /** The public signing key. */
  readonly publicSigningKey: string;
  /** The tables. */
  readonly tables: DynamoDbTables;

  /** Composes the data tier, with the outputs of data-model.md section 2. */
  constructor(scope: Construct, id: string, props: DataStackProps) {
    super(scope, id, props);
    const database = new Database(this, 'Database', {
      vpc: props.vpc,
      subnets: props.dataSubnets,
      securityGroup: props.databaseSecurityGroup,
    });
    const secrets = new DataSecrets(this, 'Secrets');
    const signingKey = new SigningKeyPair(this, 'SigningKeyPair', props.lambdaRuntime);
    this.tables = new DynamoDbTables(this, 'Tables', props.tables);

    this.databaseEndpoint = database.instance.dbInstanceEndpointAddress;
    this.masterSecret = database.masterSecret;
    this.databaseSecrets = secrets.database;
    this.initialAdminSecret = secrets.initialAdmin;
    this.originSecret = secrets.originHeader;
    this.signingKeySecret = signingKey.secret;
    this.publicSigningKey = signingKey.publicKeyPem;

    new CfnOutput(this, 'DatabaseEndpoint', { value: this.databaseEndpoint });
    new CfnOutput(this, 'AdminPasswordSecretArn', { value: this.initialAdminSecret.secretArn });
  }

  /** A table by name, as `tables.json` names it. */
  table(name: string): ITable {
    return this.tables.table(name);
  }
}
