// Gateway routing (contracts/gateway-routing.md): app shell, SPA fallback and the unknown-API 404.
import { register } from '../registry.ts';
import { GATEWAY_URL, expect, expectEqual, expectProblem, get } from '../assert.ts';

register('gateway', async (ctx) => {
  await ctx.step('/ returns the app shell', async () => {
    const response = await get(`${GATEWAY_URL}/`);
    expectEqual(response.status, 200, 'status');
    expect((response.headers.get('content-type') ?? '').startsWith('text/html'), 'content-type is text/html');
    expect((await response.text()).includes('/_app/'), 'the page loads the SvelteKit app');
  });

  await ctx.step('a deep link returns the SPA fallback with 200', async () => {
    const response = await get(`${GATEWAY_URL}/does-not-exist`);
    expectEqual(response.status, 200, 'status');
    expect((await response.text()).includes('/_app/'), 'the fallback page loads the SvelteKit app');
  });

  await ctx.step('/api/unknown returns 404 problem details with a correlationId', async () => {
    await expectProblem(await get(`${GATEWAY_URL}/api/unknown`), 404);
  });

  await ctx.step('an unowned API path with a file extension is still a problem+json 404', async () => {
    await expectProblem(await get(`${GATEWAY_URL}/api/unknown/thing.json`), 404);
  });
});
