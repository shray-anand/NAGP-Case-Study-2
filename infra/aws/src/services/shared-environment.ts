// Configuration helpers the service folders share: the settings that are the same for several
// services, under compose.yaml's names (data-model.md sections 6.1 and 6.2, FR-022, Principle V).
import { Stack } from 'aws-cdk-lib';
import { Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { Construct } from 'constructs';
import type { DatabaseService } from '../config/names.ts';

/** The token issuer and audience every public service validates (D5). */
export const AUTH_ISSUER = 'teampulse-identity';

/** The token audience (D5). */
export const AUTH_AUDIENCE = 'teampulse-api';

/** The settings all six services get: the log level and the region the SDK calls go to. */
export function baseEnvironment(scope: Construct): Record<string, string> {
  return { Logging__LogLevel__Default: 'Information', AWS_REGION: Stack.of(scope).region };
}

/** The token validation settings of the five public services; the public key is configuration (D5). */
export function authEnvironment(publicSigningKey: string): Record<string, string> {
  return { Auth__Issuer: AUTH_ISSUER, Auth__Audience: AUTH_AUDIENCE, Auth__PublicKeyPem: publicSigningKey };
}

/** A database service's connection settings; `Database__SslMode` keeps its default, `Require` (R7). */
export function databaseEnvironment(service: DatabaseService, host: string): Record<string, string> {
  return { Database__Host: host, Database__Name: service, Database__Username: `${service}_svc` };
}

/** `Database__Password`, the `password` field of the service's own database secret (D32). */
export function databasePasswordSecret(secret: ISecret): Record<string, EcsSecret> {
  return { Database__Password: EcsSecret.fromSecretsManager(secret, 'password') };
}
