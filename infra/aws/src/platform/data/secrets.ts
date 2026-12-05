// The secrets generated in the account at first deployment (D32, R8, data-model.md section 5): one per
// service database, the initial administrator and the origin header. Each is exposed on its own.
import { RemovalPolicy } from 'aws-cdk-lib';
import { Secret } from 'aws-cdk-lib/aws-secretsmanager';
import { Construct } from 'constructs';
import { DATABASE_SERVICES, type DatabaseService } from '../../config/names.ts';

/** 32 alphanumeric characters, every class present (Identity accepts 12 to 128). */
const PASSWORD = { passwordLength: 32, excludePunctuation: true, includeSpace: false, requireEachIncludedType: true };

/** The generated secrets other than the RDS master and the signing key. */
export class DataSecrets extends Construct {
  /** `{"username":"<service>_svc","password":…}` for each database service. */
  readonly database: Readonly<Record<DatabaseService, Secret>>;
  /** The initial administrator's password (FR-035). */
  readonly initialAdmin: Secret;
  /** The `X-Origin-Verify` value CloudFront sends and the ALB requires (D3). */
  readonly originHeader: Secret;

  /** Creates the secrets; their values are generated once and survive every redeploy (FR-034). */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    const database: Partial<Record<DatabaseService, Secret>> = {};
    for (const service of DATABASE_SERVICES) {
      database[service] = new Secret(this, `${service}Database`, {
        description: `TeamPulse ${service} database login (${service}_svc)`,
        generateSecretString: {
          ...PASSWORD,
          secretStringTemplate: JSON.stringify({ username: `${service}_svc` }),
          generateStringKey: 'password',
        },
        removalPolicy: RemovalPolicy.DESTROY,
      });
    }
    this.database = database as Record<DatabaseService, Secret>;
    this.initialAdmin = new Secret(this, 'InitialAdmin', {
      description: 'TeamPulse initial administrator password (admin@teampulse.local)',
      generateSecretString: PASSWORD,
      removalPolicy: RemovalPolicy.DESTROY,
    });
    this.originHeader = new Secret(this, 'OriginHeader', {
      description: 'TeamPulse X-Origin-Verify header value (CloudFront to the ALB)',
      generateSecretString: PASSWORD,
      removalPolicy: RemovalPolicy.DESTROY,
    });
  }
}
