// Challenge's container configuration (data-model.md section 6.1 Challenge column, section 6.2, FR-022).
import type { Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { Construct } from 'constructs';
import {
  authEnvironment,
  baseEnvironment,
  databaseEnvironment,
  databasePasswordSecret,
} from '../shared-environment.ts';
import type { ChallengeDependencies } from './dependencies.ts';

/** Challenge's plain settings. */
export function challengeEnvironment(scope: Construct, deps: ChallengeDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    ...databaseEnvironment('challenge', deps.databaseEndpoint),
    Events__BusName: deps.bus.eventBusName,
    Progress__TableName: deps.progressTable.tableName,
  };
}

/** Challenge's only secret, its database password. */
export function challengeSecrets(deps: ChallengeDependencies): Record<string, EcsSecret> {
  return databasePasswordSecret(deps.databaseSecret);
}
