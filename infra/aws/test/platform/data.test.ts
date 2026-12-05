// The data platform: RDS, the five tables and the secrets (FR-021 to FR-024, FR-034, data-model.md
// sections 2, 5 and 9, D31, D33, R7, T024).
import assert from 'node:assert/strict';
import { before, describe, it } from 'node:test';
import { Match, type Template } from 'aws-cdk-lib/assertions';
import { readTables } from '../../src/config/shared-files.ts';
import { resourcesOf, synthApp } from '../helpers.ts';

let data: Template;

before(() => {
  data = synthApp().templates.data;
});

/** The Network stack output a property imports, by the output name's fragment. */
function importsNetworkOutput(value: unknown, fragment: string): boolean {
  const ref = (value as { 'Fn::GetStackOutput'?: { StackName: string; OutputName: string } })['Fn::GetStackOutput'];
  return ref?.StackName === 'TeamPulse-Network' && ref.OutputName.includes(fragment);
}

describe('data platform', () => {
  it('runs PostgreSQL 18.6 on one small, encrypted, private instance with no final snapshot (D31)', () => {
    const instances = resourcesOf(data, 'AWS::RDS::DBInstance');
    assert.equal(instances.length, 1);
    const [, instance] = instances[0]!;
    const p = instance.Properties!;
    assert.equal(p.Engine, 'postgres');
    assert.equal(p.EngineVersion, '18.6');
    assert.equal(p.DBInstanceClass, 'db.t4g.micro');
    assert.equal(p.AllocatedStorage, '20');
    assert.equal(p.StorageType, 'gp3');
    assert.equal(p.StorageEncrypted, true);
    assert.equal(p.MultiAZ, false);
    assert.equal(p.PubliclyAccessible, false);
    assert.equal(p.BackupRetentionPeriod, 1);
    assert.equal(p.DeletionProtection, false);
    assert.equal(p.MasterUsername, 'teampulse_admin');
    assert.equal(instance.DeletionPolicy, 'Delete');
    assert.equal(instance.UpdateReplacePolicy, 'Delete');
  });

  it('places the instance in the data subnets behind db-sg', () => {
    const [, instance] = resourcesOf(data, 'AWS::RDS::DBInstance')[0]!;
    const groups = instance.Properties!.VPCSecurityGroups as unknown[];
    assert.equal(groups.length, 1);
    assert.ok(importsNetworkOutput(groups[0], 'SecurityGroupsDatabase'));
    const [, subnetGroup] = resourcesOf(data, 'AWS::RDS::DBSubnetGroup')[0]!;
    const subnetIds = subnetGroup.Properties!.SubnetIds as unknown[];
    assert.equal(subnetIds.length, 2);
    assert.ok(subnetIds.every((s) => importsNetworkOutput(s, 'dataSubnet')));
  });

  it('requires TLS through its parameter group (R7)', () => {
    data.hasResourceProperties('AWS::RDS::DBParameterGroup', { Family: 'postgres18', Parameters: { 'rds.force_ssl': '1' } });
  });

  it('creates the five tables exactly as tables.json defines them (D33)', () => {
    const expected = readTables()
      .map((t) => ({
        name: t.TableName,
        keys: t.KeySchema,
        attributes: t.AttributeDefinitions,
        ttl: t.timeToLiveAttribute ?? null,
      }))
      .sort((a, b) => a.name.localeCompare(b.name));
    const actual = resourcesOf(data, 'AWS::DynamoDB::Table')
      .map(([, t]) => {
        const p = t.Properties as {
          TableName: string;
          KeySchema: unknown;
          AttributeDefinitions: unknown;
          BillingMode: string;
          TimeToLiveSpecification?: { AttributeName: string; Enabled: boolean };
        };
        assert.equal(p.BillingMode, 'PAY_PER_REQUEST');
        assert.equal(t.DeletionPolicy, 'Delete');
        return {
          name: p.TableName,
          keys: p.KeySchema,
          attributes: p.AttributeDefinitions,
          ttl: p.TimeToLiveSpecification?.Enabled ? p.TimeToLiveSpecification.AttributeName : null,
        };
      })
      .sort((a, b) => a.name.localeCompare(b.name));
    assert.equal(actual.length, 5);
    assert.deepEqual(actual, expected);
  });

  it('generates every secret of section 5, none with a literal value (FR-034)', () => {
    const secrets = resourcesOf(data, 'AWS::SecretsManager::Secret').map(([, s]) => s.Properties!);
    for (const secret of secrets) {
      assert.equal(secret.SecretString, undefined, `${String(secret.Description)} must be generated`);
      assert.ok(secret.GenerateSecretString, `${String(secret.Description)} must be generated`);
    }
    for (const service of ['identity', 'habit', 'tracking', 'challenge']) {
      data.hasResourceProperties('AWS::SecretsManager::Secret', {
        GenerateSecretString: Match.objectLike({
          SecretStringTemplate: JSON.stringify({ username: `${service}_svc` }),
          GenerateStringKey: 'password',
          PasswordLength: 32,
          ExcludePunctuation: true,
        }),
      });
    }
    data.hasResourceProperties('AWS::SecretsManager::Secret', {
      GenerateSecretString: Match.objectLike({ SecretStringTemplate: JSON.stringify({ username: 'teampulse_admin' }) }),
    });
    data.hasResourceProperties('AWS::SecretsManager::Secret', {
      Description: Match.stringLikeRegexp('initial administrator'),
      GenerateSecretString: Match.objectLike({ PasswordLength: 32, ExcludePunctuation: true, RequireEachIncludedType: true }),
    });
    data.hasResourceProperties('AWS::SecretsManager::Secret', {
      Description: Match.stringLikeRegexp('X-Origin-Verify'),
      GenerateSecretString: Match.objectLike({ PasswordLength: 32, ExcludePunctuation: true }),
    });
    data.hasResourceProperties('AWS::SecretsManager::Secret', { Description: Match.stringLikeRegexp('signing key') });
    // Four database logins, the master, the administrator, the origin header and the signing key.
    assert.equal(secrets.length, 8);
  });

  it('fills the signing key through the SigningKeyPair custom resource (R8)', () => {
    data.resourceCountIs('Custom::SigningKeyPair', 1);
  });

  it('outputs the database endpoint and the administrator secret ARN (data-model.md section 2)', () => {
    data.hasOutput('DatabaseEndpoint', { Value: { 'Fn::GetAtt': [Match.stringLikeRegexp('^DatabaseInstance'), 'Endpoint.Address'] } });
    data.hasOutput('AdminPasswordSecretArn', { Value: { Ref: Match.stringLikeRegexp('^SecretsInitialAdmin') } });
  });
});
