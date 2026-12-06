// The custom-resource handlers (D31, D32, R7, R8): each Lambda entry point takes only the event, because
// Lambda passes its context as the second argument, and the logic behind it works with a stand-in client.
import assert from 'node:assert/strict';
import { createPublicKey } from 'node:crypto';
import { describe, it } from 'node:test';
import {
  checkBootstrap,
  isComplete,
  onEvent,
  PHYSICAL_ID,
  startBootstrap,
  type BootstrapEvent,
  type EcsClient,
} from '../src/handlers/database-bootstrap.ts';
import { handler, provisionSigningKey, type SecretsClient, type SigningKeyPairEvent } from '../src/handlers/signing-key-pair.ts';

/** A client stand-in that records each command's input and answers from `reply`. */
function standIn<T>(reply: (command: string, input: Record<string, unknown>) => unknown): { client: T; calls: string[] } {
  const calls: string[] = [];
  const client = {
    send: async (command: { constructor: { name: string }; input: Record<string, unknown> }) => {
      calls.push(command.constructor.name);
      return reply(command.constructor.name, command.input);
    },
  } as unknown as T;
  return { client, calls };
}

const SECRET_ARN = 'arn:aws:secretsmanager:ap-south-1:111111111111:secret:signing-AbCdEf';

function keyEvent(RequestType: SigningKeyPairEvent['RequestType']): SigningKeyPairEvent {
  return { RequestType, PhysicalResourceId: SECRET_ARN, ResourceProperties: { SecretArn: SECRET_ARN } };
}

function bootstrapEvent(RequestType: BootstrapEvent['RequestType'], taskArn?: string): BootstrapEvent {
  return {
    RequestType,
    PhysicalResourceId: PHYSICAL_ID,
    ResourceProperties: {
      Cluster: 'teampulse',
      TaskDefinitionArn: 'arn:aws:ecs:ap-south-1:111111111111:task-definition/teampulse-db-bootstrap:1',
      Subnets: ['subnet-a', 'subnet-b'],
      SecurityGroup: 'sg-svc',
      AssignPublicIp: 'ENABLED',
    },
    ...(taskArn === undefined ? {} : { Data: { TaskArn: taskArn } }),
  };
}

describe('Lambda entry points', () => {
  it('take only the event, so the Lambda context never stands in for a client', () => {
    assert.equal(handler.length, 1);
    assert.equal(onEvent.length, 1);
    assert.equal(isComplete.length, 1);
  });
});

describe('signing key pair', () => {
  it('replaces the placeholder with an RSA key once and returns only its public key', async () => {
    let stored = 'randomplaceholder0123456789abcdef';
    const { client, calls } = standIn<SecretsClient>((command, input) => {
      if (command === 'PutSecretValueCommand') {
        stored = input.SecretString as string;
        return {};
      }
      return { SecretString: stored };
    });

    const created = await provisionSigningKey(keyEvent('Create'), client);
    assert.deepEqual(calls, ['GetSecretValueCommand', 'PutSecretValueCommand']);
    assert.match(stored, /^-----BEGIN PRIVATE KEY-----/);
    assert.equal(created.PhysicalResourceId, SECRET_ARN);
    assert.equal(created.Data?.PublicKeyPem, createPublicKey(stored).export({ type: 'spki', format: 'pem' }).toString());
    assert.doesNotMatch(JSON.stringify(created), /PRIVATE KEY/);

    calls.length = 0;
    const updated = await provisionSigningKey(keyEvent('Update'), client);
    assert.deepEqual(calls, ['GetSecretValueCommand']);
    assert.equal(updated.Data?.PublicKeyPem, created.Data?.PublicKeyPem);
  });

  it('does nothing on Delete', async () => {
    const { client, calls } = standIn<SecretsClient>(() => ({}));
    assert.deepEqual(await provisionSigningKey(keyEvent('Delete'), client), { PhysicalResourceId: SECRET_ARN });
    assert.deepEqual(calls, []);
  });
});

describe('database bootstrap', () => {
  it('starts one Fargate task with the stack properties and returns its ARN', async () => {
    let input: Record<string, unknown> = {};
    const { client } = standIn<EcsClient>((_, given) => {
      input = given;
      return { tasks: [{ taskArn: 'arn:task/1' }] };
    });
    assert.deepEqual(await startBootstrap(bootstrapEvent('Create'), client), { PhysicalResourceId: PHYSICAL_ID, Data: { TaskArn: 'arn:task/1' } });
    assert.equal(input.launchType, 'FARGATE');
    assert.deepEqual(input.networkConfiguration, {
      awsvpcConfiguration: { subnets: ['subnet-a', 'subnet-b'], securityGroups: ['sg-svc'], assignPublicIp: 'ENABLED' },
    });
  });

  it('fails with the reasons when no task starts, and does nothing on Delete', async () => {
    const { client } = standIn<EcsClient>(() => ({ tasks: [], failures: [{ reason: 'RESOURCE:CPU' }] }));
    await assert.rejects(startBootstrap(bootstrapEvent('Create'), client), /db-bootstrap did not start: RESOURCE:CPU/);
    const idle = standIn<EcsClient>(() => ({}));
    assert.deepEqual(await startBootstrap(bootstrapEvent('Delete'), idle.client), { PhysicalResourceId: PHYSICAL_ID });
    assert.deepEqual(await checkBootstrap(bootstrapEvent('Delete'), idle.client), { IsComplete: true });
    assert.deepEqual(idle.calls, []);
  });

  it('waits for the task to stop, then succeeds on exit code 0 and fails otherwise', async () => {
    const running = standIn<EcsClient>(() => ({ tasks: [{ lastStatus: 'RUNNING' }] }));
    assert.deepEqual(await checkBootstrap(bootstrapEvent('Create', 'arn:task/1'), running.client), { IsComplete: false });
    const done = standIn<EcsClient>(() => ({ tasks: [{ lastStatus: 'STOPPED', containers: [{ exitCode: 0 }] }] }));
    assert.deepEqual(await checkBootstrap(bootstrapEvent('Create', 'arn:task/1'), done.client), { IsComplete: true });
    const failed = standIn<EcsClient>(() => ({ tasks: [{ lastStatus: 'STOPPED', containers: [{ exitCode: 3 }], stoppedReason: 'Essential container exited' }] }));
    await assert.rejects(checkBootstrap(bootstrapEvent('Create', 'arn:task/1'), failed.client), /exit code 3, Essential container exited/);
  });
});
