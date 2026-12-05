// Shared by the deployer's scripts (contracts/deployer-interface.md, R2): the prerequisite checks, the
// stack outputs of data-model.md section 2, and running a command without echoing a secret.
import { spawnSync, type SpawnSyncOptions } from 'node:child_process';
import { join } from 'node:path';
import { CloudFormationClient, DescribeStacksCommand } from '@aws-sdk/client-cloudformation';
import { GetCallerIdentityCommand, STSClient } from '@aws-sdk/client-sts';
import { STACK_NAMES } from '../src/config/names.ts';
import { REPOSITORY_ROOT } from '../src/config/shared-files.ts';

/** The CDK workspace, where `cdk` runs. */
export const WORKSPACE = join(REPOSITORY_ROOT, 'infra/aws');

/** A missing prerequisite: the scripts exit with code 2 and one line per missing piece. */
export class PrerequisiteError extends Error {
  /** One line per missing piece. */
  readonly missing: readonly string[];

  /** Lists the missing pieces. */
  constructor(missing: readonly string[]) {
    super(missing.join('\n'));
    this.name = 'PrerequisiteError';
    this.missing = missing;
  }
}

/** A step of a script failed: the scripts exit with code 1 and name the step. */
export class StepError extends Error {
  /** Names the step and why it failed. */
  constructor(step: string, reason: string) {
    super(`${step} failed: ${reason}`);
    this.name = 'StepError';
  }
}

/** Who and where the shell's credentials point at. */
export interface Caller {
  /** The account the credentials belong to. */
  readonly account: string;
  /** The region of the shell (`AWS_REGION` or the profile's). */
  readonly region: string;
}

/** The outputs every script relies on, by output name (contracts/deployer-interface.md). */
export type StackOutputs = Readonly<Record<string, string>>;

/** Checks the credentials and the region; with `deploy`, also `docker buildx` and `CDKToolkit`. */
export async function checkPrerequisites(options: { deploy?: boolean } = {}): Promise<Caller> {
  const missing: string[] = [];
  let caller: Caller | undefined;
  const sts = new STSClient({});
  let region: string | undefined;
  try {
    region = await sts.config.region();
  } catch {
    region = undefined;
  }
  if (!region) {
    missing.push('no AWS region: set AWS_REGION or a profile with a region');
  } else {
    try {
      const identity = await sts.send(new GetCallerIdentityCommand({}));
      caller = { account: identity.Account!, region };
    } catch {
      missing.push('no working AWS credentials: `aws sts get-caller-identity` must succeed (AWS_PROFILE or AWS_* variables)');
    }
  }
  if (options.deploy) {
    if (run('docker', ['buildx', 'version'], { stdio: 'ignore' }) !== 0) {
      missing.push('docker buildx is not available: install Docker with buildx and start it');
    }
    if (caller !== undefined && !(await stackExists('CDKToolkit'))) {
      missing.push('the account and region are not bootstrapped: run `npx cdk bootstrap` once, see docs/deployment/aws.md');
    }
  }
  if (missing.length > 0) {
    throw new PrerequisiteError(missing);
  }
  return caller!;
}

/** Whether a CloudFormation stack exists (and isn't deleted) in the shell's region. */
export async function stackExists(name: string): Promise<boolean> {
  try {
    const result = await new CloudFormationClient({}).send(new DescribeStacksCommand({ StackName: name }));
    return (result.Stacks ?? []).some((s) => s.StackStatus !== 'DELETE_COMPLETE');
  } catch {
    return false;
  }
}

/** The outputs of the given stacks (default: all seven), merged; a missing stack contributes nothing. */
export async function readOutputs(stacks: readonly string[] = Object.values(STACK_NAMES)): Promise<StackOutputs> {
  const client = new CloudFormationClient({});
  const outputs: Record<string, string> = {};
  for (const name of stacks) {
    try {
      const result = await client.send(new DescribeStacksCommand({ StackName: name }));
      for (const output of result.Stacks?.[0]?.Outputs ?? []) {
        if (output.OutputKey && output.OutputValue !== undefined) {
          outputs[output.OutputKey] = output.OutputValue;
        }
      }
    } catch {
      // Not deployed (yet): its outputs are simply absent.
    }
  }
  return outputs;
}

/** The named output, or a StepError naming the stack output that is missing. */
export function requireOutput(outputs: StackOutputs, name: string): string {
  const value = outputs[name];
  if (value === undefined || value === '') {
    throw new StepError('reading the stack outputs', `output ${name} is missing: deploy first (npm run deploy -w @teampulse/aws)`);
  }
  return value;
}

/** Runs a command with inherited output unless `options` say otherwise; returns its exit code. */
export function run(command: string, args: readonly string[], options: SpawnSyncOptions = {}): number {
  const result = spawnSync(command, args, { stdio: 'inherit', cwd: REPOSITORY_ROOT, ...options });
  return result.status ?? 1;
}

/** Runs a command and returns its trimmed standard output, or a StepError naming `step`. */
export function capture(step: string, command: string, args: readonly string[], options: SpawnSyncOptions = {}): string {
  const result = spawnSync(command, args, { cwd: REPOSITORY_ROOT, encoding: 'utf8', ...options });
  if (result.status !== 0) {
    throw new StepError(step, `${command} exited with ${result.status ?? 'a signal'}`);
  }
  return String(result.stdout).trim();
}

/** Runs `cdk` from the workspace with the given arguments; returns its exit code. */
export function cdk(args: readonly string[], env: NodeJS.ProcessEnv = process.env): number {
  return run('npx', ['cdk', ...args], { cwd: WORKSPACE, env });
}

/** Runs a script's body and exits with 2 on a missing prerequisite, 1 on a failed step, else its code. */
export async function main(body: () => Promise<number>): Promise<never> {
  try {
    process.exit(await body());
  } catch (error) {
    if (error instanceof PrerequisiteError) {
      for (const line of error.missing) {
        console.error(`missing: ${line}`);
      }
      process.exit(2);
    }
    console.error(error instanceof Error ? error.message : String(error));
    process.exit(1);
  }
}
