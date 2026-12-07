// The Services stack (D30): the cluster, the ALB, the database bootstrap and the six services, each
// given only its own dependencies (FR-053). Adding a service is a folder plus one block here (R18).
import { Annotations, CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { ISecurityGroup, IVpc, SubnetSelection } from 'aws-cdk-lib/aws-ec2';
import type { IRepository } from 'aws-cdk-lib/aws-ecr';
import type { IEventBus } from 'aws-cdk-lib/aws-events';
import type { IQueue } from 'aws-cdk-lib/aws-sqs';
import type { Construct } from 'constructs';
import type { TeamPulseService } from '../building-blocks/teampulse-service.ts';
import { TABLE_NAMES, type ServiceName } from '../config/names.ts';
import type { Edge, Egress, LambdaRuntimeName } from '../config/settings.ts';
import { TeamPulseCluster } from '../platform/compute/cluster.ts';
import { DatabaseBootstrap } from '../platform/data/database-bootstrap.ts';
import { LoadBalancer } from '../platform/edge/load-balancer.ts';
import { ChallengeService } from '../services/challenge/challenge-service.ts';
import { HabitService } from '../services/habit/habit-service.ts';
import { TRUSTED_PROXY_HOPS } from '../services/identity/container.ts';
import { IdentityService } from '../services/identity/identity-service.ts';
import { InsightService } from '../services/insight/insight-service.ts';
import { NotificationService } from '../services/notification/notification-service.ts';
import type { PublicApiRoute, ServiceRuntime, TaskPlacement } from '../services/service-runtime.ts';
import { TrackingService } from '../services/tracking/tracking-service.ts';
import type { DataStack } from './data-stack.ts';

/** The tag used when `imageTag` is missing, alongside an error that stops deploying this stack. */
export const MISSING_IMAGE_TAG = 'missing-image-tag';

/** The Services stack's inputs. */
export interface ServicesStackProps extends StackProps {
  /** The D13 variant: tasks get public addresses only with `public` (FR-006). */
  readonly egress: Egress;
  /** The edge variant: the API rules require the origin header only behind CloudFront (D36). */
  readonly edge: Edge;
  /** The image tag every repository holds (R2); required to deploy this stack. */
  readonly imageTag: string | undefined;
  /** The bootstrap handlers' runtime (R1). */
  readonly lambdaRuntime: LambdaRuntimeName;
  /** The repositories by service. */
  readonly repositories: Readonly<Record<ServiceName, IRepository>>;
  /** The network. */
  readonly network: {
    readonly vpc: IVpc;
    readonly publicSubnets: SubnetSelection;
    readonly appSubnets: SubnetSelection;
    readonly albSecurityGroup: ISecurityGroup;
    readonly servicesSecurityGroup: ISecurityGroup;
  };
  /** The data tier. */
  readonly data: Pick<
    DataStack,
    'databaseEndpoint' | 'masterSecret' | 'databaseSecrets' | 'initialAdminSecret' | 'originSecret' | 'signingKeySecret' | 'publicSigningKey' | 'table'
  >;
  /** The bus and the worker's queues. */
  readonly eventing: {
    readonly bus: IEventBus;
    readonly notificationQueue: IQueue;
    readonly notificationDeadLetterQueue: IQueue;
  };
}

/** `TeamPulse-Services`. */
export class ServicesStack extends Stack {
  /** The six services, as monitoring sees them. */
  readonly services: readonly TeamPulseService[];
  /** The ALB and its listener. */
  readonly loadBalancer: LoadBalancer;
  /** The cluster and its namespace. */
  readonly cluster: TeamPulseCluster;
  /** The worker's entry log group, `/teampulse/notifications`. */
  readonly notificationEntries: NotificationService['entries'];
  /** Where the tasks run, which the site proxy shares (D36). */
  readonly placement: TaskPlacement;

  /** Composes the request path and the worker. */
  constructor(scope: Construct, id: string, props: ServicesStackProps) {
    super(scope, id, props);
    const { network, data, eventing } = props;
    if (props.imageTag === undefined) {
      Annotations.of(this).addError('imageTag is required: deploy with npm run deploy -w @teampulse/aws, or pass -c imageTag=<tag>');
    }
    const imageTag = props.imageTag ?? MISSING_IMAGE_TAG;
    const assignPublicIp = props.egress === 'public';

    this.cluster = new TeamPulseCluster(this, 'Cluster', network.vpc);
    this.loadBalancer = new LoadBalancer(this, 'LoadBalancer', network.vpc, network.publicSubnets, network.albSecurityGroup);
    const bootstrap = new DatabaseBootstrap(this, 'DatabaseBootstrap', {
      cluster: this.cluster.cluster,
      subnets: network.appSubnets,
      securityGroup: network.servicesSecurityGroup,
      assignPublicIp,
      databaseEndpoint: data.databaseEndpoint,
      masterSecret: data.masterSecret,
      databaseSecrets: data.databaseSecrets,
      runtime: props.lambdaRuntime,
    });

    this.placement = {
      cluster: this.cluster.cluster,
      subnets: network.appSubnets,
      securityGroup: network.servicesSecurityGroup,
      assignPublicIp,
    };
    const runtime = (service: ServiceName): ServiceRuntime => ({
      ...this.placement,
      imageTag,
      repository: props.repositories[service],
    });
    const route: PublicApiRoute = {
      listener: this.loadBalancer.listener,
      originSecret: props.edge === 'cloudfront' ? data.originSecret : undefined,
    };

    const identity = new IdentityService(this, 'Identity', {
      runtime: runtime('identity'),
      route,
      databaseEndpoint: data.databaseEndpoint,
      databaseSecret: data.databaseSecrets.identity,
      signingKeySecret: data.signingKeySecret,
      initialAdminSecret: data.initialAdminSecret,
      publicSigningKey: data.publicSigningKey,
      trustedProxyHops: TRUSTED_PROXY_HOPS[props.edge],
    });
    const habit = new HabitService(this, 'Habit', {
      runtime: runtime('habit'),
      route,
      databaseEndpoint: data.databaseEndpoint,
      databaseSecret: data.databaseSecrets.habit,
      publicSigningKey: data.publicSigningKey,
      bus: eventing.bus,
      serviceConnectNamespace: this.cluster.namespace,
    });
    const tracking = new TrackingService(this, 'Tracking', {
      runtime: runtime('tracking'),
      route,
      databaseEndpoint: data.databaseEndpoint,
      databaseSecret: data.databaseSecrets.tracking,
      publicSigningKey: data.publicSigningKey,
      bus: eventing.bus,
      streaksTable: data.table(TABLE_NAMES.trackingStreaks),
      serviceConnectNamespace: this.cluster.namespace,
    });
    const challenge = new ChallengeService(this, 'Challenge', {
      runtime: runtime('challenge'),
      route,
      databaseEndpoint: data.databaseEndpoint,
      databaseSecret: data.databaseSecrets.challenge,
      publicSigningKey: data.publicSigningKey,
      bus: eventing.bus,
      progressTable: data.table(TABLE_NAMES.challengeProgress),
    });
    const insight = new InsightService(this, 'Insight', {
      runtime: runtime('insight'),
      route,
      publicSigningKey: data.publicSigningKey,
      userDailyTable: data.table(TABLE_NAMES.insightUserDaily),
      teamDailyTable: data.table(TABLE_NAMES.insightTeamDaily),
    });
    const notification = new NotificationService(this, 'Notification', {
      runtime: runtime('notification'),
      queue: eventing.notificationQueue,
      deadLetterQueue: eventing.notificationDeadLetterQueue,
      remindersTable: data.table(TABLE_NAMES.notificationReminders),
    });
    this.notificationEntries = notification.entries;

    this.services = [identity, habit, tracking, challenge, insight, notification];
    for (const service of this.services) {
      // FR-024: no service starts before its database and login exist.
      service.service.node.addDependency(bootstrap.resource);
    }
    // Habit's Service Connect server exists before Event Tracking's client looks for it.
    tracking.service.node.addDependency(habit.service);

    new CfnOutput(this, 'LoadBalancerDnsName', { value: this.loadBalancer.loadBalancer.loadBalancerDnsName });
    new CfnOutput(this, 'ClusterName', { value: this.cluster.cluster.clusterName });
  }
}
