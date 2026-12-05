// The Lambda runtime chosen by the `lambdaRuntime` setting (R1, data-model.md section 1).
import { Runtime } from 'aws-cdk-lib/aws-lambda';
import type { LambdaRuntimeName } from '../config/settings.ts';

/** The CDK runtime for a setting value: Node.js 26, or the recorded fallback 24. */
export function lambdaRuntime(name: LambdaRuntimeName): Runtime {
  return name === 'nodejs24.x' ? Runtime.NODEJS_24_X : Runtime.NODEJS_26_X;
}

/** The esbuild target matching a runtime. */
export function esbuildTarget(name: LambdaRuntimeName): string {
  return name === 'nodejs24.x' ? 'node24' : 'node26';
}
