// The edge: the private bucket, the distribution's two behaviors, the upload and the ALB's default
// answer (FR-014 to FR-018, D3, R5, T025).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { Match, type Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp } from '../helpers.ts';

/** CloudFront's managed policy IDs (R5). */
const MANAGED = {
  cachingOptimized: '658327ea-f89d-4fab-a63d-7e88639e58f6',
  cachingDisabled: '4135ea2d-6df8-44a3-9df3-4b5a84be39ad',
  allViewerExceptHostHeader: 'b689b0a8-53d0-40ab-baf2-68738e2966ac',
} as const;

let frontend: Template;
let services: Template;
let config: Record<string, unknown> & {
  DefaultCacheBehavior: Record<string, unknown>;
  CacheBehaviors: Record<string, unknown>[];
  Origins: Record<string, unknown>[];
};

before(() => {
  const { templates } = synthApp();
  frontend = templates.frontend;
  services = templates.services;
  const [, distribution] = resourcesOf(frontend, 'AWS::CloudFront::Distribution')[0]!;
  config = distribution.Properties!.DistributionConfig as typeof config;
});

describe('edge', () => {
  it('keeps the bucket private, TLS only, readable only by the distribution through OAC', () => {
    frontend.hasResourceProperties('AWS::S3::Bucket', {
      PublicAccessBlockConfiguration: { BlockPublicAcls: true, BlockPublicPolicy: true, IgnorePublicAcls: true, RestrictPublicBuckets: true },
    });
    const [, policy] = resourcesOf(frontend, 'AWS::S3::BucketPolicy')[0]!;
    const statements = (policy.Properties!.PolicyDocument as { Statement: Record<string, unknown>[] }).Statement;
    assert.ok(statements.some((s) => s.Effect === 'Deny' && JSON.stringify(s.Condition) === JSON.stringify({ Bool: { 'aws:SecureTransport': 'false' } })));
    const reads = statements.filter((s) => s.Effect === 'Allow' && s.Action === 's3:GetObject');
    assert.equal(reads.length, 1);
    assert.deepEqual(reads[0]!.Principal, { Service: 'cloudfront.amazonaws.com' });
    assert.match(JSON.stringify(reads[0]!.Condition), /AWS:SourceArn.*distribution/);
    assert.ok(!statements.some((s) => JSON.stringify(s.Principal) === JSON.stringify({ AWS: '*' }) && s.Effect === 'Allow'));
    frontend.resourceCountIs('AWS::CloudFront::OriginAccessControl', 1);
    frontend.resourceCountIs('AWS::CloudFront::CloudFrontOriginAccessIdentity', 0);
    const s3Origin = config.Origins.find((o) => o.S3OriginConfig !== undefined)!;
    assert.ok(s3Origin.OriginAccessControlId);
  });

  it('serves the static files cached, over HTTPS, with the SPA function on viewer request', () => {
    const behavior = config.DefaultCacheBehavior;
    assert.equal(behavior.CachePolicyId, MANAGED.cachingOptimized);
    assert.equal(behavior.ViewerProtocolPolicy, 'redirect-to-https');
    assert.deepEqual(
      (behavior.FunctionAssociations as { EventType: string }[]).map((f) => f.EventType),
      ['viewer-request'],
    );
    assert.equal(config.DefaultRootObject, '200.html');
    frontend.hasResourceProperties('AWS::CloudFront::Function', { FunctionConfig: Match.objectLike({ Runtime: 'cloudfront-js-2.0' }) });
  });

  it('sends /api/* to the ALB over HTTP, uncached, with every method and the origin header', () => {
    assert.equal(config.CacheBehaviors.length, 1);
    const api = config.CacheBehaviors[0]!;
    assert.equal(api.PathPattern, '/api/*');
    assert.equal(api.CachePolicyId, MANAGED.cachingDisabled);
    assert.equal(api.OriginRequestPolicyId, MANAGED.allViewerExceptHostHeader);
    assert.equal(api.ViewerProtocolPolicy, 'redirect-to-https');
    assert.deepEqual([...(api.AllowedMethods as string[])].sort(), ['DELETE', 'GET', 'HEAD', 'OPTIONS', 'PATCH', 'POST', 'PUT']);
    const origin = config.Origins.find((o) => o.Id === api.TargetOriginId)!;
    assert.equal((origin.CustomOriginConfig as { OriginProtocolPolicy: string }).OriginProtocolPolicy, 'http-only');
    assert.match(JSON.stringify(origin.DomainName), /TeamPulse-Services.*DNSName/);
    const headers = origin.OriginCustomHeaders as { HeaderName: string; HeaderValue: unknown }[];
    assert.deepEqual(headers.map((h) => h.HeaderName), ['X-Origin-Verify']);
    // A dynamic reference: CloudFormation resolves the value; the template holds none (FR-034).
    assert.match(JSON.stringify(headers[0]!.HeaderValue), /^\{"Fn::Join":\["",\["\{\{resolve:secretsmanager:.*SecretsOriginHeader.*:SecretString:::\}\}"\]\]\}$/);
  });

  it('uploads the build with pruning and invalidates everything', () => {
    frontend.hasResourceProperties('Custom::CDKBucketDeployment', { Prune: true, DistributionPaths: ['/*'] });
  });

  it('answers 403 at the ALB for anything no service rule matches', () => {
    services.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', {
      Port: 80,
      Protocol: 'HTTP',
      DefaultActions: [{ Type: 'fixed-response', FixedResponseConfig: Match.objectLike({ StatusCode: '403' }) }],
    });
  });

  it('outputs the app URL (data-model.md section 2)', () => {
    frontend.hasOutput('AppUrl', { Value: { 'Fn::Join': ['', ['https://', { 'Fn::GetAtt': [Match.anyValue(), 'DomainName'] }]] } });
  });
});
