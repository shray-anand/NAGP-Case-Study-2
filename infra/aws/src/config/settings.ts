// The deployment settings, read from CDK context values and validated before anything is built
// (data-model.md section 1, FR-006, R2). Synthesis needs no credentials: nothing here looks anything up.
import { existsSync } from 'node:fs';
import { isAbsolute, join, resolve } from 'node:path';
import { DAILY_EXPRESSION, REPOSITORY_ROOT, type ScheduleEntry } from './shared-files.ts';

/** The application tier's egress (D13): straight to the Internet Gateway, or through a NAT Gateway. */
export type Egress = 'public' | 'nat-gateway';

/** The edge (D3, D36): the ALB serves the app itself, or CloudFront fronts the bucket and the ALB. */
export type Edge = 'alb' | 'cloudfront';

/** The Lambda runtimes allowed (R1): 26, or the recorded fallback 24. */
export type LambdaRuntimeName = 'nodejs26.x' | 'nodejs24.x';

/** The validated settings every stack reads. */
export interface Settings {
  /** The network variant (`egress`, default `public`). */
  readonly egress: Egress;
  /** The edge variant (`edge`, default `alb`, D36). */
  readonly edge: Edge;
  /** The image tag every repository holds (`imageTag`); undefined until `Services` needs it. */
  readonly imageTag: string | undefined;
  /** Expression overrides by schedule name (`schedule:<name>`). */
  readonly scheduleExpressions: Readonly<Record<string, string>>;
  /** The absolute path of the static build to upload (`frontendBuildPath`). */
  readonly frontendBuildPath: string;
  /** The runtime of every Lambda (`lambdaRuntime`, default `nodejs26.x`). */
  readonly lambdaRuntime: LambdaRuntimeName;
}

/** A context value is invalid; the message names the key and the allowed values (FR-006). */
export class SettingsError extends Error {
  /** Carries the message shown to the deployer. */
  constructor(message: string) {
    super(message);
    this.name = 'SettingsError';
  }
}

/** The message when `egress` is neither variant (data-model.md section 1). */
export const EGRESS_MESSAGE = 'egress must be "public" or "nat-gateway"';

/** The message when `edge` is neither variant (D36). */
export const EDGE_MESSAGE = 'edge must be "alb" or "cloudfront"';

/** The message when `lambdaRuntime` is neither runtime (data-model.md section 1). */
export const LAMBDA_RUNTIME_MESSAGE = 'lambdaRuntime must be "nodejs26.x" or "nodejs24.x"';

/** The default static build folder, relative to the repository root. */
export const DEFAULT_FRONTEND_BUILD_PATH = 'frontend/web/build';

/** Reads and validates the settings from all context values (`node.getAllContext()`). */
export function readSettings(context: Readonly<Record<string, unknown>>, schedules: readonly ScheduleEntry[]): Settings {
  return {
    egress: readEgress(context.egress),
    edge: readEdge(context.edge),
    imageTag: readImageTag(context.imageTag),
    scheduleExpressions: readScheduleExpressions(context, schedules),
    frontendBuildPath: readFrontendBuildPath(context.frontendBuildPath),
    lambdaRuntime: readLambdaRuntime(context.lambdaRuntime),
  };
}

function readEgress(value: unknown): Egress {
  if (value === undefined || value === '') {
    return 'public';
  }
  if (value === 'public' || value === 'nat-gateway') {
    return value;
  }
  throw new SettingsError(EGRESS_MESSAGE);
}

function readEdge(value: unknown): Edge {
  if (value === undefined || value === '') {
    return 'alb';
  }
  if (value === 'alb' || value === 'cloudfront') {
    return value;
  }
  throw new SettingsError(EDGE_MESSAGE);
}

function readImageTag(value: unknown): string | undefined {
  if (value === undefined || value === '') {
    return undefined;
  }
  const tag = String(value);
  if (!/^[A-Za-z0-9_][A-Za-z0-9_.-]{0,127}$/.test(tag)) {
    throw new SettingsError('imageTag must be a valid image tag');
  }
  return tag;
}

function readScheduleExpressions(
  context: Readonly<Record<string, unknown>>,
  schedules: readonly ScheduleEntry[],
): Record<string, string> {
  const expressions: Record<string, string> = {};
  for (const [key, value] of Object.entries(context)) {
    if (!key.startsWith('schedule:')) {
      continue;
    }
    const name = key.slice('schedule:'.length);
    if (!schedules.some((s) => s.name === name)) {
      throw new SettingsError(`${key} names no entry of contracts/events/schedules.json`);
    }
    const expression = String(value);
    if (!DAILY_EXPRESSION.test(expression)) {
      throw new SettingsError(`${key} must be a daily expression, cron(<minute> <hour> * * ? *)`);
    }
    expressions[name] = expression;
  }
  return expressions;
}

function readFrontendBuildPath(value: unknown): string {
  const path = value === undefined || value === '' ? DEFAULT_FRONTEND_BUILD_PATH : String(value);
  const absolute = isAbsolute(path) ? path : resolve(REPOSITORY_ROOT, path);
  if (!existsSync(join(absolute, '200.html'))) {
    throw new SettingsError(
      `frontendBuildPath ${path} must hold the app's static build with 200.html: run npm run build first`,
    );
  }
  return absolute;
}

function readLambdaRuntime(value: unknown): LambdaRuntimeName {
  if (value === undefined || value === '') {
    return 'nodejs26.x';
  }
  if (value === 'nodejs26.x' || value === 'nodejs24.x') {
    return value;
  }
  throw new SettingsError(LAMBDA_RUNTIME_MESSAGE);
}
