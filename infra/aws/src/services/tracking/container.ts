// Event Tracking's container configuration (data-model.md section 6.1 Tracking column, section 6.2)
// and its Service Connect client, which resolves `habit` (D2, FR-021).
import type { ServiceConnectProps, Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import type { Construct } from 'constructs';
import {
  authEnvironment,
  baseEnvironment,
  databaseEnvironment,
  databasePasswordSecret,
} from '../shared-environment.ts';
import type { TrackingDependencies } from './dependencies.ts';

/** Habit's address through Service Connect, the same as locally (FR-021). */
export const HABIT_API_BASE_URL = 'http://habit:8080';

/** Event Tracking's plain settings. */
export function trackingEnvironment(scope: Construct, deps: TrackingDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    ...databaseEnvironment('tracking', deps.databaseEndpoint),
    Events__BusName: deps.bus.eventBusName,
    HabitApi__BaseUrl: HABIT_API_BASE_URL,
    Streaks__TableName: deps.streaksTable.tableName,
  };
}

/** Event Tracking's only secret, its database password. */
export function trackingSecrets(deps: TrackingDependencies): Record<string, EcsSecret> {
  return databasePasswordSecret(deps.databaseSecret);
}

/** Event Tracking as a Service Connect client only. */
export function trackingServiceConnect(namespace: INamespace): ServiceConnectProps {
  return { namespace: namespace.namespaceArn };
}
