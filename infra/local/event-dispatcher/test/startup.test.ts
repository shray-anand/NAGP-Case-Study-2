// Startup checks (specs/004-event-pipeline-streaks tasks T008, data-model.md section 10).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { ConfigError, deadLetterQueueUrl, loadConfig } from '../src/config.ts';
import { FUNCTIONS, checkTargets, lambdaTargets, loadHandlers, type LambdaHandler } from '../src/functions.ts';
import { createRouter } from '../src/routing.ts';

const router = createRouter([
  {
    name: 'activity-logged-to-streak-processor',
    source: 'teampulse.tracking',
    detailType: 'ActivityLogged',
    targets: [{ type: 'lambda', function: 'streak-processor' }],
  },
]);

describe('settings', () => {
  it('applies the defaults', () => {
    const config = loadConfig({ AWS_REGION: 'us-east-1' });
    assert.equal(config.retryAttempts, 2);
    assert.equal(config.retryBaseDelayMs, 2000);
    assert.equal(config.invokeTimeoutMs, 10000);
    assert.equal(config.maxConcurrentInvocations, 10);
    assert.equal(config.otlpEndpoint, undefined);
  });

  it('refuses values outside their ranges, naming the setting and never the value', () => {
    try {
      loadConfig({
        AWS_REGION: 'us-east-1',
        DELIVERY_RETRY_ATTEMPTS: '6',
        DELIVERY_RETRY_BASE_DELAY_MS: '99',
        INVOKE_TIMEOUT_MS: 'soon',
      });
      assert.fail('expected ConfigError');
    } catch (error) {
      assert.ok(error instanceof ConfigError);
      assert.equal(error.problems.length, 3);
      assert.ok(error.problems.some((p) => p.startsWith('DELIVERY_RETRY_ATTEMPTS')));
      assert.ok(error.problems.some((p) => p.startsWith('DELIVERY_RETRY_BASE_DELAY_MS')));
      assert.ok(error.problems.some((p) => p.startsWith('INVOKE_TIMEOUT_MS')));
      assert.ok(!error.message.includes('soon'));
    }
  });

  it('requires AWS_REGION', () => {
    assert.throws(() => loadConfig({}), (e: unknown) => e instanceof ConfigError && e.problems.includes('AWS_REGION is required'));
  });

  it('reads each function\'s dead-letter queue from <FUNCTION>_DEAD_LETTER_QUEUE_URL', () => {
    assert.equal(deadLetterQueueUrl('streak-processor', { STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL: 'http://q' }), 'http://q');
    assert.equal(deadLetterQueueUrl('streak-processor', {}), undefined);
  });
});

describe('routing targets', () => {
  const env = { STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL: 'http://elasticmq:9324/000000000000/streak-processor-dlq' };

  it('accepts the shipped target with a handler and a queue', () => {
    assert.deepEqual(lambdaTargets(router), ['streak-processor']);
    assert.deepEqual(checkTargets(router, FUNCTIONS, env), []);
  });

  it('refuses a Lambda target with no registered handler', () => {
    const problems = checkTargets(router, new Map(), env);
    assert.deepEqual(problems, ['routing targets Lambda "streak-processor", which has no registered handler']);
  });

  it('refuses a Lambda target with no dead-letter queue', () => {
    const problems = checkTargets(router, FUNCTIONS, {});
    assert.deepEqual(problems, ['STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL is required for routing target "streak-processor"']);
  });

  it('loads the handler of every target', async () => {
    const handler: LambdaHandler = async () => {};
    const handlers = await loadHandlers(router, new Map([['streak-processor', async () => handler]]));
    assert.equal(handlers.get('streak-processor'), handler);
  });
});
