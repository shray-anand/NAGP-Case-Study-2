// `npm run leftovers -w @teampulse/aws` (R13, SC-008, FR-007): everything TeamPulse may have left in the
// region, by tag and by the kinds that can escape a tag. Exit 1 if anything but CDKToolkit is listed.
// RDS snapshots count only when they are TeamPulse's, so other projects' snapshots don't block a teardown.
import { CloudWatchLogsClient, paginateDescribeLogGroups } from '@aws-sdk/client-cloudwatch-logs';
import { DescribeAddressesCommand, DescribeNatGatewaysCommand, EC2Client } from '@aws-sdk/client-ec2';
import { DescribeRepositoriesCommand, ECRClient } from '@aws-sdk/client-ecr';
import { DescribeLoadBalancersCommand, ElasticLoadBalancingV2Client } from '@aws-sdk/client-elastic-load-balancing-v2';
import { DescribeDBInstancesCommand, DescribeDBSnapshotsCommand, RDSClient, type DBSnapshot } from '@aws-sdk/client-rds';
import { GetResourcesCommand, ResourceGroupsTaggingAPIClient } from '@aws-sdk/client-resource-groups-tagging-api';
import { ListBucketsCommand, S3Client } from '@aws-sdk/client-s3';
import { PROJECT_TAG } from '../src/config/names.ts';
import { checkPrerequisites, main, stackExists } from './aws.ts';

/** The prefix CloudFormation gives the database's generated identifier (stack `TeamPulse-Data`, lower-cased). */
const INSTANCE_PREFIX = 'teampulse-';

/** Whether a snapshot is TeamPulse's: tagged `project=teampulse`, or taken from a `teampulse-*` instance. */
export function isTeamPulseSnapshot(snapshot: Pick<DBSnapshot, 'DBInstanceIdentifier' | 'TagList'>): boolean {
  const tagged = (snapshot.TagList ?? []).some((tag) => tag.Key === PROJECT_TAG.key && tag.Value === PROJECT_TAG.value);
  return tagged || (snapshot.DBInstanceIdentifier ?? '').toLowerCase().startsWith(INSTANCE_PREFIX);
}

/** Every leftover found, one line each (kind and identifier). */
export async function findLeftovers(): Promise<string[]> {
  const found = new Set<string>();
  const tagging = new ResourceGroupsTaggingAPIClient({});
  let token: string | undefined;
  do {
    const page = await tagging.send(new GetResourcesCommand({ TagFilters: [{ Key: PROJECT_TAG.key, Values: [PROJECT_TAG.value] }], PaginationToken: token }));
    for (const resource of page.ResourceTagMappingList ?? []) {
      found.add(`tagged ${resource.ResourceARN}`);
    }
    token = page.PaginationToken || undefined;
  } while (token);

  const loadBalancers = await new ElasticLoadBalancingV2Client({}).send(new DescribeLoadBalancersCommand({}));
  for (const lb of loadBalancers.LoadBalancers ?? []) {
    found.add(`load balancer ${lb.LoadBalancerName}`);
  }
  const ec2 = new EC2Client({});
  const nats = await ec2.send(new DescribeNatGatewaysCommand({ Filter: [{ Name: 'state', Values: ['pending', 'available', 'deleting'] }] }));
  for (const nat of nats.NatGateways ?? []) {
    found.add(`NAT gateway ${nat.NatGatewayId}`);
  }
  for (const address of (await ec2.send(new DescribeAddressesCommand({}))).Addresses ?? []) {
    found.add(`public IPv4 address ${address.PublicIp}`);
  }
  const rds = new RDSClient({});
  for (const db of (await rds.send(new DescribeDBInstancesCommand({}))).DBInstances ?? []) {
    found.add(`RDS instance ${db.DBInstanceIdentifier}`);
  }
  for (const snapshot of (await rds.send(new DescribeDBSnapshotsCommand({}))).DBSnapshots ?? []) {
    if (isTeamPulseSnapshot(snapshot)) {
      found.add(`RDS snapshot ${snapshot.DBSnapshotIdentifier}`);
    }
  }
  for (const repository of (await new ECRClient({}).send(new DescribeRepositoriesCommand({}))).repositories ?? []) {
    if (repository.repositoryName?.startsWith('teampulse/')) {
      found.add(`ECR repository ${repository.repositoryName}`);
    }
  }
  const s3 = new S3Client({});
  const region = await s3.config.region();
  for (const bucket of (await s3.send(new ListBucketsCommand({ BucketRegion: region }))).Buckets ?? []) {
    if (bucket.Name?.startsWith('teampulse-')) {
      found.add(`bucket ${bucket.Name}`);
    }
  }
  const logs = new CloudWatchLogsClient({});
  for (const prefix of ['/teampulse/', '/aws/lambda/TeamPulse-']) {
    for await (const page of paginateDescribeLogGroups({ client: logs }, { logGroupNamePrefix: prefix })) {
      for (const group of page.logGroups ?? []) {
        found.add(`log group ${group.logGroupName}`);
      }
    }
  }
  return [...found].sort();
}

/** Prints the report; returns 0 when nothing but the bootstrap stack is left. */
export async function leftovers(): Promise<number> {
  await checkPrerequisites();
  const found = await findLeftovers();
  if (await stackExists('CDKToolkit')) {
    console.log('account preparation (not a leftover): CDKToolkit stack');
  }
  for (const line of found) {
    console.log(line);
  }
  console.log(found.length === 0 ? 'No leftovers.' : `${found.length} leftover(s).`);
  return found.length === 0 ? 0 : 1;
}

if (import.meta.main) {
  await main(leftovers);
}
