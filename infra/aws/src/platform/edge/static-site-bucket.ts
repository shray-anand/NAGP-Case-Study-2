// The private bucket the static build lives in (D3, D36, R5): no public access, TLS only, read by
// CloudFront through Origin Access Control or by the site proxy through the S3 gateway endpoint,
// emptied and deleted with the stack (FR-004).
import { RemovalPolicy } from 'aws-cdk-lib';
import { BlockPublicAccess, Bucket, BucketEncryption } from 'aws-cdk-lib/aws-s3';
import { Construct } from 'constructs';

/** The static site bucket. */
export class StaticSiteBucket extends Construct {
  /** The bucket, with a generated name. */
  readonly bucket: Bucket;

  /** Creates the bucket. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    this.bucket = new Bucket(this, 'Bucket', {
      blockPublicAccess: BlockPublicAccess.BLOCK_ALL,
      enforceSSL: true,
      encryption: BucketEncryption.S3_MANAGED,
      versioned: false,
      autoDeleteObjects: true,
      removalPolicy: RemovalPolicy.DESTROY,
    });
  }
}
