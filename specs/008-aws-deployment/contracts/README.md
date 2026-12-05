# Contracts: AWS Deployment

**Canonical contracts** live in the repository's root [`contracts/`](../../../contracts/) folder
(system design section 10). This slice **changes none of them**. It is their second reader:

| File | Read by the CDK app for | Verified by |
|---|---|---|
| [`contracts/events/routing.json`](../../../contracts/events/routing.json) | one EventBridge rule per entry on the `teampulse` bus, with the same match and targets | `infra/aws/test/eventing.test.ts`: rule-for-rule equality, nothing extra (FR-026) |
| [`contracts/events/schedules.json`](../../../contracts/events/schedules.json) | one scheduled rule per entry on the default bus, writing slice 8's routed-event shape to the queue | `eventing.test.ts` (FR-029); the `reminders` message test |
| [`contracts/events/*.schema.json`](../../../contracts/events/) | inlined into each Lambda bundle by esbuild (the consumers' envelope and schema checks) | `cdk synth` in CI (bundling); the `cloud` check |
| [`contracts/notifications/notification-entry.schema.json`](../../../contracts/notifications/notification-entry.schema.json) | not read by the CDK; the `cloud` check validates entries read from `/teampulse/notifications` against it | the `cloud` check |
| [`contracts/openapi/*.yaml`](../../../contracts/openapi/) | not read by the CDK; the path prefixes in the ALB rules match their servers' prefixes | `services.test.ts` (prefix per service) |

The local table file [`infra/local/dynamodb/tables.json`](../../../infra/local/dynamodb/tables.json)
is read the same way, for the DynamoDB tables (research R9).

**No HTTP API or event changes.** The services, the Lambdas and the worker run unchanged; only their
configuration differs (data model section 6).

## Interfaces this slice adds

| Contract | What it fixes |
|---|---|
| [deployer-interface.md](deployer-interface.md) | The deployer's commands (`deploy`, `destroy`, `leftovers`, `verify`, `reminders`, `synth`), their inputs, outputs and exit codes; the CDK context values; the stack outputs the guide and scripts rely on |
| [cloud-verification.md](cloud-verification.md) | The `cloud` smoke check: its environment, its steps and what each asserts, and the reminder message `reminders` sends |
