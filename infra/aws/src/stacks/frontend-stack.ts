// The Frontend stack (D30, D3): the private bucket, the CloudFront distribution and the upload of the
// static build. It only composes the platform/edge files.
import { CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { Construct } from 'constructs';
import { WebDistribution } from '../platform/edge/cloudfront.ts';
import { StaticSiteBucket } from '../platform/edge/static-site-bucket.ts';

/** The Frontend stack's inputs. */
export interface FrontendStackProps extends StackProps {
  /** The ALB's DNS name. */
  readonly loadBalancerDnsName: string;
  /** The origin header secret. */
  readonly originSecret: ISecret;
  /** The static build to upload. */
  readonly frontendBuildPath: string;
}

/** `TeamPulse-Frontend`. */
export class FrontendStack extends Stack {
  /** Composes the edge, with `AppUrl`, `DistributionId` and `BucketName` (data-model.md section 2). */
  constructor(scope: Construct, id: string, props: FrontendStackProps) {
    super(scope, id, props);
    const bucket = new StaticSiteBucket(this, 'Site').bucket;
    const web = new WebDistribution(this, 'Web', {
      bucket,
      loadBalancerDnsName: props.loadBalancerDnsName,
      originSecret: props.originSecret,
      frontendBuildPath: props.frontendBuildPath,
    });
    new CfnOutput(this, 'AppUrl', { value: `https://${web.distribution.distributionDomainName}` });
    new CfnOutput(this, 'DistributionId', { value: web.distribution.distributionId });
    new CfnOutput(this, 'BucketName', { value: bucket.bucketName });
  }
}
