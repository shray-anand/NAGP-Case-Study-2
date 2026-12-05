// The Registry stack (D30, R2): the six ECR repositories, deployed first and on their own so the
// images exist before any service starts (spec edge case "first deployment before any image exists").
import { CfnOutput, Stack, type StackProps } from 'aws-cdk-lib';
import type { IRepository } from 'aws-cdk-lib/aws-ecr';
import type { Construct } from 'constructs';
import { SERVICE_NAMES, type ServiceName } from '../config/names.ts';
import { ServiceRepositories } from '../platform/registry/repositories.ts';

/** `TeamPulse-Registry`. */
export class RegistryStack extends Stack {
  /** The repositories by service. */
  readonly repositories: Readonly<Record<ServiceName, IRepository>>;

  /** Composes the repositories and outputs `RepositoryUri<Service>` (data-model.md section 2). */
  constructor(scope: Construct, id: string, props?: StackProps) {
    super(scope, id, props);
    this.repositories = new ServiceRepositories(this, 'Repositories').byService;
    for (const service of SERVICE_NAMES) {
      new CfnOutput(this, `RepositoryUri${capitalize(service)}`, { value: this.repositories[service].repositoryUri });
    }
  }
}

function capitalize(value: string): string {
  return value.charAt(0).toUpperCase() + value.slice(1);
}
