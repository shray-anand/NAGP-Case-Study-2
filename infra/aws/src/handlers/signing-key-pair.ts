// The SigningKeyPair custom resource's handler (D32, R8, data-model.md section 11): makes the RSA 2048
// token signing key inside the account, keeps the private key in its secret, returns the public key.
import { createPrivateKey, createPublicKey, generateKeyPairSync, type KeyObject } from 'node:crypto';
import { GetSecretValueCommand, PutSecretValueCommand, SecretsManagerClient } from '@aws-sdk/client-secrets-manager';

/** The part of a CloudFormation custom-resource event this handler reads. */
export interface SigningKeyPairEvent {
  /** `Create`, `Update` or `Delete`. */
  readonly RequestType: 'Create' | 'Update' | 'Delete';
  /** The resource's physical ID on Update and Delete. */
  readonly PhysicalResourceId?: string;
  /** The properties the stack passes: the secret's ARN. */
  readonly ResourceProperties: { readonly SecretArn: string };
}

/** What the Provider framework returns to CloudFormation; `Data` holds only the public key. */
export interface SigningKeyPairResult {
  /** The secret's ARN, stable across updates. */
  readonly PhysicalResourceId: string;
  /** `PublicKeyPem`, an SPKI PEM; absent on Delete. */
  readonly Data?: { readonly PublicKeyPem: string };
}

/** The part of the Secrets Manager client the handler uses, so tests can pass a stand-in. */
export type SecretsClient = Pick<SecretsManagerClient, 'send'>;

/**
 * The Lambda entry point. It takes only the event: Lambda passes its context object as the second
 * argument, so a client parameter here would receive the context instead of a client.
 */
export async function handler(event: SigningKeyPairEvent): Promise<SigningKeyPairResult> {
  return provisionSigningKey(event, new SecretsManagerClient({}));
}

/**
 * Create: generates the pair and stores the PKCS#8 private key, unless the secret already holds one
 * (a retried Create). Update: derives the public key from the stored key. Delete: nothing. Never logs a key.
 */
export async function provisionSigningKey(event: SigningKeyPairEvent, client: SecretsClient): Promise<SigningKeyPairResult> {
  const secretArn = event.ResourceProperties.SecretArn;
  if (event.RequestType === 'Delete') {
    return { PhysicalResourceId: event.PhysicalResourceId ?? secretArn };
  }

  const stored = (await client.send(new GetSecretValueCommand({ SecretId: secretArn }))).SecretString ?? '';
  let privateKey = stored;
  if (parsePrivateKey(stored) === undefined) {
    // The stack creates the secret with a random placeholder; replace it with a real key once.
    privateKey = generateKeyPairSync('rsa', {
      modulusLength: 2048,
      privateKeyEncoding: { type: 'pkcs8', format: 'pem' },
      publicKeyEncoding: { type: 'spki', format: 'pem' },
    }).privateKey;
    await client.send(new PutSecretValueCommand({ SecretId: secretArn, SecretString: privateKey }));
  }

  const publicKey = createPublicKey(privateKey).export({ type: 'spki', format: 'pem' }).toString();
  return { PhysicalResourceId: secretArn, Data: { PublicKeyPem: publicKey } };
}

/** The stored key, or undefined when the secret still holds the stack's random placeholder. */
function parsePrivateKey(value: string): KeyObject | undefined {
  try {
    return createPrivateKey(value);
  } catch {
    return undefined;
  }
}
