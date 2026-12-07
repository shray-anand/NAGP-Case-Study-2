// `npm run verify -w @teampulse/aws` (contracts/cloud-verification.md, FR-040 to FR-042): reads the
// outputs, the administrator password and the tasks' public addresses, then runs the `cloud` check.
import { join } from 'node:path';
import { DescribeNetworkInterfacesCommand, EC2Client } from '@aws-sdk/client-ec2';
import { DescribeTasksCommand, ECSClient, ListTasksCommand } from '@aws-sdk/client-ecs';
import { GetSecretValueCommand, SecretsManagerClient } from '@aws-sdk/client-secrets-manager';
import { NOTIFICATION_LOG_GROUP } from '../src/config/names.ts';
import { REPOSITORY_ROOT } from '../src/config/shared-files.ts';
import { checkPrerequisites, main, readOutputs, requireOutput, run } from './aws.ts';

/** The public IPv4 addresses of the cluster's running tasks; none in the production variant. */
export async function taskAddresses(cluster: string): Promise<string[]> {
  const ecs = new ECSClient({});
  const arns: string[] = [];
  let nextToken: string | undefined;
  do {
    const page = await ecs.send(new ListTasksCommand({ cluster, desiredStatus: 'RUNNING', nextToken }));
    arns.push(...(page.taskArns ?? []));
    nextToken = page.nextToken;
  } while (nextToken);
  const interfaces: string[] = [];
  for (let i = 0; i < arns.length; i += 100) {
    const described = await ecs.send(new DescribeTasksCommand({ cluster, tasks: arns.slice(i, i + 100) }));
    for (const task of described.tasks ?? []) {
      for (const attachment of task.attachments ?? []) {
        const id = attachment.details?.find((d) => d.name === 'networkInterfaceId')?.value;
        if (id) {
          interfaces.push(id);
        }
      }
    }
  }
  if (interfaces.length === 0) {
    return [];
  }
  const result = await new EC2Client({}).send(new DescribeNetworkInterfacesCommand({ NetworkInterfaceIds: interfaces }));
  return (result.NetworkInterfaces ?? []).flatMap((n) => (n.Association?.PublicIp ? [n.Association.PublicIp] : []));
}

if (import.meta.main) {
  await main(verify);
}

/** Runs the cloud check with the environment of contracts/cloud-verification.md. */
async function verify(): Promise<number> {
  const caller = await checkPrerequisites();
  const outputs = await readOutputs();
  const secret = await new SecretsManagerClient({}).send(new GetSecretValueCommand({ SecretId: requireOutput(outputs, 'AdminPasswordSecretArn') }));
  const env: NodeJS.ProcessEnv = {
    ...process.env,
    AWS_REGION: caller.region,
    GATEWAY_URL: requireOutput(outputs, 'AppUrl'),
    INITIAL_ADMIN_PASSWORD: secret.SecretString ?? '',
    CLOUD_ALB_URL: `http://${requireOutput(outputs, 'LoadBalancerDnsName')}`,
    // D36: with the ALB as the edge, the app is plain HTTP and the ALB is the front door itself.
    CLOUD_EDGE: requireOutput(outputs, 'Edge'),
    CLOUD_TASK_ADDRESSES: (await taskAddresses(requireOutput(outputs, 'ClusterName'))).join(','),
    CLOUD_DATABASE_ENDPOINT: requireOutput(outputs, 'DatabaseEndpoint'),
    NOTIFICATION_LOG_GROUP,
    NOTIFICATION_QUEUE_URL: requireOutput(outputs, 'NotificationQueueUrl'),
  };
  return run('node', [join(REPOSITORY_ROOT, 'infra/local/smoke/src/main.ts'), 'cloud'], { env });
}
