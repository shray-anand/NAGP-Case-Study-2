// The production variant from the same definition (Story 6, FR-006, FR-013, T099): one NAT Gateway,
// a private app tier, no nacl-app, no public task addresses; nothing else differs (system design 9.2).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp, type SynthesizedApp } from '../helpers.ts';
import { defaultRoute, naclAssociations, subnets } from '../platform/network-support.ts';

let assignment: SynthesizedApp;
let production: SynthesizedApp;

before(() => {
  assignment = synthApp();
  production = synthApp({ egress: 'nat-gateway' });
});

function assignPublicIp(template: Template): string[] {
  return resourcesOf(template, 'AWS::ECS::Service').map(
    ([, s]) => (s.Properties!.NetworkConfiguration as { AwsvpcConfiguration: { AssignPublicIp: string } }).AwsvpcConfiguration.AssignPublicIp,
  );
}

describe('the two network variants', () => {
  it('production has one NAT Gateway, in the first public subnet, as the app tier default route', () => {
    const network = production.templates.network;
    network.resourceCountIs('AWS::EC2::NatGateway', 1);
    const all = subnets(network);
    const nat = resourcesOf(network, 'AWS::EC2::NatGateway')[0]![1].Properties as { SubnetId: { Ref: string } };
    assert.equal(nat.SubnetId.Ref, all.find((s) => s.cidr === '10.0.0.0/24')!.id);
    assert.deepEqual(all.map((s) => `${s.group} ${defaultRoute(network, s.routeTable)}`), [
      'public igw', 'public igw', 'app nat', 'app nat', 'data none', 'data none',
    ]);
  });

  it('production keeps the default NACL on the app subnets and nacl-data on the data subnets', () => {
    assert.deepEqual(naclAssociations(production.templates.network), { 'nacl-data': ['data', 'data'] });
  });

  it('only the assignment variant gives tasks public addresses, the bootstrap task and the site proxy included', () => {
    assert.deepEqual([...new Set(assignPublicIp(assignment.templates.services))], ['ENABLED']);
    assert.deepEqual([...new Set(assignPublicIp(production.templates.services))], ['DISABLED']);
    assert.deepEqual(assignPublicIp(assignment.templates.frontend), ['ENABLED']);
    assert.deepEqual(assignPublicIp(production.templates.frontend), ['DISABLED']);
    const flag = (t: Template) => resourcesOf(t, 'Custom::DatabaseBootstrap')[0]![1].Properties!.AssignPublicIp;
    assert.equal(flag(assignment.templates.services), 'ENABLED');
    assert.equal(flag(production.templates.services), 'DISABLED');
  });

  it('differs only in the network stack and the public-address flag (section 9.2 comparison)', () => {
    for (const key of ['registry', 'data', 'eventing', 'monitoring'] as const) {
      assert.deepEqual(production.templates[key].toJSON(), assignment.templates[key].toJSON(), key);
    }
    // The site proxy's task (D36) carries the flag too.
    const strip = (t: Template) => JSON.stringify(t.toJSON()).replaceAll('"DISABLED"', '"ENABLED"');
    assert.equal(strip(production.templates.services), strip(assignment.templates.services));
    assert.equal(strip(production.templates.frontend), strip(assignment.templates.frontend));

    const count = (t: Template) => {
      const counts = new Map<string, number>();
      for (const r of Object.values(t.toJSON().Resources as Record<string, { Type: string }>)) {
        counts.set(r.Type, (counts.get(r.Type) ?? 0) + 1);
      }
      return counts;
    };
    const before = count(assignment.templates.network);
    const after = count(production.templates.network);
    const changes = [...new Set([...before.keys(), ...after.keys()])]
      .map((type) => [type, (after.get(type) ?? 0) - (before.get(type) ?? 0)] as const)
      .filter(([, delta]) => delta !== 0)
      .map(([type, delta]) => `${type} ${delta > 0 ? '+' : ''}${delta}`)
      .sort();
    // One NAT Gateway and its Elastic IP and route instead of nacl-app, its 4 entries and 2 associations.
    assert.deepEqual(changes, [
      'AWS::EC2::EIP +1',
      'AWS::EC2::NatGateway +1',
      'AWS::EC2::NetworkAcl -1',
      'AWS::EC2::NetworkAclEntry -4',
      'AWS::EC2::SubnetNetworkAclAssociation -2',
    ]);
  });
});
