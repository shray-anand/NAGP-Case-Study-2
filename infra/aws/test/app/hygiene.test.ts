// Teardown hygiene over the whole app (FR-004, FR-007, SC-008, data-model.md section 12, R13, T089):
// the project tag everywhere, nothing retained, repositories and the bucket emptied on delete.
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp, type StackKey } from '../helpers.ts';

/** Types CloudFormation can't tag, or that inherit the tag of their parent. */
const UNTAGGABLE = new Set([
  'AWS::ApplicationAutoScaling::ScalingPolicy',
  'AWS::CDK::Metadata',
  'AWS::CloudFront::OriginAccessControl',
  'AWS::EC2::NetworkAclEntry',
  'AWS::EC2::Route',
  'AWS::EC2::SecurityGroupEgress',
  'AWS::EC2::SecurityGroupIngress',
  'AWS::EC2::SubnetNetworkAclAssociation',
  'AWS::EC2::SubnetRouteTableAssociation',
  'AWS::EC2::VPCGatewayAttachment',
  'AWS::IAM::Policy',
  'AWS::Lambda::EventInvokeConfig',
  'AWS::Lambda::LayerVersion',
  'AWS::Lambda::Permission',
  'AWS::Logs::MetricFilter',
  'AWS::Logs::QueryDefinition',
  'AWS::Logs::ResourcePolicy',
  'AWS::S3::BucketPolicy',
  'AWS::SQS::QueuePolicy',
  'AWS::SecretsManager::SecretTargetAttachment',
]);

let templates: [StackKey, Template][];

before(() => {
  templates = Object.entries(synthApp().templates) as [StackKey, Template][];
});

/** Every resource of the app, with its stack and logical ID. */
function everyResource() {
  return templates.flatMap(([stack, template]) =>
    Object.entries(template.toJSON().Resources as Record<string, { Type: string; Properties?: Record<string, unknown>; DeletionPolicy?: string; UpdateReplacePolicy?: string }>).map(
      ([id, resource]) => ({ stack, id, resource }),
    ),
  );
}

describe('hygiene', () => {
  it('tags every taggable resource project=teampulse', () => {
    for (const { stack, id, resource } of everyResource()) {
      if (UNTAGGABLE.has(resource.Type) || resource.Type.startsWith('Custom::')) {
        continue;
      }
      const tags = resource.Properties?.Tags;
      const tagged = Array.isArray(tags)
        ? (tags as { Key: string; Value: string }[]).some((t) => t.Key === 'project' && t.Value === 'teampulse')
        : (tags as Record<string, string> | undefined)?.project === 'teampulse';
      assert.ok(tagged, `${stack}/${id} (${resource.Type}) has no project tag`);
    }
  });

  it('retains and snapshots nothing', () => {
    for (const { stack, id, resource } of everyResource()) {
      for (const policy of [resource.DeletionPolicy, resource.UpdateReplacePolicy]) {
        assert.ok(policy === undefined || policy === 'Delete', `${stack}/${id} has ${policy}`);
      }
    }
  });

  it('deletes every log group with its stack', () => {
    const groups = everyResource().filter((r) => r.resource.Type === 'AWS::Logs::LogGroup');
    // Six services, three consumers, the entries, task stops, the bootstrap task and the custom resources' handlers.
    assert.equal(groups.length, 19);
    for (const { stack, id, resource } of groups) {
      assert.equal(resource.DeletionPolicy, 'Delete', `${stack}/${id}`);
      assert.equal(resource.Properties!.RetentionInDays, 7, `${stack}/${id} retention`);
    }
  });

  it('empties the repositories and the bucket on delete', () => {
    const registry = templates.find(([stack]) => stack === 'registry')![1];
    const repositories = resourcesOf(registry, 'AWS::ECR::Repository');
    assert.equal(repositories.length, 6);
    for (const [id, repository] of repositories) {
      assert.equal(repository.Properties!.EmptyOnDelete, true, id);
    }
    const frontend = templates.find(([stack]) => stack === 'frontend')![1];
    const [bucketId] = resourcesOf(frontend, 'AWS::S3::Bucket')[0]!;
    frontend.hasResourceProperties('Custom::S3AutoDeleteObjects', { BucketName: { Ref: bucketId } });
  });
});
