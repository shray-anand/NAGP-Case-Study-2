// The project tag and the teardown policy on everything the app creates (FR-004, FR-007, R13): the
// leftovers report lists by the tag, and `cdk destroy` leaves nothing behind.
import { Aspects, CfnResource, RemovalPolicies, Tags, TagManager, type IAspect } from 'aws-cdk-lib';
import type { IConstruct } from 'constructs';
import { PROJECT_TAG } from '../config/names.ts';

/** The taggable types the CDK's own provider singletons create as raw CloudFormation resources. */
export const RAW_TAGGABLE_TYPES: ReadonlySet<string> = new Set(['AWS::IAM::Role', 'AWS::Lambda::Function']);

/** Tags `project=teampulse` on every construct of `app` and makes every resource deletable with its stack. */
export function applyProjectHygiene(app: IConstruct): void {
  Tags.of(app).add(PROJECT_TAG.key, PROJECT_TAG.value);
  Aspects.of(app).add(new TagRawResources());
  // R13: DESTROY everywhere, including log groups the CDK's singletons create with RETAIN.
  RemovalPolicies.of(app).destroy();
}

/** Adds the project tag to raw roles and functions, which the Tags aspect can't reach. */
class TagRawResources implements IAspect {
  /** Overrides `Tags` on a raw resource of a taggable type that has no tag manager. */
  visit(node: IConstruct): void {
    if (node instanceof CfnResource && RAW_TAGGABLE_TYPES.has(node.cfnResourceType) && !TagManager.isTaggable(node)) {
      node.addPropertyOverride('Tags', [{ Key: PROJECT_TAG.key, Value: PROJECT_TAG.value }]);
    }
  }
}
