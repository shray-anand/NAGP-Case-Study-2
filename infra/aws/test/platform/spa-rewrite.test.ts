// The CloudFront Function, evaluated from its source as CloudFront runs it (FR-017, R5, T026).
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { describe, it } from 'node:test';
import { runInNewContext } from 'node:vm';
import { SPA_REWRITE_FILE } from '../../src/platform/edge/cloudfront.ts';

/** The function's handler, loaded the way CloudFront does: a script defining `handler`. */
function loadHandler(): (event: { request: { uri: string } }) => { uri: string } {
  const sandbox: Record<string, unknown> = {};
  runInNewContext(`${readFileSync(SPA_REWRITE_FILE, 'utf8')}\nthis.handler = handler;`, sandbox);
  return sandbox.handler as ReturnType<typeof loadHandler>;
}

/** The URI the function leaves for a viewer request to `uri`. */
function rewrite(uri: string): string {
  return loadHandler()({ request: { uri } }).uri;
}

describe('SPA rewrite', () => {
  it('answers app routes with the fallback page', () => {
    assert.equal(rewrite('/'), '/200.html');
    assert.equal(rewrite('/habits/team'), '/200.html');
    assert.equal(rewrite('/challenges/123e4567-e89b-12d3-a456-426614174000'), '/200.html');
  });

  it('leaves files unchanged', () => {
    assert.equal(rewrite('/_app/immutable/a.js'), '/_app/immutable/a.js');
    assert.equal(rewrite('/favicon.png'), '/favicon.png');
    assert.equal(rewrite('/200.html'), '/200.html');
  });
});
