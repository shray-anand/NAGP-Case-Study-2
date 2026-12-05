// Habit's container configuration (data-model.md section 6.1 Habit column, section 6.2) and its
// Service Connect server, `habit:8080`, which Event Tracking calls (D2, FR-021).
import type { ServiceConnectProps, Secret as EcsSecret } from 'aws-cdk-lib/aws-ecs';
import type { INamespace } from 'aws-cdk-lib/aws-servicediscovery';
import type { Construct } from 'constructs';
import { PORT_MAPPING_NAME } from '../../building-blocks/fargate-service.ts';
import { SERVICE_PORT } from '../../config/names.ts';
import {
  authEnvironment,
  baseEnvironment,
  databaseEnvironment,
  databasePasswordSecret,
} from '../shared-environment.ts';
import type { HabitDependencies } from './dependencies.ts';

/** The name other tasks reach Habit by, as locally (`HabitApi__BaseUrl=http://habit:8080`). */
export const HABIT_DNS_NAME = 'habit';

/** Habit's plain settings. */
export function habitEnvironment(scope: Construct, deps: HabitDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    ...databaseEnvironment('habit', deps.databaseEndpoint),
    Events__BusName: deps.bus.eventBusName,
  };
}

/** Habit's only secret, its database password. */
export function habitSecrets(deps: HabitDependencies): Record<string, EcsSecret> {
  return databasePasswordSecret(deps.databaseSecret);
}

/** Habit as a Service Connect server on `habit:8080`. */
export function habitServiceConnect(namespace: INamespace): ServiceConnectProps {
  return {
    namespace: namespace.namespaceArn,
    services: [
      { portMappingName: PORT_MAPPING_NAME, discoveryName: HABIT_DNS_NAME, dnsName: HABIT_DNS_NAME, port: SERVICE_PORT },
    ],
  };
}
