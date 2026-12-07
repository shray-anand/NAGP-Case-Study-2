// The deployment settings and their messages (data-model.md section 1, FR-006, T009).
import assert from 'node:assert/strict';
import { describe, it } from 'node:test';
import { compose } from '../bin/teampulse.ts';
import { EDGE_MESSAGE, EGRESS_MESSAGE, LAMBDA_RUNTIME_MESSAGE, readSettings, SettingsError } from '../src/config/settings.ts';
import { readSchedules, REPOSITORY_ROOT } from '../src/config/shared-files.ts';
import { FIXTURE_BUILD, testApp } from './helpers.ts';

const schedules = readSchedules();
const base = { frontendBuildPath: FIXTURE_BUILD };

describe('settings', () => {
  it('defaults egress to public and accepts nat-gateway', () => {
    assert.equal(readSettings(base, schedules).egress, 'public');
    assert.equal(readSettings({ ...base, egress: 'nat-gateway' }, schedules).egress, 'nat-gateway');
  });

  it('rejects any other egress, naming both variants', () => {
    assert.throws(() => readSettings({ ...base, egress: 'private' }, schedules), (e: Error) => e instanceof SettingsError && e.message === EGRESS_MESSAGE);
    assert.match(EGRESS_MESSAGE, /"public".*"nat-gateway"/);
  });

  it('defaults edge to alb and accepts cloudfront (D36)', () => {
    assert.equal(readSettings(base, schedules).edge, 'alb');
    assert.equal(readSettings({ ...base, edge: 'cloudfront' }, schedules).edge, 'cloudfront');
  });

  it('rejects any other edge, naming both variants', () => {
    assert.throws(() => readSettings({ ...base, edge: 's3' }, schedules), (e: Error) => e instanceof SettingsError && e.message === EDGE_MESSAGE);
    assert.match(EDGE_MESSAGE, /"alb".*"cloudfront"/);
  });

  it('leaves imageTag undefined when missing; only the Services stack fails', () => {
    assert.equal(readSettings(base, schedules).imageTag, undefined);
    const stacks = compose(testApp({ imageTag: '' }));
    const errors = (stack: { node: { metadata: { type: string; data: unknown }[] } }) =>
      stack.node.metadata.filter((m) => m.type === 'aws:cdk:error').map((m) => String(m.data));
    assert.deepEqual(errors(stacks.services).filter((e) => /imageTag is required/.test(e)).length, 1);
    for (const key of ['registry', 'network', 'data', 'eventing', 'frontend', 'monitoring'] as const) {
      assert.deepEqual(errors(stacks[key]), [], key);
    }
  });

  it('accepts a schedule override that names an entry and is daily', () => {
    const settings = readSettings({ ...base, 'schedule:reminder-due-daily': 'cron(30 8 * * ? *)' }, schedules);
    assert.deepEqual(settings.scheduleExpressions, { 'reminder-due-daily': 'cron(30 8 * * ? *)' });
  });

  it('rejects a schedule override for an unknown entry or a non-daily expression', () => {
    assert.throws(() => readSettings({ ...base, 'schedule:nightly': 'cron(0 1 * * ? *)' }, schedules), /names no entry/);
    assert.throws(() => readSettings({ ...base, 'schedule:reminder-due-daily': 'rate(5 minutes)' }, schedules), /daily expression/);
  });

  it('resolves frontendBuildPath from the repository root and requires 200.html', () => {
    assert.equal(readSettings(base, schedules).frontendBuildPath, `${REPOSITORY_ROOT}/${FIXTURE_BUILD}`);
    assert.throws(() => readSettings({ frontendBuildPath: 'infra/aws/test' }, schedules), /200\.html/);
  });

  it('defaults lambdaRuntime to nodejs26.x, accepts nodejs24.x, rejects anything else', () => {
    assert.equal(readSettings(base, schedules).lambdaRuntime, 'nodejs26.x');
    assert.equal(readSettings({ ...base, lambdaRuntime: 'nodejs24.x' }, schedules).lambdaRuntime, 'nodejs24.x');
    assert.throws(() => readSettings({ ...base, lambdaRuntime: 'nodejs22.x' }, schedules), (e: Error) => e.message === LAMBDA_RUNTIME_MESSAGE);
  });
});
