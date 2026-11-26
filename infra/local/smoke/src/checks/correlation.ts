// Correlation IDs through the gateway (data-model.md section 2, contracts/gateway-routing.md).
import { register } from '../registry.ts';
import { GATEWAY_URL, expect, expectEqual, get } from '../assert.ts';

const SERVICE_URL = `${GATEWAY_URL}/api/insights/openapi/v1.json`;

/** Exactly one X-Correlation-ID header. fetch joins repeated headers with ", ". */
function singleHeader(response: Response): string {
  const value = response.headers.get('x-correlation-id');
  expect(value !== null, 'response has an X-Correlation-ID header');
  expect(!value.includes(','), `exactly one X-Correlation-ID header, got "${value}"`);
  return value;
}

register('correlation', async (ctx) => {
  await ctx.step('a valid X-Correlation-ID is echoed by a service response', async () => {
    const response = await get(SERVICE_URL, { 'X-Correlation-ID': 'smoke-demo-123' });
    await response.arrayBuffer();
    expectEqual(singleHeader(response), 'smoke-demo-123', 'X-Correlation-ID');
  });

  await ctx.step('a malformed X-Correlation-ID is replaced with 32 hex characters', async () => {
    const response = await get(SERVICE_URL, { 'X-Correlation-ID': 'bad id!' });
    await response.arrayBuffer();
    expect(/^[0-9a-f]{32}$/.test(singleHeader(response)), 'a new 32-character hex ID');
  });

  await ctx.step("the gateway's own 404 carries exactly one X-Correlation-ID", async () => {
    const response = await get(`${GATEWAY_URL}/api/unknown`, { 'X-Correlation-ID': 'smoke-404' });
    const body = (await response.json()) as { correlationId?: string };
    expectEqual(singleHeader(response), 'smoke-404', 'X-Correlation-ID');
    expectEqual(body.correlationId, 'smoke-404', 'problem correlationId');
  });

  await ctx.step('the static app carries exactly one X-Correlation-ID', async () => {
    const response = await get(`${GATEWAY_URL}/`);
    await response.arrayBuffer();
    singleHeader(response);
  });
});
