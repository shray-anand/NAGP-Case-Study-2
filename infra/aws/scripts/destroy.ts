// `npm run destroy -w @teampulse/aws` (R2, R13, FR-004, SC-008): every stack, then the provider
// functions' log groups the CDK leaves behind, then the leftovers report.
import { CloudWatchLogsClient, DeleteLogGroupCommand, paginateDescribeLogGroups } from '@aws-sdk/client-cloudwatch-logs';
import { StepError, cdk, checkPrerequisites, main } from './aws.ts';
import { leftovers } from './leftovers.ts';

/** The prefix of the log groups CDK provider functions create implicitly (R13). */
export const PROVIDER_LOG_GROUP_PREFIX = '/aws/lambda/TeamPulse-';

if (import.meta.main) {
  await main(destroy);
}

/** Destroys, cleans up and reports. */
async function destroy(): Promise<number> {
  await checkPrerequisites();
  // Synthesis still runs: the test fixture stands in for the static build, and no image is needed.
  const context = ['-c', 'imageTag=destroy', '-c', 'frontendBuildPath=infra/aws/test/fixtures/frontend-build'];
  if (cdk(['destroy', '--all', '--force', ...context]) !== 0) {
    throw new StepError('destroying the stacks', 'cdk destroy --all failed');
  }
  const logs = new CloudWatchLogsClient({});
  for await (const page of paginateDescribeLogGroups({ client: logs }, { logGroupNamePrefix: PROVIDER_LOG_GROUP_PREFIX })) {
    for (const group of page.logGroups ?? []) {
      await logs.send(new DeleteLogGroupCommand({ logGroupName: group.logGroupName! }));
      console.log(`deleted log group ${group.logGroupName}`);
    }
  }
  return leftovers();
}
