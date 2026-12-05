// One EventBridge rule per routing.json entry on the `teampulse` bus (FR-026, R10): the same match and
// targets as the local dispatcher. It receives the functions by name, so it imports no service.
import { Rule, type IEventBus, type IRuleTarget } from 'aws-cdk-lib/aws-events';
import { LambdaFunction, SqsQueue } from 'aws-cdk-lib/aws-events-targets';
import type { IFunction } from 'aws-cdk-lib/aws-lambda';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import type { RoutingRule } from '../../config/shared-files.ts';

/** What the rules connect. */
export interface RoutingRulesProps {
  /** The bus the rules live on. */
  readonly bus: IEventBus;
  /** The entries of `routing.json`. */
  readonly rules: readonly RoutingRule[];
  /** The Lambda consumers by name. */
  readonly functions: ReadonlyMap<string, IFunction>;
  /** The target queues by name (`notification`). */
  readonly queues: ReadonlyMap<string, IQueue>;
}

/** The routing rules. */
export class RoutingRules extends Construct {
  /** The rules by name. */
  readonly byName: ReadonlyMap<string, Rule>;

  /** Creates one rule per entry; an unknown target stops synthesis. */
  constructor(scope: Construct, id: string, props: RoutingRulesProps) {
    super(scope, id);
    const rules = new Map<string, Rule>();
    for (const entry of props.rules) {
      const targets: IRuleTarget[] = entry.targets.map((target) => {
        if (target.type === 'lambda') {
          return new LambdaFunction(lookup(props.functions, target.function, entry.name));
        }
        // SqsQueue writes the event itself as the body: the routed-event shape the worker reads.
        return new SqsQueue(lookup(props.queues, target.queue, entry.name));
      });
      rules.set(
        entry.name,
        new Rule(this, entry.name, {
          ruleName: entry.name,
          eventBus: props.bus,
          eventPattern: { source: [entry.source], detailType: [entry.detailType] },
          targets,
        }),
      );
    }
    this.byName = rules;
  }
}

function lookup<T>(map: ReadonlyMap<string, T>, name: string, rule: string): T {
  const value = map.get(name);
  if (value === undefined) {
    throw new Error(`routing rule ${rule} targets ${name}, which the Eventing stack doesn't create`);
  }
  return value;
}
