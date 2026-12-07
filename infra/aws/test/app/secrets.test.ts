// Secrets over every synthesized template (FR-034 to FR-036, D32, data-model.md section 5, T078): no
// literal value, containers get secrets by ARN, the origin header only as a dynamic reference.
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import type { Template } from 'aws-cdk-lib/assertions';
import { resourcesOf, synthApp, type StackKey } from '../helpers.ts';

/** Environment names that would hold a secret value if set as plain configuration. */
const SECRET_NAMES = /password|secret|privatekey|token/i;

let templates: [StackKey, Template][];
let behindCloudFront: [StackKey, Template][];

before(() => {
  templates = Object.entries(synthApp().templates) as [StackKey, Template][];
  behindCloudFront = Object.entries(synthApp({ edge: 'cloudfront' }).templates) as [StackKey, Template][];
});

/** Every place a dynamic reference to Secrets Manager appears, as JSON paths. */
function dynamicReferences(value: unknown, path = ''): string[] {
  if (typeof value === 'string') {
    return value.includes('{{resolve:secretsmanager:') ? [path] : [];
  }
  if (Array.isArray(value)) {
    return value.flatMap((v, i) => dynamicReferences(v, `${path}[${i}]`));
  }
  if (typeof value === 'object' && value !== null) {
    return Object.entries(value).flatMap(([k, v]) => dynamicReferences(v, path === '' ? k : `${path}.${k}`));
  }
  return [];
}

describe('secrets', () => {
  it('has no SecretString literal and no PEM block in any template', () => {
    for (const [stack, template] of templates) {
      for (const [id, secret] of resourcesOf(template, 'AWS::SecretsManager::Secret')) {
        assert.equal(secret.Properties!.SecretString, undefined, `${stack}/${id}`);
        assert.ok(secret.Properties!.GenerateSecretString, `${stack}/${id} is not generated`);
      }
      assert.doesNotMatch(JSON.stringify(template.toJSON()), /-----BEGIN/, stack);
    }
  });

  it('injects container secrets by ARN, never as plain environment values', () => {
    let count = 0;
    for (const [stack, template] of templates) {
      for (const [id, definition] of resourcesOf(template, 'AWS::ECS::TaskDefinition')) {
        for (const container of definition.Properties!.ContainerDefinitions as { Environment?: { Name: string }[]; Secrets?: { Name: string; ValueFrom: unknown }[] }[]) {
          for (const variable of container.Environment ?? []) {
            assert.doesNotMatch(variable.Name, SECRET_NAMES, `${stack}/${id} sets ${variable.Name} as plain configuration`);
          }
          for (const secret of container.Secrets ?? []) {
            count++;
            assert.equal(typeof secret.ValueFrom, 'object', `${stack}/${id} ${secret.Name} is a literal`);
            assert.match(JSON.stringify(secret.ValueFrom), /Secret|DatabaseInstance|SigningKeyPair/, `${stack}/${id} ${secret.Name}`);
          }
        }
      }
    }
    // Identity's three, Habit's, Tracking's and Challenge's one each, the bootstrap's six.
    assert.equal(count, 12);
  });

  it('resolves secret values only in the RDS master password, the CloudFront origin header and the ALB rules', () => {
    const allowed = /^(Resources\.DatabaseInstance[0-9A-F]{8}\.Properties\.MasterUserPassword|Resources\.WebDistribution[0-9A-F]{8}\.Properties\.DistributionConfig\.Origins\[\d\]\.OriginCustomHeaders\[0\]\.HeaderValue|Resources\.\w+RouteRule[0-9A-F]{8}\.Properties\.Conditions\[\d\]\.HttpHeaderConfig\.Values\[0\])/;
    const found = (variant: [StackKey, Template][]) => {
      const paths: string[] = [];
      for (const [stack, template] of variant) {
        for (const path of dynamicReferences(template.toJSON())) {
          assert.match(path, allowed, `${stack}: ${path}`);
          paths.push(`${stack}:${path}`);
        }
      }
      return paths;
    };
    // With the ALB as the edge (D36): the master password only.
    assert.equal(found(templates).length, 1);
    // Behind CloudFront: the master password, the CloudFront header and the five public services' rules.
    assert.equal(found(behindCloudFront).length, 7);
  });

  it('outputs no secret value', () => {
    for (const [stack, template] of templates) {
      for (const [name, output] of Object.entries(template.toJSON().Outputs ?? {}) as [string, { Value: unknown }][]) {
        assert.deepEqual(dynamicReferences(output.Value), [], `${stack} output ${name}`);
        assert.doesNotMatch(JSON.stringify(output.Value), /SecretString/, `${stack} output ${name}`);
      }
    }
  });
});
