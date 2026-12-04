// Startup checks (specs/004-event-pipeline-streaks tasks T008, data-model.md section 10).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { ConfigError, deadLetterQueueUrl, loadConfig } from '../src/config.ts';
import { FUNCTIONS, checkTargets, lambdaTargets, loadHandlers, type LambdaHandler } from '../src/functions.ts';
import { fileURLToPath } from 'node:url';
import { createRouter, loadRouting } from '../src/routing.ts';

const shippedRouting = fileURLToPath(new URL('../../../../contracts/events/routing.json', import.meta.url));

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

describe('the shipped routing file (specs/005-challenges-leaderboards-badges and specs/006-insights-manager-view research R11)', () => {
  const shipped = loadRouting(shippedRouting);
  const env = {
    STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL: 'http://elasticmq:9324/000000000000/streak-processor-dlq',
    CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL: 'http://elasticmq:9324/000000000000/challenge-processor-dlq',
    ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL: 'http://elasticmq:9324/000000000000/analytics-aggregator-dlq',
  };

  it('targets the three functions, each registered', () => {
    assert.deepEqual(lambdaTargets(shipped), ['streak-processor', 'challenge-processor', 'analytics-aggregator']);
    assert.ok(FUNCTIONS.has('challenge-processor'));
    assert.ok(FUNCTIONS.has('analytics-aggregator'));
    assert.deepEqual(checkTargets(shipped, FUNCTIONS, env), []);
  });

  it('refuses a missing CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL', () => {
    const { CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL: _missing, ...withoutChallenge } = env;
    assert.deepEqual(checkTargets(shipped, FUNCTIONS, withoutChallenge), [
      'CHALLENGE_PROCESSOR_DEAD_LETTER_QUEUE_URL is required for routing target "challenge-processor"',
    ]);
  });

  it('refuses a missing ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL', () => {
    const { ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL: _missing, ...withoutAggregator } = env;
    assert.deepEqual(checkTargets(shipped, FUNCTIONS, withoutAggregator), [
      'ANALYTICS_AGGREGATOR_DEAD_LETTER_QUEUE_URL is required for routing target "analytics-aggregator"',
    ]);
  });

  // ANALYTICS_AGGREGATOR_TEAM_TABLE_NAME is read when an event arrives, not at import (research R18):
  // a missing value dead-letters ActivityLogged (backend/lambdas/analytics-aggregator test/telemetry.test.ts).
  it('imports the real handler of every target', async () => {
    const handlers = await loadHandlers(shipped, FUNCTIONS);
    assert.deepEqual([...handlers.keys()], ['streak-processor', 'challenge-processor', 'analytics-aggregator']);
    for (const handler of handlers.values()) {
      assert.equal(typeof handler, 'function');
    }
  });
});
