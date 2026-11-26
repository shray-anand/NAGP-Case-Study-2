// Each public service's API description is reachable through the gateway (FR-009, research R6).
import { register } from '../registry.ts';
import { GATEWAY_URL, expect, expectEqual, get } from '../assert.ts';

const PREFIXES = ['identity', 'habits', 'tracking', 'challenges', 'insights'];

register('api', async (ctx) => {
  for (const prefix of PREFIXES) {
    await ctx.step(`/api/${prefix}/openapi/v1.json returns the API description`, async () => {
      const response = await get(`${GATEWAY_URL}/api/${prefix}/openapi/v1.json`);
      expectEqual(response.status, 200, 'status');
      const document = (await response.json()) as { openapi?: string; components?: { securitySchemes?: object } };
      expect(typeof document.openapi === 'string' && document.openapi.startsWith('3.'), 'an OpenAPI 3 document');
      expect(document.components?.securitySchemes && 'bearerAuth' in document.components.securitySchemes, 'declares bearerAuth');
      expectEqual(response.headers.get('x-correlation-id')?.split(',').length, 1, 'X-Correlation-ID header count');
    });
  }
});
