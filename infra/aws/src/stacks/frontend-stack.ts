// The Frontend stack (D30, D3, D36): the private bucket and the upload of the static build, then the
// edge, either the CloudFront distribution or the site proxy behind the ALB. It only composes the
// platform/edge files.
import { CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { IVpc } from 'aws-cdk-lib/aws-ec2';
import type { IApplicationListener } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { Construct } from 'constructs';
import type { Edge } from '../config/settings.ts';
import { WebDistribution } from '../platform/edge/cloudfront.ts';
import { SiteProxy } from '../platform/edge/site-proxy.ts';
import { SiteUpload } from '../platform/edge/site-upload.ts';
import { StaticSiteBucket } from '../platform/edge/static-site-bucket.ts';
import type { TaskPlacement } from '../services/service-runtime.ts';

/** The Frontend stack's inputs. */
export interface FrontendStackProps extends StackProps {
  /** The edge variant (D36). */
  readonly edge: Edge;
  /** The ALB's DNS name. */
  readonly loadBalancerDnsName: string;
  /** The ALB's HTTP listener, which the site proxy's rule attaches to. */
  readonly listener: IApplicationListener;
  /** The origin header secret, which CloudFront sends. */
  readonly originSecret: ISecret;
  /** The VPC. */
  readonly vpc: IVpc;
  /** Where the site proxy's task runs. */
  readonly placement: TaskPlacement;
  /** The S3 gateway endpoint's ID, which the bucket policy names for the site proxy. */
  readonly s3EndpointId: string;
  /** The static build to upload. */
  readonly frontendBuildPath: string;
}

/** `TeamPulse-Frontend`. */
export class FrontendStack extends Stack {
  /**
   * Composes the edge, with `AppUrl`, `Edge` and `BucketName`, plus `DistributionId` behind CloudFront
   * (data-model.md section 2).
   */
  constructor(scope: Construct, id: string, props: FrontendStackProps) {
    super(scope, id, props);
    const bucket = new StaticSiteBucket(this, 'Site').bucket;
    if (props.edge === 'cloudfront') {
      const web = new WebDistribution(this, 'Web', {
        bucket,
        loadBalancerDnsName: props.loadBalancerDnsName,
        originSecret: props.originSecret,
      });
      new SiteUpload(this, 'Upload', { bucket, frontendBuildPath: props.frontendBuildPath, distribution: web.distribution });
      new CfnOutput(this, 'AppUrl', { value: `https://${web.distribution.distributionDomainName}` });
      new CfnOutput(this, 'DistributionId', { value: web.distribution.distributionId });
    } else {
      new SiteProxy(this, 'SiteProxy', {
        placement: props.placement,
        vpc: props.vpc,
        listener: props.listener,
        bucket,
        s3EndpointId: props.s3EndpointId,
      });
      new SiteUpload(this, 'Upload', { bucket, frontendBuildPath: props.frontendBuildPath, distribution: undefined });
      new CfnOutput(this, 'AppUrl', { value: `http://${props.loadBalancerDnsName}` });
    }
    new CfnOutput(this, 'Edge', { value: props.edge });
    new CfnOutput(this, 'BucketName', { value: bucket.bucketName });
  }
}
