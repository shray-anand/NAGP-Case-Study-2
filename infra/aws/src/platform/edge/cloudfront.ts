// The CloudFront distribution in front of everything (D3, R5, FR-014, FR-015, FR-017): the bucket through OAC
// with the SPA rewrite, `/api/*` to the ALB uncached with the secret origin header, and the upload.
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { RemovalPolicy } from 'aws-cdk-lib';
import {
  AllowedMethods,
  CachePolicy,
  Distribution,
  Function as CloudFrontFunction,
  FunctionCode,
  FunctionEventType,
  FunctionRuntime,
  HttpVersion,
  OriginProtocolPolicy,
  OriginRequestPolicy,
  PriceClass,
  ResponseHeadersPolicy,
  ViewerProtocolPolicy,
} from 'aws-cdk-lib/aws-cloudfront';
import { HttpOrigin, S3BucketOrigin } from 'aws-cdk-lib/aws-cloudfront-origins';
import { LogGroup, RetentionDays } from 'aws-cdk-lib/aws-logs';
import type { IBucket } from 'aws-cdk-lib/aws-s3';
import { BucketDeployment, Source } from 'aws-cdk-lib/aws-s3-deployment';
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import { Construct } from 'constructs';
import { ORIGIN_HEADER } from '../../config/names.ts';

/** The CloudFront Function's source, next to this file. */
export const SPA_REWRITE_FILE = join(dirname(fileURLToPath(import.meta.url)), 'spa-rewrite.js');

/** The SPA fallback page SvelteKit's static adapter writes (FR-017). */
export const FALLBACK_PAGE = '200.html';

/** What the distribution serves. */
export interface WebDistributionProps {
  /** The static site bucket. */
  readonly bucket: IBucket;
  /** The ALB's DNS name, the `/api/*` origin. */
  readonly loadBalancerDnsName: string;
  /** The `X-Origin-Verify` secret. */
  readonly originSecret: ISecret;
  /** The static build to upload. */
  readonly frontendBuildPath: string;
}

/** The distribution and the upload of the static build. */
export class WebDistribution extends Construct {
  /** The distribution; its `*.cloudfront.net` name is the app's HTTPS address. */
  readonly distribution: Distribution;

  /** Creates the function, the distribution and the upload. */
  constructor(scope: Construct, id: string, props: WebDistributionProps) {
    super(scope, id);
    const spaRewrite = new CloudFrontFunction(this, 'SpaRewrite', {
      code: FunctionCode.fromFile({ filePath: SPA_REWRITE_FILE }),
      runtime: FunctionRuntime.JS_2_0,
      comment: 'App routes to /200.html (R5)',
    });

    this.distribution = new Distribution(this, 'Distribution', {
      comment: 'TeamPulse',
      priceClass: PriceClass.PRICE_CLASS_100,
      httpVersion: HttpVersion.HTTP2_AND_3,
      defaultRootObject: FALLBACK_PAGE,
      defaultBehavior: {
        origin: S3BucketOrigin.withOriginAccessControl(props.bucket),
        viewerProtocolPolicy: ViewerProtocolPolicy.REDIRECT_TO_HTTPS,
        cachePolicy: CachePolicy.CACHING_OPTIMIZED,
        responseHeadersPolicy: ResponseHeadersPolicy.SECURITY_HEADERS,
        functionAssociations: [{ function: spaRewrite, eventType: FunctionEventType.VIEWER_REQUEST }],
      },
      additionalBehaviors: {
        '/api/*': {
          // D3: no custom domain, so the ALB holds no certificate; the hop is HTTP (plan, Complexity Tracking).
          origin: new HttpOrigin(props.loadBalancerDnsName, {
            protocolPolicy: OriginProtocolPolicy.HTTP_ONLY,
            httpPort: 80,
            customHeaders: { [ORIGIN_HEADER]: props.originSecret.secretValue.unsafeUnwrap() },
          }),
          viewerProtocolPolicy: ViewerProtocolPolicy.REDIRECT_TO_HTTPS,
          allowedMethods: AllowedMethods.ALLOW_ALL,
          cachePolicy: CachePolicy.CACHING_DISABLED,
          // Every viewer header but Host, so Authorization, X-Correlation-ID and traceparent reach the services.
          originRequestPolicy: OriginRequestPolicy.ALL_VIEWER_EXCEPT_HOST_HEADER,
        },
      },
    });

    new BucketDeployment(this, 'Upload', {
      sources: [Source.asset(props.frontendBuildPath)],
      destinationBucket: props.bucket,
      prune: true,
      memoryLimit: 512,
      // FR-017: every deployment invalidates, so visitors get the new entry page at once.
      distribution: this.distribution,
      distributionPaths: ['/*'],
      logGroup: new LogGroup(this, 'UploadLogs', { retention: RetentionDays.ONE_WEEK, removalPolicy: RemovalPolicy.DESTROY }),
    });
  }
}
