// The deployer scripts' pure parts (contracts/deployer-interface.md, R2): argument parsing and the
// timestamped tag of a dirty tree.
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { parseDeployArguments } from '../scripts/deploy.ts';
import { timestamp } from '../scripts/images.ts';

describe('deploy arguments', () => {
  it('takes --allow-dirty and passes -c pairs through', () => {
    assert.deepEqual(parseDeployArguments([]), { allowDirty: false, context: [] });
    assert.deepEqual(parseDeployArguments(['--allow-dirty', '-c', 'egress=nat-gateway', '--context', 'lambdaRuntime=nodejs24.x']), {
      allowDirty: true,
      context: ['-c', 'egress=nat-gateway', '-c', 'lambdaRuntime=nodejs24.x'],
    });
  });

  it('refuses an imageTag and unknown arguments', () => {
    assert.throws(() => parseDeployArguments(['-c', 'imageTag=x']), /imageTag is set by deploy/);
    assert.throws(() => parseDeployArguments(['--yes']), /unknown argument --yes/);
    assert.throws(() => parseDeployArguments(['-c']), /unknown argument -c/);
  });
});

describe('image tag', () => {
  it('stamps a dirty build with the UTC time, yyyyMMddHHmmss', () => {
    assert.equal(timestamp(new Date('2026-12-05T08:09:10.123Z')), '20261205080910');
  });
});
