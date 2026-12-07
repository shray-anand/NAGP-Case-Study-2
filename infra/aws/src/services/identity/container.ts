// Identity's container configuration (data-model.md section 6.1 Identity column, section 6.2, FR-022).
import { Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import type { Edge } from '../../config/settings.ts';
import {
  authEnvironment,
  baseEnvironment,
  databaseEnvironment,
  databasePasswordSecret,
} from '../shared-environment.ts';
import type { IdentityDependencies } from './dependencies.ts';

/**
 * `SignIn__TrustedProxyHops` by edge (specs/002-identity research R7, D36): the sign-in throttle keys on
 * the entry that many places from the right of `X-Forwarded-For`, the caller's own address.
 */
export const TRUSTED_PROXY_HOPS: Readonly<Record<Edge, number>> = { alb: 1, cloudfront: 2 };

/** Identity's plain settings. */
export function identityEnvironment(scope: Construct, deps: IdentityDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    ...databaseEnvironment('identity', deps.databaseEndpoint),
    SignIn__TrustedProxyHops: String(deps.trustedProxyHops),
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
