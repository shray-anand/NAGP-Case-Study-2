// The site proxy, the `alb` edge's static file server (D36, FR-017): one nginx Fargate task behind the
// ALB's catch-all rule, reading the private bucket only through the VPC's S3 gateway endpoint.
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import type { IVpc } from 'aws-cdk-lib/aws-ec2';
import { Platform } from 'aws-cdk-lib/aws-ecr-assets';
import { ContainerImage, type FargateService as EcsFargateService } from 'aws-cdk-lib/aws-ecs';
import type { IApplicationListener } from 'aws-cdk-lib/aws-elasticloadbalancingv2';
import { AnyPrincipal, Effect, PolicyStatement } from 'aws-cdk-lib/aws-iam';
import type { IBucket } from 'aws-cdk-lib/aws-s3';
import { Construct } from 'constructs';
import { FargateService } from '../../building-blocks/fargate-service.ts';
import { LoadBalancerRoute } from '../../building-blocks/load-balancer-route.ts';
import { ServiceScaling } from '../../building-blocks/service-scaling.ts';
import { TaskRoles } from '../../building-blocks/task-roles.ts';
import type { TaskPlacement } from '../../services/service-runtime.ts';

/** The image's folder: its Dockerfile and the nginx configuration template. */
export const SITE_PROXY_IMAGE_DIR = join(dirname(fileURLToPath(import.meta.url)), '../../../site-proxy');

/** The proxy's name: its ECS service, container, task family and log group. */
export const SITE_PROXY_NAME = 'site-proxy';

/** The catch-all rule's priority, after every service's rule (data-model.md section 6). */
export const SITE_PROXY_RULE_PRIORITY = 1000;

/** What the proxy needs. */
export interface SiteProxyProps {
  /** The cluster, the app subnets, `svc-sg` and the public-address flag. */
  readonly placement: TaskPlacement;
  /** The VPC the target group is in. */
  readonly vpc: IVpc;
  /** The ALB's HTTP listener. */
  readonly listener: IApplicationListener;
  /** The static site bucket. */
  readonly bucket: IBucket;
  /** The S3 gateway endpoint's ID, the only place the bucket's unsigned reads may come from. */
  readonly s3EndpointId: string;
}

/** The proxy's task, route, scaling and its read access to the bucket. */
export class SiteProxy extends Construct {
  /** The ECS service. */
  readonly service: EcsFargateService;

  /** Creates everything for the proxy. */
  constructor(scope: Construct, id: string, props: SiteProxyProps) {
    super(scope, id);
    // The task role is empty: the reads are unsigned and admitted by the bucket policy below.
    const roles = new TaskRoles(this, 'Roles', SITE_PROXY_NAME, []);
    const deployment = new FargateService(this, 'Deployment', {
      name: SITE_PROXY_NAME,
      runtime: props.placement,
      // Built and pushed by `cdk deploy` to the CDK's asset repository (D34: ARM64).
      image: ContainerImage.fromAsset(SITE_PROXY_IMAGE_DIR, { platform: Platform.LINUX_ARM64 }),
      environment: { SITE_BUCKET_HOST: props.bucket.bucketRegionalDomainName },
      secrets: {},
      executionRole: roles.executionRole,
      taskRole: roles.taskRole,
      loadBalanced: true,
    });
    this.service = deployment.service;

    const route = new LoadBalancerRoute(this, 'Route', {
      route: { listener: props.listener, originSecret: undefined },
      vpc: props.vpc,
      service: deployment.service,
      priority: SITE_PROXY_RULE_PRIORITY,
      pathPatterns: ['/*'],
    });
    new ServiceScaling(this, 'Scaling', deployment.service, route.targetGroup);

    // D36: a condition on aws:SourceVpce keeps the policy non-public, so Block Public Access stays on.
    props.bucket.addToResourcePolicy(
      new PolicyStatement({
        effect: Effect.ALLOW,
        principals: [new AnyPrincipal()],
        actions: ['s3:GetObject'],
        resources: [props.bucket.arnForObjects('*')],
        conditions: { StringEquals: { 'aws:SourceVpce': props.s3EndpointId } },
      }),
    );
  }
}
