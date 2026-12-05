// A service-agnostic Lambda consumer (R10, D22): bundled by esbuild from its workspace, ARM64, 256 MB,
// 30 s, outside the VPC (D14), two async retries over six hours, its own dead-letter queue and log group.
import { Duration, RemovalPolicy } from 'aws-cdk-lib';
import { PolicyStatement, Role, ServicePrincipal } from 'aws-cdk-lib/aws-iam';
import { Architecture } from 'aws-cdk-lib/aws-lambda';
import { NodejsFunction, OutputFormat } from 'aws-cdk-lib/aws-lambda-nodejs';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Queue, QueueEncryption } from 'aws-cdk-lib/aws-sqs';
import { Construct } from 'constructs';
import { join } from 'node:path';
import { deadLetterQueueName, functionLogGroupName, type FunctionName } from '../config/names.ts';
import type { LambdaRuntimeName } from '../config/settings.ts';
import { QUEUE_SETTINGS, REPOSITORY_ROOT } from '../config/shared-files.ts';
import { esbuildTarget, lambdaRuntime } from './lambda-runtime.ts';

/** Some bundled CommonJS dependencies `require` Node built-ins, which ESM output lacks (R10). */
export const REQUIRE_BANNER = "import { createRequire } from 'node:module'; const require = createRequire(import.meta.url);";

/** What makes one consumer different from another. */
export interface ConsumerFunctionProps {
  /** The function's name, as `routing.json` targets it. */
  readonly functionName: FunctionName;
  /** The handler's source, relative to the repository root, exporting `handler`. */
  readonly entry: string;
  /** The runtime setting (R1). */
  readonly runtime: LambdaRuntimeName;
  /** Its settings, besides `<FUNCTION>_DEAD_LETTER_QUEUE_URL` and `NODE_OPTIONS`, which this adds. */
  readonly environment: Readonly<Record<string, string>>;
  /** The settings key of its dead-letter queue's URL, such as `STREAK_PROCESSOR_DEAD_LETTER_QUEUE_URL`. */
  readonly deadLetterQueueSetting: string;
  /** Its table and bus statements (data-model.md section 8 `<function>` rows). */
  readonly statements: readonly PolicyStatement[];
}

/** The function, its dead-letter queue, its log group and its role. */
export class ConsumerFunction extends Construct {
  /** The Lambda function. */
  readonly function: NodejsFunction;
  /** `<function>-dlq`, 14 days (D22). */
  readonly deadLetterQueue: Queue;
  /** `/aws/lambda/<function>`, 7 days (R12). */
  readonly logGroup: LogGroup;
  /** Logs, its tables, its dead-letter queue and, for publishers, the bus. */
  readonly role: Role;

  /** Creates the consumer. */
  constructor(scope: Construct, id: string, props: ConsumerFunctionProps) {
    super(scope, id);
    const queue = QUEUE_SETTINGS[deadLetterQueueName(props.functionName)]!;
    this.deadLetterQueue = new Queue(this, 'DeadLetterQueue', {
      queueName: queue.name,
      encryption: QueueEncryption.SQS_MANAGED,
      retentionPeriod: Duration.days(queue.retentionDays),
      visibilityTimeout: Duration.seconds(queue.visibilityTimeoutSeconds),
      receiveMessageWaitTime: Duration.seconds(queue.receiveWaitSeconds),
      removalPolicy: RemovalPolicy.DESTROY,
    });
    this.logGroup = new LogGroup(this, 'Logs', {
      logGroupName: functionLogGroupName(props.functionName),
      retention: RetentionDays.ONE_WEEK,
      removalPolicy: RemovalPolicy.DESTROY,
    });

    this.role = new Role(this, 'Role', {
      assumedBy: new ServicePrincipal('lambda.amazonaws.com'),
      description: `${props.functionName}: logs, its tables, its dead-letter queue`,
    });
    this.role.addToPolicy(
      new PolicyStatement({ actions: ['logs:CreateLogStream', 'logs:PutLogEvents'], resources: [this.logGroup.logGroupArn] }),
    );
    for (const statement of props.statements) {
      this.role.addToPolicy(statement);
    }

    this.function = new NodejsFunction(this, 'Function', {
      functionName: props.functionName,
      entry: join(REPOSITORY_ROOT, props.entry),
      handler: 'handler',
      projectRoot: REPOSITORY_ROOT,
      depsLockFilePath: join(REPOSITORY_ROOT, 'package-lock.json'),
      runtime: lambdaRuntime(props.runtime),
      architecture: Architecture.ARM_64,
      memorySize: 256,
      timeout: Duration.seconds(30),
      role: this.role,
      logGroup: this.logGroup,
      environment: {
        ...props.environment,
        [props.deadLetterQueueSetting]: this.deadLetterQueue.queueUrl,
        NODE_OPTIONS: '--enable-source-maps',
      },
      // D22: two retries with growing delays, then the dead-letter queue. No reserved concurrency (R10).
      retryAttempts: 2,
      maxEventAge: Duration.hours(6),
      deadLetterQueue: this.deadLetterQueue,
      bundling: {
        format: OutputFormat.ESM,
        target: esbuildTarget(props.runtime),
        sourceMap: true,
        // Everything bundled, the AWS SDK included, so the function runs the pinned 3.1169.0 (R10).
        externalModules: [],
        banner: REQUIRE_BANNER,
      },
    });
  }
}
