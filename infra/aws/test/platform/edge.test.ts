// The edge: the private bucket, the upload and the ALB's default answer, then either the site proxy
// behind the ALB (D36) or the distribution's two behaviors (FR-014 to FR-018, D3, R5, T025).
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
let site: Template;
let siteServices: Template;
let config: Record<string, unknown> & {
  DefaultCacheBehavior: Record<string, unknown>;
  CacheBehaviors: Record<string, unknown>[];
  Origins: Record<string, unknown>[];
};

before(() => {
  const alb = synthApp().templates;
  site = alb.frontend;
  siteServices = alb.services;
  const { templates } = synthApp({ edge: 'cloudfront' });
  frontend = templates.frontend;
  services = templates.services;
  const [, distribution] = resourcesOf(frontend, 'AWS::CloudFront::Distribution')[0]!;
  config = distribution.Properties!.DistributionConfig as typeof config;
});

/** The bucket policy's statements. */
function bucketStatements(template: Template): Record<string, unknown>[] {
  const [, policy] = resourcesOf(template, 'AWS::S3::BucketPolicy')[0]!;
  return (policy.Properties!.PolicyDocument as { Statement: Record<string, unknown>[] }).Statement;
}

describe('edge: the ALB with the site proxy (D36)', () => {
  it('keeps the bucket private and admits unsigned reads only through the S3 gateway endpoint', () => {
    site.hasResourceProperties('AWS::S3::Bucket', {
      PublicAccessBlockConfiguration: { BlockPublicAcls: true, BlockPublicPolicy: true, IgnorePublicAcls: true, RestrictPublicBuckets: true },
    });
    const statements = bucketStatements(site);
    assert.ok(statements.some((s) => s.Effect === 'Deny' && JSON.stringify(s.Condition) === JSON.stringify({ Bool: { 'aws:SecureTransport': 'false' } })));
    const reads = statements.filter((s) => s.Effect === 'Allow' && s.Action === 's3:GetObject');
    assert.equal(reads.length, 1);
    assert.deepEqual(reads[0]!.Principal, { AWS: '*' });
    assert.match(JSON.stringify(reads[0]!.Condition), /^\{"StringEquals":\{"aws:SourceVpce":\{"Fn::GetStackOutput":.*TeamPulse-Network.*NetworkVpcS3/);
    assert.match(JSON.stringify(reads[0]!.Resource), /SiteBucket.*\/\*/);
  });

  it('creates no CloudFront resource and no prefix-list lookup', () => {
    for (const type of ['AWS::CloudFront::Distribution', 'AWS::CloudFront::Function', 'AWS::CloudFront::OriginAccessControl']) {
      site.resourceCountIs(type, 0);
    }
  });

  it('runs one ARM64 nginx task from a CDK-built image, given only the bucket host name', () => {
    const [, definition] = resourcesOf(site, 'AWS::ECS::TaskDefinition')[0]!;
    const props = definition.Properties!;
    assert.equal(props.Family, 'teampulse-site-proxy');
    assert.deepEqual(props.RuntimePlatform, { CpuArchitecture: 'ARM64', OperatingSystemFamily: 'LINUX' });
    const container = (props.ContainerDefinitions as Record<string, unknown>[])[0]!;
    assert.match(JSON.stringify(container.Image), /container-assets/);
    const environment = container.Environment as { Name: string; Value: unknown }[];
    assert.deepEqual(environment.map((e) => e.Name), ['SITE_BUCKET_HOST']);
    assert.match(JSON.stringify(environment[0]!.Value), /SiteBucket.*RegionalDomainName/);
    assert.equal(container.Secrets, undefined);
    site.hasResourceProperties('AWS::ECS::Service', { ServiceName: 'site-proxy', DesiredCount: 1 });
  });

  it('takes every path no service rule matches, at priority 1000, with no header condition', () => {
    const rules = resourcesOf(site, 'AWS::ElasticLoadBalancingV2::ListenerRule');
    assert.equal(rules.length, 1);
    const rule = rules[0]![1].Properties!;
    assert.equal(rule.Priority, 1000);
    assert.deepEqual(rule.Conditions, [{ Field: 'path-pattern', PathPatternConfig: { Values: ['/*'] } }]);
    site.hasResourceProperties('AWS::ElasticLoadBalancingV2::TargetGroup', { Port: 8080, TargetType: 'ip', HealthCheckPath: '/health' });
  });

  it('forwards the services\' paths without the origin header', () => {
    const rules = resourcesOf(siteServices, 'AWS::ElasticLoadBalancingV2::ListenerRule');
    assert.equal(rules.length, 5);
    for (const [, rule] of rules) {
      assert.deepEqual((rule.Properties!.Conditions as { Field: string }[]).map((c) => c.Field), ['path-pattern']);
    }
  });

  it('uploads the build with pruning and invalidates nothing', () => {
    site.hasResourceProperties('Custom::CDKBucketDeployment', { Prune: true, DistributionPaths: Match.absent() });
  });

  it('outputs the ALB\'s HTTP address as the app URL, and the edge', () => {
    site.hasOutput('AppUrl', { Value: { 'Fn::Join': ['', ['http://', Match.anyValue()]] } });
    assert.match(JSON.stringify(site.toJSON().Outputs.AppUrl.Value), /TeamPulse-Services.*DNSName/);
    site.hasOutput('Edge', { Value: 'alb' });
    assert.equal(site.toJSON().Outputs.DistributionId, undefined);
  });
});

describe('edge: CloudFront (D3)', () => {
  it('keeps the bucket private, TLS only, readable only by the distribution through OAC', () => {
    frontend.hasResourceProperties('AWS::S3::Bucket', {
      PublicAccessBlockConfiguration: { BlockPublicAcls: true, BlockPublicPolicy: true, IgnorePublicAcls: true, RestrictPublicBuckets: true },
    });
    const statements = bucketStatements(frontend);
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

  it('outputs the app URL and the edge (data-model.md section 2)', () => {
    frontend.hasOutput('AppUrl', { Value: { 'Fn::Join': ['', ['https://', { 'Fn::GetAtt': [Match.anyValue(), 'DomainName'] }]] } });
    frontend.hasOutput('Edge', { Value: 'cloudfront' });
  });

  it('answers 403 at the ALB for anything no rule matches, with the ALB as the edge too', () => {
    siteServices.hasResourceProperties('AWS::ElasticLoadBalancingV2::Listener', {
      DefaultActions: [{ Type: 'fixed-response', FixedResponseConfig: Match.objectLike({ StatusCode: '403' }) }],
    });
  });
});
