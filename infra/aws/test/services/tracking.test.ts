// Event Tracking built alone (FR-018, FR-021, FR-053, D2, D9, data-model.md sections 6, 8 and 13, T030).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { TrackingService } from '../../src/services/tracking/tracking-service.ts';
import {
  AUTH_ENVIRONMENT, BASE_ENVIRONMENT, BUS_ARN, CPU_AND_REQUESTS, DATABASE_ENDPOINT, PUBLIC_KEY, assertDeployment,
  assertEnvironment, assertExecutionRole, assertRoute, assertSecrets, buildAlone, databaseEnvironment, declaredDependencies,
  scalingSignals, secretArn, tableArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

let built: BuiltAlone;

before(() => {
  built = buildAlone('tracking', (s) => {
    new TrackingService(s.stack, 'Tracking', {
      runtime: s.runtime('tracking'),
      route: s.route,
      databaseEndpoint: DATABASE_ENDPOINT,
      databaseSecret: s.secret('tracking-db'),
      publicSigningKey: PUBLIC_KEY,
      bus: s.bus,
      streaksTable: s.table('tracking-streaks'),
      serviceConnectNamespace: s.namespace,
    });
  });
});

describe('Event Tracking alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'tracking'));

  it('has the environment of section 6.1, Habit reached through Service Connect', () => {
    assertEnvironment(built, {
      ...BASE_ENVIRONMENT,
      ...AUTH_ENVIRONMENT,
      ...databaseEnvironment('tracking'),
      Events__BusName: 'teampulse',
      HabitApi__BaseUrl: 'http://habit:8080',
      Streaks__TableName: 'tracking-streaks',
    });
  });

  it('gets only its database password as a secret', () => {
    assertSecrets(built, { Database__Password: `${secretArn('tracking-db')}:password::` });
    assertExecutionRole(built, 'tracking', ['tracking-db']);
  });

  it('puts events and reads tracking-streaks, nothing else (section 8)', () => {
    assert.deepEqual(taskGrants(built), [
      `dynamodb:GetItem,dynamodb:Query -> ${tableArn('tracking-streaks')}`,
      `events:PutEvents -> ${BUS_ARN}`,
    ]);
  });

  it('routes /api/tracking/* at priority 30', () => assertRoute(built, ['/api/tracking/*'], 30));

  it('is a Service Connect client and scales on CPU and requests', () => {
    const connect = built.service.ServiceConnectConfiguration as { Enabled: boolean; Services?: unknown };
    assert.equal(connect.Enabled, true);
    assert.equal(connect.Services, undefined);
    assert.deepEqual(scalingSignals(built), CPU_AND_REQUESTS);
  });

  it('takes only TrackingDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('tracking', 'tracking-service.ts'), {
      interfaceName: 'TrackingDependencies',
      keys: ['bus', 'databaseEndpoint', 'databaseSecret', 'publicSigningKey', 'route', 'runtime', 'serviceConnectNamespace', 'streaksTable'],
      constructorType: 'TrackingDependencies',
    });
  });
});
