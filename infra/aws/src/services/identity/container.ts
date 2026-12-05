// Identity's container configuration (data-model.md section 6.1 Identity column, section 6.2, FR-022).
import { Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import {
  authEnvironment,
  baseEnvironment,
  databaseEnvironment,
  databasePasswordSecret,
} from '../shared-environment.ts';
import type { IdentityDependencies } from './dependencies.ts';

/** Identity's plain settings. */
export function identityEnvironment(scope: Construct, deps: IdentityDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    ...databaseEnvironment('identity', deps.databaseEndpoint),
  };
}

/** Identity's secrets: its database password, the private signing key and the administrator password. */
export function identitySecrets(deps: IdentityDependencies): Record<string, EcsSecret> {
  return {
    ...databasePasswordSecret(deps.databaseSecret),
    Auth__PrivateKeyPem: EcsSecret.fromSecretsManager(deps.signingKeySecret),
    InitialAdmin__Password: EcsSecret.fromSecretsManager(deps.initialAdminSecret),
  };
}
