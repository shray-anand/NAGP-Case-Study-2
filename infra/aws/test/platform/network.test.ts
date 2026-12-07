// The network of the assignment variant (FR-008 to FR-013, data-model.md section 4, T012, T076), with the
// ALB as the edge (D36) and, last, behind CloudFront (D3).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { Match, type Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp } from '../helpers.ts';
import { defaultRoute, naclAssociations, naclEntries, subnets } from './network-support.ts';

let network: Template;
let behindCloudFront: Template;

before(() => {
  network = synthApp().templates.network;
  behindCloudFront = synthApp({ edge: 'cloudfront' }).templates.network;
});

/** The ingress rules of the security group whose description starts with `name`. */
function ingressOf(template: Template, name: string): Record<string, unknown>[] {
  const [groupId] = resourcesOf(template, 'AWS::EC2::SecurityGroup').find(([, g]) => String(g.Properties!.GroupDescription).startsWith(name))!;
  return resourcesOf(template, 'AWS::EC2::SecurityGroupIngress')
    .map(([, r]) => r.Properties!)
    .filter((r) => JSON.stringify(r.GroupId) === JSON.stringify({ 'Fn::GetAtt': [groupId, 'GroupId'] }));
}

describe('network (assignment variant)', () => {
  it('has the subnet plan of section 9.2, without public addresses on the app subnets', () => {
    assert.deepEqual(
      subnets(network).map((s) => `${s.group} ${s.cidr} ${s.mapPublicIp}`),
      ['public 10.0.0.0/24 true', 'public 10.0.1.0/24 true', 'app 10.0.2.0/24 false', 'app 10.0.3.0/24 false', 'data 10.0.4.0/24 false', 'data 10.0.5.0/24 false'],
    );
    network.hasResourceProperties('AWS::EC2::VPC', { CidrBlock: '10.0.0.0/16' });
  });

  it('gives each subnet its own route table, the IGW to public and app, nothing to data', () => {
    const all = subnets(network);
    assert.equal(new Set(all.map((s) => s.routeTable)).size, 6);
    assert.deepEqual(all.map((s) => `${s.group} ${defaultRoute(network, s.routeTable)}`), [
      'public igw', 'public igw', 'app igw', 'app igw', 'data none', 'data none',
    ]);
    network.resourceCountIs('AWS::EC2::NatGateway', 0);
    network.resourceCountIs('AWS::EC2::EIP', 0);
  });

  it('routes the S3 and DynamoDB gateway endpoints from the app route tables only', () => {
    const appTables = subnets(network).filter((s) => s.group === 'app').map((s) => ({ Ref: s.routeTable }));
    const endpoints = resourcesOf(network, 'AWS::EC2::VPCEndpoint');
    assert.equal(endpoints.length, 2);
    for (const [, endpoint] of endpoints) {
      assert.equal(endpoint.Properties!.VpcEndpointType, 'Gateway');
      assert.deepEqual(endpoint.Properties!.RouteTableIds, appTables);
    }
    network.resourceCountIs('AWS::EC2::VPCEndpoint', 2);
  });

  it('has exactly the three security groups of section 4.2', () => {
    network.resourceCountIs('AWS::EC2::SecurityGroup', 3);
    const groups = Object.fromEntries(resourcesOf(network, 'AWS::EC2::SecurityGroup').map(([id, g]) => [String(g.Properties!.GroupDescription).split(':')[0], id]));
    const ref = (name: string) => ({ 'Fn::GetAtt': [groups[name], 'GroupId'] });
    const ingress = resourcesOf(network, 'AWS::EC2::SecurityGroupIngress').map(([, r]) => r.Properties!);
    const egress = resourcesOf(network, 'AWS::EC2::SecurityGroupEgress').map(([, r]) => r.Properties!);

    // alb-sg: TCP 80 from anywhere, the ALB being the edge (D36); TCP 8080 to svc-sg only.
    assert.equal(ingress.filter((r) => JSON.stringify(r.GroupId) === JSON.stringify(ref('alb-sg'))).length, 0);
    network.hasResourceProperties('AWS::EC2::SecurityGroup', {
      GroupDescription: Match.stringLikeRegexp('^alb-sg'),
      SecurityGroupIngress: [Match.objectLike({ CidrIp: '0.0.0.0/0', FromPort: 80, ToPort: 80, IpProtocol: 'tcp' })],
    });
    assert.deepEqual(egress.map((r) => [r.GroupId, r.FromPort, r.ToPort, r.DestinationSecurityGroupId]), [[ref('alb-sg'), 8080, 8080, ref('svc-sg')]]);
    network.hasResourceProperties('AWS::EC2::SecurityGroup', {
      GroupDescription: Match.stringLikeRegexp('^alb-sg'),
      SecurityGroupEgress: Match.absent(),
    });

    // svc-sg: 8080 from alb-sg and from itself; all outbound.
    assert.deepEqual(
      ingress.filter((r) => JSON.stringify(r.GroupId) === JSON.stringify(ref('svc-sg'))).map((r) => [r.FromPort, r.SourceSecurityGroupId]),
      [[8080, ref('alb-sg')], [8080, ref('svc-sg')]],
    );
    network.hasResourceProperties('AWS::EC2::SecurityGroup', {
      GroupDescription: Match.stringLikeRegexp('^svc-sg'),
      SecurityGroupEgress: [Match.objectLike({ CidrIp: '0.0.0.0/0', IpProtocol: '-1' })],
    });

    // db-sg: 5432 from svc-sg; no outbound (the CDK's disallow-all placeholder).
    assert.deepEqual(
      ingress.filter((r) => JSON.stringify(r.GroupId) === JSON.stringify(ref('db-sg'))).map((r) => [r.FromPort, r.ToPort, r.SourceSecurityGroupId]),
      [[5432, 5432, ref('svc-sg')]],
    );
    network.hasResourceProperties('AWS::EC2::SecurityGroup', {
      GroupDescription: Match.stringLikeRegexp('^db-sg'),
      SecurityGroupEgress: [Match.objectLike({ CidrIp: '255.255.255.255/32', Description: 'Disallow all traffic' })],
    });
  });

  it('has nacl-app on the app subnets and nacl-data on the data subnets, with exactly section 4.3 entries', () => {
    assert.deepEqual(naclAssociations(network), { 'nacl-app': ['app', 'app'], 'nacl-data': ['data', 'data'] });
    assert.deepEqual(naclEntries(network), [
      'nacl-app in 100 allow tcp 8080-8080 10.0.0.0/22',
      'nacl-app in 110 deny tcp 8080-8080 0.0.0.0/0',
      'nacl-app in 120 allow tcp 1024-65535 0.0.0.0/0',
      'nacl-app out 100 allow all 0.0.0.0/0',
      'nacl-data in 100 allow tcp 5432-5432 10.0.2.0/23',
      'nacl-data out 100 allow tcp 1024-65535 10.0.2.0/23',
    ]);
  });

  it('looks nothing up when the ALB is the edge (D36)', () => {
    network.resourceCountIs('Custom::AWS', 0);
  });
});

describe('network (behind CloudFront)', () => {
  it('looks the CloudFront prefix list up at deploy time, not at synthesis (R4)', () => {
    behindCloudFront.hasResourceProperties('Custom::AWS', {
      Create: Match.stringLikeRegexp('describeManagedPrefixLists.*com\\.amazonaws\\.global\\.cloudfront\\.origin-facing'),
    });
  });

  it('admits TCP 80 to alb-sg from that prefix list only (D3)', () => {
    const lookup = resourcesOf(behindCloudFront, 'Custom::AWS')[0]![0];
    assert.deepEqual(
      ingressOf(behindCloudFront, 'alb-sg').map((r) => [r.FromPort, r.ToPort, r.SourcePrefixListId, r.CidrIp]),
      [[80, 80, { 'Fn::GetAtt': [lookup, 'PrefixLists.0.PrefixListId'] }, undefined]],
    );
    behindCloudFront.hasResourceProperties('AWS::EC2::SecurityGroup', {
      GroupDescription: Match.stringLikeRegexp('^alb-sg'),
      SecurityGroupIngress: Match.absent(),
    });
  });
});
