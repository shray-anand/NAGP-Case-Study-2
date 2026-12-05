// The token signing key pair, made inside the account by a custom resource (D32, R8, data-model.md
// section 11): the private key stays in its secret; only the public key leaves, as configuration (D5).
import { CustomResource, Duration, RemovalPolicy } from 'aws-cdk-lib';
import { PolicyStatement } from 'aws-cdk-lib/aws-iam';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Secret } from 'aws-cdk-lib/aws-secretsmanager';
import { Provider } from 'aws-cdk-lib/custom-resources';
import { Construct } from 'constructs';
import { ProvisioningFunction } from '../../building-blocks/provisioning-function.ts';
import type { LambdaRuntimeName } from '../../config/settings.ts';

/** The handler's source, relative to the repository root. */
export const SIGNING_KEY_HANDLER = 'infra/aws/src/handlers/signing-key-pair.ts';

/** The private key's secret and the public key. */
export class SigningKeyPair extends Construct {
  /** The PKCS#8 private key, read only by Identity (`Auth__PrivateKeyPem`). */
  readonly secret: Secret;
  /** The SPKI public key, every public service's `Auth__PublicKeyPem`. */
  readonly publicKeyPem: string;

  /** Creates the secret with a random placeholder, then the custom resource that fills it once. */
  constructor(scope: Construct, id: string, runtime: LambdaRuntimeName) {
    super(scope, id);
    this.secret = new Secret(this, 'PrivateKey', {
      description: 'TeamPulse token signing key (RSA 2048, PKCS#8 PEM)',
      // A placeholder, so no template holds a literal; the handler replaces it with the key (FR-032).
      generateSecretString: { passwordLength: 32, excludePunctuation: true },
      removalPolicy: RemovalPolicy.DESTROY,
    });
    const handler = new ProvisioningFunction(this, 'Handler', {
      entry: SIGNING_KEY_HANDLER,
      handler: 'handler',
      runtime,
      timeout: Duration.seconds(30),
      statements: [
        new PolicyStatement({
          actions: ['secretsmanager:GetSecretValue', 'secretsmanager:PutSecretValue'],
          resources: [this.secret.secretArn],
        }),
      ],
    });
    const provider = new Provider(this, 'Provider', {
      onEventHandler: handler.function,
      logGroup: new LogGroup(this, 'ProviderLogs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY }),
    });
    const resource = new CustomResource(this, 'Resource', {
      serviceToken: provider.serviceToken,
      resourceType: 'Custom::SigningKeyPair',
      properties: { SecretArn: this.secret.secretArn },
    });
    this.publicKeyPem = resource.getAttString('PublicKeyPem');
  }
}
