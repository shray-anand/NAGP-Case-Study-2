// The image tag and the six service images (R2 step 3, R3, D34): linux/arm64, one manifest per tag,
// pushed to each service's repository unless the tag is already there (the repositories are immutable).
import { DescribeImagesCommand, ECRClient, GetAuthorizationTokenCommand } from '@aws-sdk/client-ecr';
import { SERVICE_NAMES, type ServiceName } from '../src/config/names.ts';
import { PrerequisiteError, StepError, capture, requireOutput, run, type StackOutputs } from './aws.ts';

/** The tag of this deployment: the 12-character commit, plus a UTC timestamp for a dirty tree. */
export function imageTag(options: { allowDirty: boolean; now?: Date }): string {
  const commit = capture('reading the commit', 'git', ['rev-parse', '--short=12', 'HEAD']);
  const dirty = capture('reading the working tree', 'git', ['status', '--porcelain']) !== '';
  if (!dirty) {
    return commit;
  }
  if (!options.allowDirty) {
    throw new PrerequisiteError(['the working tree has uncommitted changes: commit them, or pass --allow-dirty']);
  }
  return `${commit}-${timestamp(options.now ?? new Date())}`;
}

/** `yyyyMMddHHmmss` in UTC, so a dirty build never reuses a tag. */
export function timestamp(date: Date): string {
  return date.toISOString().replace(/[-:T]/g, '').slice(0, 14);
}

/** A service's repository URI, from the Registry stack's `RepositoryUri<Service>` output. */
export function repositoryUri(outputs: StackOutputs, service: ServiceName): string {
  return requireOutput(outputs, `RepositoryUri${service[0]!.toUpperCase()}${service.slice(1)}`);
}

/** Logs Docker in to the account's registry; the password goes through stdin only. */
export async function loginToRegistry(registry: string): Promise<void> {
  const result = await new ECRClient({}).send(new GetAuthorizationTokenCommand({}));
  const token = result.authorizationData?.[0]?.authorizationToken;
  if (!token) {
    throw new StepError('logging in to ECR', 'no authorization token');
  }
  const password = Buffer.from(token, 'base64').toString('utf8').split(':')[1]!;
  const code = run('docker', ['login', '--username', 'AWS', '--password-stdin', registry], {
    input: password,
    stdio: ['pipe', 'ignore', 'inherit'],
  });
  if (code !== 0) {
    throw new StepError('logging in to ECR', `docker login exited with ${code}`);
  }
}

/** Whether the repository already holds the tag. */
export async function hasImage(service: ServiceName, tag: string): Promise<boolean> {
  try {
    await new ECRClient({}).send(new DescribeImagesCommand({ repositoryName: `teampulse/${service}`, imageIds: [{ imageTag: tag }] }));
    return true;
  } catch (error) {
    if (error instanceof Error && error.name === 'ImageNotFoundException') {
      return false;
    }
    throw error;
  }
}

/** Builds and pushes every service image the repositories don't hold yet. */
export async function publishImages(outputs: StackOutputs, tag: string): Promise<void> {
  const uris = SERVICE_NAMES.map((service) => [service, repositoryUri(outputs, service)] as const);
  await loginToRegistry(uris[0]![1].split('/')[0]!);
  for (const [service, uri] of uris) {
    if (await hasImage(service, tag)) {
      console.log(`${service}: ${tag} is already in its repository`);
      continue;
    }
    console.log(`${service}: building and pushing ${tag}`);
    const code = run('docker', [
      'buildx', 'build',
      '--platform', 'linux/arm64',
      '--provenance=false',
      '-f', `backend/services/${service}/Dockerfile`,
      '-t', `${uri}:${tag}`,
      '--push',
      'backend',
    ]);
    if (code !== 0) {
      throw new StepError(`building the ${service} image`, `docker buildx exited with ${code}`);
    }
  }
}
