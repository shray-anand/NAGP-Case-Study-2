// The Lambda functions the dispatcher hosts in-process (specs/004-event-pipeline-streaks research
// R2). Each entry imports the function's workspace package, whose export is the same handler the
// CDK deploys in slice 9. A routing target without an entry here stops startup.
import { functionSettingName } from '@teampulse/lambda-shared';
import { deadLetterQueueUrl } from './config.ts';
import type { Router } from './routing.ts';

/** The parts of a Lambda context a TeamPulse handler may read. */
export interface LambdaContext {
  functionName: string;
  awsRequestId: string;
  getRemainingTimeInMillis(): number;
}

export type LambdaHandler = (event: unknown, context: LambdaContext) => Promise<unknown>;

export type FunctionRegistry = ReadonlyMap<string, () => Promise<LambdaHandler>>;

/** Every hosted function, by the name routing targets use. */
export const FUNCTIONS: FunctionRegistry = new Map<string, () => Promise<LambdaHandler>>([
  ['streak-processor', async () => (await import('@teampulse/streak-processor')).handler as LambdaHandler],
  // specs/005-challenges-leaderboards-badges research R11.
  ['challenge-processor', async () => (await import('@teampulse/challenge-processor')).handler as LambdaHandler],
  // specs/006-insights-manager-view research R11.
  ['analytics-aggregator', async () => (await import('@teampulse/analytics-aggregator')).handler as LambdaHandler],
]);

/** The Lambda function names the routing rules target. */
export function lambdaTargets(router: Router): string[] {
  const names = new Set<string>();
  for (const rule of router.rules) {
    for (const target of rule.targets) {
      if (target.type === 'lambda') {
        names.add(target.function);
      }
    }
  }
  return [...names];
}

/**
 * The startup problems with the routing file's Lambda targets: a target with no registered handler,
 * or with no dead-letter queue URL. Empty when every target can be delivered to.
 */
export function checkTargets(router: Router, registry: FunctionRegistry, env: NodeJS.ProcessEnv = process.env): string[] {
  const problems: string[] = [];
  for (const name of lambdaTargets(router)) {
    if (!registry.has(name)) {
      problems.push(`routing targets Lambda "${name}", which has no registered handler`);
    }
    if (deadLetterQueueUrl(name, env) === undefined) {
      problems.push(`${functionSettingName(name, 'DEAD_LETTER_QUEUE_URL')} is required for routing target "${name}"`);
    }
  }
  return problems;
}

/** Imports the handler of every Lambda target, so a broken function fails at startup. */
export async function loadHandlers(router: Router, registry: FunctionRegistry): Promise<Map<string, LambdaHandler>> {
  const handlers = new Map<string, LambdaHandler>();
  for (const name of lambdaTargets(router)) {
    const load = registry.get(name);
    if (load) {
      handlers.set(name, await load());
    }
  }
  return handlers;
}
