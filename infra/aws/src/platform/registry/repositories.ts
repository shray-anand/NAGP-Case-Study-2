// The six ECR repositories, `teampulse/<service>` (FR-020, R2, data-model.md section 3): scanned on
// push, tag-immutable, the last 3 images kept, emptied and deleted with the stack (FR-004).
import { RemovalPolicy } from 'aws-cdk-lib';
import { Repository, TagMutability, type IRepository } from 'aws-cdk-lib/aws-ecr';
import { Construct } from 'constructs';
import { repositoryName, SERVICE_NAMES, type ServiceName } from '../../config/names.ts';

/** One repository per service. */
export class ServiceRepositories extends Construct {
  /** The repositories by service. */
  readonly byService: Readonly<Record<ServiceName, IRepository>>;

  /** Creates the six repositories. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    const repositories: Partial<Record<ServiceName, IRepository>> = {};
    for (const service of SERVICE_NAMES) {
      repositories[service] = new Repository(this, service, {
        repositoryName: repositoryName(service),
        imageScanOnPush: true,
        imageTagMutability: TagMutability.IMMUTABLE,
        lifecycleRules: [{ description: 'Keep the last 3 images', maxImageCount: 3 }],
        emptyOnDelete: true,
        removalPolicy: RemovalPolicy.DESTROY,
      });
    }
    this.byService = repositories as Record<ServiceName, IRepository>;
  }
}
