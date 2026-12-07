// What Identity receives from the other stacks, and nothing else (data-model.md section 13, FR-053).
import type { ISecret } from 'aws-cdk-lib/aws-secretsmanager';
import type { PublicApiRoute, ServiceRuntime } from '../service-runtime.ts';

/** Identity's dependencies: its database, the signing key pair and the initial administrator. */
export interface IdentityDependencies {
  /** The cluster, subnets, security group, image and public-address flag. */
  readonly runtime: ServiceRuntime;
  /** The ALB listener and the origin secret. */
  readonly route: PublicApiRoute;
  /** The RDS endpoint's host name. */
  readonly databaseEndpoint: string;
  /** The `identity` database secret (`identity_svc`). */
  readonly databaseSecret: ISecret;
  /** The token signing key's private half, which only Identity reads (D32). */
  readonly signingKeySecret: ISecret;
  /** The initial administrator's password (FR-035). */
  readonly initialAdminSecret: ISecret;
  /** The public signing key, plain configuration (D5). */
  readonly publicSigningKey: string;
  /** The proxies that append to `X-Forwarded-For` in front of Identity: 1 (the ALB) or 2 (CloudFront too). */
  readonly trustedProxyHops: number;
}
