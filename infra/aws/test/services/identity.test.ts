// Identity built alone (FR-018, FR-021, FR-053, data-model.md sections 5, 6, 8 and 13, T028).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { IdentityService } from '../../src/services/identity/identity-service.ts';
import {
  AUTH_ENVIRONMENT, BASE_ENVIRONMENT, CPU_AND_REQUESTS, DATABASE_ENDPOINT, PUBLIC_KEY, assertDeployment, assertEnvironment,
  assertExecutionRole, assertRoute, assertSecrets, buildAlone, databaseEnvironment, declaredDependencies, scalingSignals,
  secretArn, taskGrants, type BuiltAlone,
} from './service-support.ts';

let built: BuiltAlone;

before(() => {
  built = buildAlone('identity', (s) => {
    new IdentityService(s.stack, 'Identity', {
      runtime: s.runtime('identity'),
      route: s.route,
      databaseEndpoint: DATABASE_ENDPOINT,
      databaseSecret: s.secret('identity-db'),
      signingKeySecret: s.secret('signing-key'),
      initialAdminSecret: s.secret('initial-admin'),
      publicSigningKey: PUBLIC_KEY,
      trustedProxyHops: 2,
    });
  });
});

describe('Identity alone', () => {
  it('deploys one ARM64 task of the shared shape', () => assertDeployment(built, 'identity'));

  it('has the environment of section 6.1', () => {
    assertEnvironment(built, {
      ...BASE_ENVIRONMENT,
      ...AUTH_ENVIRONMENT,
      ...databaseEnvironment('identity'),
      SignIn__TrustedProxyHops: '2',
    });
  });

  it('gets its database password, the private signing key and the administrator password as secrets', () => {
    assertSecrets(built, {
      Database__Password: `${secretArn('identity-db')}:password::`,
      Auth__PrivateKeyPem: secretArn('signing-key'),
      InitialAdmin__Password: secretArn('initial-admin'),
    });
  });

  it('reads only those three secrets and gives the task role no policy (section 8)', () => {
    assertExecutionRole(built, 'identity', ['identity-db', 'signing-key', 'initial-admin']);
    assert.deepEqual(taskGrants(built), []);
  });

  it('routes /api/identity/* behind the origin header at priority 10', () => assertRoute(built, ['/api/identity/*'], 10));

  it('scales on CPU and requests, without Service Connect', () => {
    assert.deepEqual(scalingSignals(built), CPU_AND_REQUESTS);
    assert.equal(built.service.ServiceConnectConfiguration, undefined);
  });

  it('takes only IdentityDependencies (section 13)', () => {
    assert.deepEqual(declaredDependencies('identity', 'identity-service.ts'), {
      interfaceName: 'IdentityDependencies',
      keys: ['databaseEndpoint', 'databaseSecret', 'initialAdminSecret', 'publicSigningKey', 'route', 'runtime', 'signingKeySecret', 'trustedProxyHops'],
      constructorType: 'IdentityDependencies',
    });
  });
});
