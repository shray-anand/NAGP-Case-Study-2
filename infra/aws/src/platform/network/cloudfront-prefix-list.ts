// Looks up CloudFront's origin-facing prefix list at deploy time, so synthesis needs no credentials
// (R4, data-model.md section 11 CloudFrontPrefixList, FR-044).
import { RemovalPolicy } from 'aws-cdk-lib';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import {
  AwsCustomResource,
  AwsCustomResourcePolicy,
  PhysicalResourceId,
  type AwsSdkCall,
} from 'aws-cdk-lib/custom-resources';
import { Construct } from 'constructs';

/** The managed prefix list of CloudFront's origin-facing addresses, the same in every region. */
export const CLOUDFRONT_PREFIX_LIST_NAME = 'com.amazonaws.global.cloudfront.origin-facing';

/** The prefix list's ID in the deployment's region, found by `ec2:DescribeManagedPrefixLists`. */
export class CloudFrontPrefixList extends Construct {
  /** The prefix list ID (`pl-…`), resolved at deploy time. */
  readonly prefixListId: string;

  /** Creates the lookup; its Lambda logs to a 7-day log group deleted with the stack (R12). */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    const call: AwsSdkCall = {
      service: 'EC2',
      action: 'describeManagedPrefixLists',
      parameters: { Filters: [{ Name: 'prefix-list-name', Values: [CLOUDFRONT_PREFIX_LIST_NAME] }] },
      physicalResourceId: PhysicalResourceId.of(CLOUDFRONT_PREFIX_LIST_NAME),
      outputPaths: ['PrefixLists.0.PrefixListId'],
    };
    const lookup = new AwsCustomResource(this, 'Lookup', {
      onCreate: call,
      onUpdate: call,
      installLatestAwsSdk: false,
      // R11: DescribeManagedPrefixLists has no resource-level permissions.
      policy: AwsCustomResourcePolicy.fromSdkCalls({ resources: AwsCustomResourcePolicy.ANY_RESOURCE }),
      logGroup: new LogGroup(this, 'Logs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY }),
    });
    this.prefixListId = lookup.getResponseField('PrefixLists.0.PrefixListId');
  }
}
