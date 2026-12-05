// Insight's container configuration (data-model.md section 6.1 Insight column); it has no secrets
// (section 6.2, FR-022).
import type { Construct } from 'constructs';
import { authEnvironment, baseEnvironment } from '../shared-environment.ts';
import type { InsightDependencies } from './dependencies.ts';

/** Insight's plain settings. */
export function insightEnvironment(scope: Construct, deps: InsightDependencies): Record<string, string> {
  return {
    ...baseEnvironment(scope),
    ...authEnvironment(deps.publicSigningKey),
    UserDaily__TableName: deps.userDailyTable.tableName,
    TeamDaily__TableName: deps.teamDailyTable.tableName,
  };
}
