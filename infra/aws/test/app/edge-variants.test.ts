// The two edges from the same definition (D3, D36): the ALB as the edge, or CloudFront in front of it.
// Only the network's ALB ingress, the API rules' header condition, Identity's proxy hops and the
// Frontend stack differ.
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { environmentOf, resourcesOf, synthApp, type SynthesizedApp } from '../helpers.ts';

let alb: SynthesizedApp;
let cloudfront: SynthesizedApp;

before(() => {
  alb = synthApp();
  cloudfront = synthApp({ edge: 'cloudfront' });
});

/** Identity's `SignIn__TrustedProxyHops`. */
function trustedProxyHops(services: Template): unknown {
  const [, definition] = resourcesOf(services, 'AWS::ECS::TaskDefinition').find(([, d]) => d.Properties!.Family === 'teampulse-identity')!;
  return environmentOf((definition.Properties!.ContainerDefinitions as Record<string, unknown>[])[0]!).SignIn__TrustedProxyHops;
}

describe('the two edges', () => {
  it('leave the Registry, Eventing and Monitoring stacks unchanged, and the Data stack\'s resources', () => {
    for (const key of ['registry', 'eventing', 'monitoring'] as const) {
      assert.deepEqual(alb.templates[key].toJSON(), cloudfront.templates[key].toJSON(), key);
    }
    assert.deepEqual(alb.templates.data.toJSON().Resources, cloudfront.templates.data.toJSON().Resources);
  });

  it('export the origin secret only to CloudFront, and the listener only to the site proxy', () => {
    const exports = (t: Template) => Object.keys(t.toJSON().Outputs ?? {}).filter((name) => name.startsWith('PublishOutput'));
    const only = (a: string[], b: string[]) => a.filter((name) => !b.includes(name));
    assert.deepEqual(only(exports(cloudfront.templates.data), exports(alb.templates.data)).map((n) => /OriginHeader/.test(n)), [true]);
    assert.deepEqual(only(exports(alb.templates.data), exports(cloudfront.templates.data)), []);
    assert.deepEqual(only(exports(alb.templates.services), exports(cloudfront.templates.services)).map((n) => /AlbHttp/.test(n)), [true]);
    assert.deepEqual(only(exports(cloudfront.templates.services), exports(alb.templates.services)), []);
  });

  it('trust one proxy hop behind the ALB alone and two behind CloudFront (specs/002-identity R7)', () => {
    assert.equal(trustedProxyHops(alb.templates.services), '1');
    assert.equal(trustedProxyHops(cloudfront.templates.services), '2');
  });

  it('change the Services stack only in the header conditions and the proxy hops', () => {
    const normalize = (t: Template) => {
      const json = structuredClone(t.toJSON()) as { Resources: Record<string, { Type: string; Properties: Record<string, unknown> }> };
      for (const resource of Object.values(json.Resources)) {
        if (resource.Type === 'AWS::ElasticLoadBalancingV2::ListenerRule') {
          resource.Properties.Conditions = (resource.Properties.Conditions as { Field: string }[]).filter((c) => c.Field !== 'http-header');
        }
      }
      return JSON.stringify(json.Resources).replace(/"SignIn__TrustedProxyHops","Value":"\d"/, '');
    };
    assert.equal(normalize(alb.templates.services), normalize(cloudfront.templates.services));
  });

  it('look the CloudFront prefix list up only behind CloudFront', () => {
    alb.templates.network.resourceCountIs('Custom::AWS', 0);
    cloudfront.templates.network.resourceCountIs('Custom::AWS', 1);
  });
});
