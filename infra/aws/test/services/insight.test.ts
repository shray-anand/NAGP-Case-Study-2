// Insight built alone (FR-018, FR-053, D25, data-model.md sections 6, 8 and 13, T032).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { InsightService } from '../../src/services/insight/insight-service.ts';
import {
  AUTH_ENVIRONMENT, BASE_ENVIRONMENT, CPU_AND_REQUESTS, PUBLIC_KEY, assertDeployment, assertEnvironment, assertExecutionRole,
  assertRoute, assertSecrets, buildAlone, declaredDependencies, scalingSignals, tableArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

let built: BuiltAlone;

before(() => {
  built = buildAlone('insight', (s) => {
    new InsightService(s.stack, 'Insight', {
      runtime: s.runtime('insight'),
      route: s.route,
      publicSigningKey: PUBLIC_KEY,
      userDailyTable: s.table('insight-user-daily'),
      teamDailyTable: s.table('insight-team-daily'),
    });
  });
});

describe('Insight alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'insight'));

  it('has the environment of section 6.1', () => {
    assertEnvironment(built, {
      ...BASE_ENVIRONMENT,
      ...AUTH_ENVIRONMENT,
      UserDaily__TableName: 'insight-user-daily',
      TeamDaily__TableName: 'insight-team-daily',
    });
  });

  it('has no secrets (section 6.2)', () => {
    assertSecrets(built, {});
    assertExecutionRole(built, 'insight', []);
  });

  it('only reads its two tables (section 8)', () => {
    assert.deepEqual(taskGrants(built), [
      `dynamodb:GetItem,dynamodb:Query -> ${tableArn('insight-team-daily')},${tableArn('insight-user-daily')}`,
    ]);
  });

  it('routes /api/insights/* at priority 50', () => assertRoute(built, ['/api/insights/*'], 50));

  it('scales on CPU and requests, without Service Connect', () => {
    assert.deepEqual(scalingSignals(built), CPU_AND_REQUESTS);
    assert.equal(built.service.ServiceConnectConfiguration, undefined);
  });

  it('takes only InsightDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('insight', 'insight-service.ts'), {
      interfaceName: 'InsightDependencies',
      keys: ['publicSigningKey', 'route', 'runtime', 'teamDailyTable', 'userDailyTable'],
      constructorType: 'InsightDependencies',
    });
  });
});
