// `npm run deploy -w @teampulse/aws` (contracts/deployer-interface.md, R2 steps 1–5, FR-001, FR-005):
// checks, the frontend build, the Registry stack, the images, then every stack with the image tag.
import { STACK_NAMES } from '../src/config/names.ts';
import { StepError, cdk, checkPrerequisites, main, readOutputs, requireOutput, run } from './aws.ts';
import { imageTag, publishImages } from './images.ts';

/** The deploy command's arguments: `--allow-dirty` and the `-c key=value` pairs passed to cdk. */
export interface DeployArguments {
  /** Deploy from a working tree with uncommitted changes, under a timestamped tag. */
  readonly allowDirty: boolean;
  /** The context arguments, as `['-c', 'key=value', ...]`. */
  readonly context: readonly string[];
}

/** Parses the arguments after `--`; anything else is refused. */
export function parseDeployArguments(args: readonly string[]): DeployArguments {
  let allowDirty = false;
  const context: string[] = [];
  for (let i = 0; i < args.length; i++) {
    const arg = args[i]!;
    if (arg === '--allow-dirty') {
      allowDirty = true;
    } else if ((arg === '-c' || arg === '--context') && args[i + 1]?.includes('=')) {
      const pair = args[++i]!;
      if (pair.startsWith('imageTag=')) {
        throw new StepError('reading the arguments', 'imageTag is set by deploy from the commit');
      }
      context.push('-c', pair);
    } else {
      throw new StepError('reading the arguments', `unknown argument ${arg}: use --allow-dirty and -c key=value`);
    }
  }
  return { allowDirty, context };
}

if (import.meta.main) {
  await main(deploy);
}

/** The deployment, in R2's order. */
async function deploy(): Promise<number> {
  const args = parseDeployArguments(process.argv.slice(2));
  await checkPrerequisites({ deploy: true });
  const tag = imageTag({ allowDirty: args.allowDirty });
  console.log(`Image tag: ${tag}`);

  // Synthesis needs the static build, so it comes before the first cdk deploy (R2 step 4).
  const build = run('npm', ['run', 'build', '-w', '@teampulse/ui-components', '-w', '@teampulse/web'], {
    env: { ...process.env, TEAMPULSE_VERSION: tag },
  });
  if (build !== 0) {
    throw new StepError('building the frontend', `npm run build exited with ${build}`);
  }

  const context = ['-c', `imageTag=${tag}`, ...args.context];
  if (cdk(['deploy', STACK_NAMES.registry, '--exclusively', '--require-approval', 'never', ...context]) !== 0) {
    throw new StepError(`deploying ${STACK_NAMES.registry}`, 'cdk deploy failed');
  }

  await publishImages(await readOutputs([STACK_NAMES.registry]), tag);

  if (cdk(['deploy', '--all', '--require-approval', 'never', ...context]) !== 0) {
    throw new StepError('deploying the stacks', 'cdk deploy --all failed');
  }

  const outputs = await readOutputs();
  console.log('');
  console.log(`App:       ${requireOutput(outputs, 'AppUrl')}`);
  if (outputs.DashboardUrl) {
    console.log(`Dashboard: ${outputs.DashboardUrl}`);
  }
  console.log('Administrator (admin@teampulse.local) password:');
  console.log(`  aws secretsmanager get-secret-value --secret-id ${requireOutput(outputs, 'AdminPasswordSecretArn')} --query SecretString --output text`);
  return 0;
}
