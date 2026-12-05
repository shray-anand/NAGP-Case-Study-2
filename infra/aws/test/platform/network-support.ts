// Readers for the network template shared by the network and variant tests (FR-008 to FR-013).
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf } from '../helpers.ts';

/** One subnet: its logical ID, group, range, public-address flag and route table. */
export interface SubnetView {
  /** The subnet's logical ID. */
  readonly id: string;
  /** `public`, `app` or `data`. */
  readonly group: string;
  /** Its range. */
  readonly cidr: string;
  /** `MapPublicIpOnLaunch`. */
  readonly mapPublicIp: boolean;
  /** Its route table's logical ID. */
  readonly routeTable: string;
}

/** The subnets in range order. */
export function subnets(template: Template): SubnetView[] {
  const associations = resourcesOf(template, 'AWS::EC2::SubnetRouteTableAssociation').map(([, a]) => a.Properties as { SubnetId: { Ref: string }; RouteTableId: { Ref: string } });
  return resourcesOf(template, 'AWS::EC2::Subnet')
    .map(([id, s]) => {
      const p = s.Properties as { CidrBlock: string; MapPublicIpOnLaunch: boolean; Tags: { Key: string; Value: string }[] };
      return {
        id,
        group: p.Tags.find((t) => t.Key === 'aws-cdk:subnet-name')!.Value,
        cidr: p.CidrBlock,
        mapPublicIp: p.MapPublicIpOnLaunch,
        routeTable: associations.find((a) => a.SubnetId.Ref === id)!.RouteTableId.Ref,
      };
    })
    .sort((a, b) => a.cidr.localeCompare(b.cidr, undefined, { numeric: true }));
}

/** The default route of a route table: `igw`, `nat` or `none`. */
export function defaultRoute(template: Template, routeTable: string): 'igw' | 'nat' | 'none' {
  const route = resourcesOf(template, 'AWS::EC2::Route')
    .map(([, r]) => r.Properties as { RouteTableId: { Ref: string }; DestinationCidrBlock?: string; GatewayId?: unknown; NatGatewayId?: unknown })
    .find((r) => r.RouteTableId.Ref === routeTable && r.DestinationCidrBlock === '0.0.0.0/0');
  if (route === undefined) {
    return 'none';
  }
  return route.NatGatewayId !== undefined ? 'nat' : 'igw';
}

/** The NACL entries, as comparable rows, sorted by ACL, direction and rule number. */
export function naclEntries(template: Template): string[] {
  const acls = new Map(
    resourcesOf(template, 'AWS::EC2::NetworkAcl').map(([id, a]) => [
      id,
      ((a.Properties as { Tags: { Key: string; Value: string }[] }).Tags.find((t) => t.Key === 'Name')?.Value ?? id),
    ]),
  );
  return resourcesOf(template, 'AWS::EC2::NetworkAclEntry')
    .map(([, e]) => {
      const p = e.Properties as { NetworkAclId: { Ref: string }; Egress?: boolean; RuleNumber: number; RuleAction: string; Protocol: number; PortRange?: { From: number; To: number }; CidrBlock: string };
      const ports = p.Protocol === -1 ? 'all' : `tcp ${p.PortRange!.From}-${p.PortRange!.To}`;
      return `${acls.get(p.NetworkAclId.Ref)} ${p.Egress === true ? 'out' : 'in'} ${p.RuleNumber} ${p.RuleAction} ${ports} ${p.CidrBlock}`;
    })
    .sort();
}

/** Which NACL each subnet group is associated with. */
export function naclAssociations(template: Template): Record<string, string[]> {
  const acls = new Map(
    resourcesOf(template, 'AWS::EC2::NetworkAcl').map(([id, a]) => [id, (a.Properties as { Tags: { Key: string; Value: string }[] }).Tags.find((t) => t.Key === 'Name')!.Value]),
  );
  const groups = new Map(subnets(template).map((s) => [s.id, s.group]));
  const result: Record<string, string[]> = {};
  for (const [, a] of resourcesOf(template, 'AWS::EC2::SubnetNetworkAclAssociation')) {
    const p = a.Properties as { NetworkAclId: { Ref: string }; SubnetId: { Ref: string } };
    (result[acls.get(p.NetworkAclId.Ref)!] ??= []).push(groups.get(p.SubnetId.Ref)!);
  }
  return result;
}
