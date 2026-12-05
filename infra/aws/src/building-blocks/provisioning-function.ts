// A custom-resource handler Lambda (R7, R8): TypeScript bundled by esbuild, outside the VPC, using the
// runtime's own AWS SDK, with an explicit role and a 7-day log group deleted with its stack.
import { Duration, RemovalPolicy } from 'aws-cdk-lib';
import { PolicyStatement, Role, ServicePrincipal } from 'aws-cdk-lib/aws-iam';
import { Architecture } from 'aws-cdk-lib/aws-lambda';
import { NodejsFunction, OutputFormat } from 'aws-cdk-lib/aws-lambda-nodejs';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';
import { join } from 'node:path';
import type { LambdaRuntimeName } from '../config/settings.ts';
import { REPOSITORY_ROOT } from '../config/shared-files.ts';
import { esbuildTarget, lambdaRuntime } from './lambda-runtime.ts';

/** One provisioning handler. */
export interface ProvisioningFunctionProps {
  /** The handler's source, relative to the repository root. */
  readonly entry: string;
  /** The exported function to call. */
  readonly handler: string;
  /** The runtime setting (R1). */
  readonly runtime: LambdaRuntimeName;
  /** What the handler may do (data-model.md section 8). */
  readonly statements: readonly PolicyStatement[];
  /** How long one call may take. */
  readonly timeout: Duration;
}

/** A provisioning handler with its role and log group. */
export class ProvisioningFunction extends Construct {
  /** The Lambda function. */
  readonly function: NodejsFunction;
  /** Its role: logging plus exactly the given statements. */
  readonly role: Role;

  /** Creates the handler. */
  constructor(scope: Construct, id: string, props: ProvisioningFunctionProps) {
    super(scope, id);
    const logGroup = new LogGroup(this, 'Logs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY });
    this.role = new Role(this, 'Role', { assumedBy: new ServicePrincipal('lambda.amazonaws.com') });
    this.role.addToPolicy(
      new PolicyStatement({ actions: ['logs:CreateLogStream', 'logs:PutLogEvents'], resources: [logGroup.logGroupArn] }),
    );
    for (const statement of props.statements) {
      this.role.addToPolicy(statement);
    }
    this.function = new NodejsFunction(this, 'Function', {
      entry: join(REPOSITORY_ROOT, props.entry),
      handler: props.handler,
      projectRoot: REPOSITORY_ROOT,
      depsLockFilePath: join(REPOSITORY_ROOT, 'package-lock.json'),
      runtime: lambdaRuntime(props.runtime),
      architecture: Architecture.ARM_64,
      memorySize: 256,
      timeout: props.timeout,
      role: this.role,
      logGroup,
      bundling: {
        format: OutputFormat.ESM,
        target: esbuildTarget(props.runtime),
        // R1: the runtime's own SDK, so the handlers bundle nothing else.
        externalModules: ['@aws-sdk/*'],
      },
    });
  }
}
