// Challenge built alone (FR-018, FR-021, FR-053, D23, data-model.md sections 6, 8 and 13, T031).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { ChallengeService } from '../../src/services/challenge/challenge-service.ts';
import {
  AUTH_ENVIRONMENT, BASE_ENVIRONMENT, BUS_ARN, CPU_AND_REQUESTS, DATABASE_ENDPOINT, PUBLIC_KEY, assertDeployment,
  assertEnvironment, assertExecutionRole, assertRoute, assertSecrets, buildAlone, databaseEnvironment, declaredDependencies,
  scalingSignals, secretArn, tableArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

let built: BuiltAlone;

before(() => {
  built = buildAlone('challenge', (s) => {
    new ChallengeService(s.stack, 'Challenge', {
      runtime: s.runtime('challenge'),
      route: s.route,
      databaseEndpoint: DATABASE_ENDPOINT,
      databaseSecret: s.secret('challenge-db'),
      publicSigningKey: PUBLIC_KEY,
      bus: s.bus,
      progressTable: s.table('challenge-progress'),
    });
  });
});

describe('Challenge alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'challenge'));

  it('has the environment of section 6.1', () => {
    assertEnvironment(built, {
      ...BASE_ENVIRONMENT,
      ...AUTH_ENVIRONMENT,
      ...databaseEnvironment('challenge'),
      Events__BusName: 'teampulse',
      Progress__TableName: 'challenge-progress',
    });
  });

  it('gets only its database password as a secret', () => {
    assertSecrets(built, { Database__Password: `${secretArn('challenge-db')}:password::` });
    assertExecutionRole(built, 'challenge', ['challenge-db']);
  });

  it('puts events and reads challenge-progress, nothing else (section 8)', () => {
    assert.deepEqual(taskGrants(built), [
      `dynamodb:GetItem,dynamodb:Query -> ${tableArn('challenge-progress')}`,
      `events:PutEvents -> ${BUS_ARN}`,
    ]);
  });

  it('routes /api/challenges and /api/challenges/* at priority 40', () => assertRoute(built, ['/api/challenges', '/api/challenges/*'], 40));

  it('scales on CPU and requests, without Service Connect', () => {
    assert.deepEqual(scalingSignals(built), CPU_AND_REQUESTS);
    assert.equal(built.service.ServiceConnectConfiguration, undefined);
  });

  it('takes only ChallengeDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('challenge', 'challenge-service.ts'), {
      interfaceName: 'ChallengeDependencies',
      keys: ['bus', 'databaseEndpoint', 'databaseSecret', 'progressTable', 'publicSigningKey', 'route', 'runtime'],
      constructorType: 'ChallengeDependencies',
    });
  });
});
