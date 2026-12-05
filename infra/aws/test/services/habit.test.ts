// Habit built alone (FR-018, FR-021, FR-053, D2, data-model.md sections 6, 8 and 13, T029).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { HabitService } from '../../src/services/habit/habit-service.ts';
import {
  AUTH_ENVIRONMENT, BASE_ENVIRONMENT, BUS_ARN, CPU_AND_REQUESTS, DATABASE_ENDPOINT, PUBLIC_KEY, assertDeployment,
  assertEnvironment, assertExecutionRole, assertRoute, assertSecrets, buildAlone, databaseEnvironment, declaredDependencies,
  scalingSignals, secretArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

let built: BuiltAlone;

before(() => {
  built = buildAlone('habit', (s) => {
    new HabitService(s.stack, 'Habit', {
      runtime: s.runtime('habit'),
      route: s.route,
      databaseEndpoint: DATABASE_ENDPOINT,
      databaseSecret: s.secret('habit-db'),
      publicSigningKey: PUBLIC_KEY,
      bus: s.bus,
      serviceConnectNamespace: s.namespace,
    });
  });
});

describe('Habit alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'habit'));

  it('has the environment of section 6.1', () => {
    assertEnvironment(built, { ...BASE_ENVIRONMENT, ...AUTH_ENVIRONMENT, ...databaseEnvironment('habit'), Events__BusName: 'teampulse' });
  });

  it('gets only its database password as a secret', () => {
    assertSecrets(built, { Database__Password: `${secretArn('habit-db')}:password::` });
    assertExecutionRole(built, 'habit', ['habit-db']);
  });

  it('may only put events on the bus (section 8)', () => {
    assert.deepEqual(taskGrants(built), [`events:PutEvents -> ${BUS_ARN}`]);
  });

  it('routes /api/habits and /api/habits/* at priority 20', () => assertRoute(built, ['/api/habits', '/api/habits/*'], 20));

  it('serves habit:8080 through Service Connect and scales on CPU and requests', () => {
    const connect = built.service.ServiceConnectConfiguration as { Enabled: boolean; Services: Record<string, unknown>[] };
    assert.equal(connect.Enabled, true);
    assert.deepEqual(connect.Services, [{ ClientAliases: [{ DnsName: 'habit', Port: 8080 }], DiscoveryName: 'habit', PortName: 'http' }]);
    assert.deepEqual(scalingSignals(built), CPU_AND_REQUESTS);
  });

  it('takes only HabitDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('habit', 'habit-service.ts'), {
      interfaceName: 'HabitDependencies',
      keys: ['bus', 'databaseEndpoint', 'databaseSecret', 'publicSigningKey', 'route', 'runtime', 'serviceConnectNamespace'],
      constructorType: 'HabitDependencies',
    });
  });
});
