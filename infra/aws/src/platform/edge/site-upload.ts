// The upload of the static build to the site bucket (FR-017, R5, D36): pruned, and behind CloudFront
// followed by an invalidation of everything, so visitors get the new entry page at once.
import { RemovalPolicy } from 'aws-cdk-lib';
import type { IDistribution } from 'aws-cdk-lib/aws-cloudfront';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import type { IBucket } from 'aws-cdk-lib/aws-s3';
import { BucketDeployment, Source } from 'aws-cdk-lib/aws-s3-deployment';
import { Construct } from 'constructs';

/** What the upload needs. */
export interface SiteUploadProps {
  /** The static site bucket. */
  readonly bucket: IBucket;
  /** The static build to upload. */
  readonly frontendBuildPath: string;
  /** The distribution to invalidate; undefined when the ALB is the edge (D36). */
  readonly distribution: IDistribution | undefined;
}

/** The bucket deployment of the static build. */
export class SiteUpload extends Construct {
  /** Creates the upload and its 7-day log group (R12). */
  constructor(scope: Construct, id: string, props: SiteUploadProps) {
    super(scope, id);
    new BucketDeployment(this, 'Upload', {
      sources: [Source.asset(props.frontendBuildPath)],
      destinationBucket: props.bucket,
      prune: true,
      memoryLimit: 512,
      // FR-017: every deployment behind CloudFront invalidates; the site proxy revalidates instead (D36).
      ...(props.distribution === undefined ? {} : { distribution: props.distribution, distributionPaths: ['/*'] }),
      logGroup: new LogGroup(this, 'Logs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY }),
    });
  }
}
