// The deployer scripts' pure parts (contracts/deployer-interface.md, R2, R13): argument parsing, the
// timestamped tag of a dirty tree, and which RDS snapshots count as leftovers.
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { parseDeployArguments } from '../scripts/deploy.ts';
import { timestamp } from '../scripts/images.ts';
import { isTeamPulseSnapshot } from '../scripts/leftovers.ts';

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

describe('leftover snapshots', () => {
  it('counts a snapshot tagged project=teampulse or taken from a teampulse-* instance', () => {
    assert.equal(isTeamPulseSnapshot({ DBInstanceIdentifier: 'other', TagList: [{ Key: 'project', Value: 'teampulse' }] }), true);
    assert.equal(isTeamPulseSnapshot({ DBInstanceIdentifier: 'teampulse-data-databaseinstance1a2b3c' }), true);
    assert.equal(isTeamPulseSnapshot({ DBInstanceIdentifier: 'TeamPulse-Data-Instance' }), true);
  });

  it("ignores other projects' snapshots", () => {
    assert.equal(isTeamPulseSnapshot({ DBInstanceIdentifier: 'nadp-upload-db', TagList: [] }), false);
    assert.equal(isTeamPulseSnapshot({ DBInstanceIdentifier: 'teampulseish', TagList: [{ Key: 'project', Value: 'other' }] }), false);
    assert.equal(isTeamPulseSnapshot({}), false);
  });
});
