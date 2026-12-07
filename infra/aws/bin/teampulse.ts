// The CDK app's composition root (D30, R1, R2, R13): reads the settings, creates the seven stacks in
// order, tags everything `project=teampulse` and makes it deletable (FR-007). Environment-agnostic (FR-044).
import { App } from 'aws-cdk-lib';
import { applyProjectHygiene } from '../src/building-blocks/project-hygiene.ts';
import { STACK_NAMES } from '../src/config/names.ts';
import { readSettings, type Settings } from '../src/config/settings.ts';
import { readRouting, readSchedules, readTables } from '../src/config/shared-files.ts';
import { DataStack } from '../src/stacks/data-stack.ts';
import { EventingStack } from '../src/stacks/eventing-stack.ts';
import { FrontendStack } from '../src/stacks/frontend-stack.ts';
import { MonitoringStack } from '../src/stacks/monitoring-stack.ts';
import { NetworkStack } from '../src/stacks/network-stack.ts';
import { RegistryStack } from '../src/stacks/registry-stack.ts';
import { ServicesStack } from '../src/stacks/services-stack.ts';

/** The seven stacks of one deployment. */
export interface TeamPulseStacks {
  /** The settings they were built with. */
  readonly settings: Settings;
  /** `TeamPulse-Registry`. */
  readonly registry: RegistryStack;
  /** `TeamPulse-Network`. */
  readonly network: NetworkStack;
  /** `TeamPulse-Data`. */
  readonly data: DataStack;
  /** `TeamPulse-Eventing`. */
  readonly eventing: EventingStack;
  /** `TeamPulse-Services`. */
  readonly services: ServicesStack;
  /** `TeamPulse-Frontend`. */
  readonly frontend: FrontendStack;
  /** `TeamPulse-Monitoring`. */
  readonly monitoring: MonitoringStack;
}

/** Builds every stack on `app` from its context values; tests call this with their own `App`. */
export function compose(app: App): TeamPulseStacks {
  const schedules = readSchedules();
  const settings = readSettings(app.node.getAllContext() as Record<string, unknown>, schedules);
  applyProjectHygiene(app);

  const registry = new RegistryStack(app, STACK_NAMES.registry);
  const network = new NetworkStack(app, STACK_NAMES.network, { egress: settings.egress, edge: settings.edge });
  const data = new DataStack(app, STACK_NAMES.data, {
    vpc: network.vpc,
    dataSubnets: network.dataSubnets,
    databaseSecurityGroup: network.databaseSecurityGroup,
    tables: readTables(),
    lambdaRuntime: settings.lambdaRuntime,
  });
  const eventing = new EventingStack(app, STACK_NAMES.eventing, {
    data,
    routing: readRouting(),
    schedules,
    scheduleExpressions: settings.scheduleExpressions,
    lambdaRuntime: settings.lambdaRuntime,
  });
  const services = new ServicesStack(app, STACK_NAMES.services, {
    egress: settings.egress,
    edge: settings.edge,
    imageTag: settings.imageTag,
    lambdaRuntime: settings.lambdaRuntime,
    repositories: registry.repositories,
    network,
    data,
    eventing,
  });
  const frontend = new FrontendStack(app, STACK_NAMES.frontend, {
    edge: settings.edge,
    loadBalancerDnsName: services.loadBalancer.loadBalancer.loadBalancerDnsName,
    listener: services.loadBalancer.listener,
    originSecret: data.originSecret,
    vpc: network.vpc,
    placement: services.placement,
    s3EndpointId: network.s3EndpointId,
    frontendBuildPath: settings.frontendBuildPath,
  });
  const monitoring = new MonitoringStack(app, STACK_NAMES.monitoring, {
    services: services.services,
    loadBalancer: services.loadBalancer.loadBalancer,
    clusterArn: services.cluster.cluster.clusterArn,
    notificationQueue: eventing.notificationQueue,
    notificationDeadLetterQueue: eventing.notificationDeadLetterQueue,
    consumers: eventing.consumers,
    notificationEntries: services.notificationEntries,
  });

  data.addStackDependency(network);
  eventing.addStackDependency(data);
  services.addStackDependency(registry);
  services.addStackDependency(eventing);
  frontend.addStackDependency(network);
  frontend.addStackDependency(services);
  monitoring.addStackDependency(services);
  return { settings, registry, network, data, eventing, services, frontend, monitoring };
}

if (import.meta.main) {
  const app = new App();
  compose(app);
  app.synth();
}
