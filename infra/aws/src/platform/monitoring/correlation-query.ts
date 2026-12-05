// The saved Logs Insights query "Follow a correlation ID" (FR-042, R12): one request's entries across
// the services, the consumers and the notification entries, oldest first.
import { QueryDefinition, QueryString, type ILogGroup } from 'aws-cdk-lib/aws-logs';
import { Construct } from 'constructs';

/** The query's name in the console. */
export const CORRELATION_QUERY_NAME = 'Follow a correlation ID';

/** The placeholder the operator replaces with an `X-Correlation-ID` value. */
export const CORRELATION_PLACEHOLDER = 'PASTE-CORRELATION-ID';

/** The saved query. */
export class CorrelationQuery extends Construct {
  /** Saves the query over the given log groups. */
  constructor(scope: Construct, id: string, logGroups: readonly ILogGroup[]) {
    super(scope, id);
    new QueryDefinition(this, 'Query', {
      queryDefinitionName: CORRELATION_QUERY_NAME,
      logGroups: [...logGroups],
      queryString: new QueryString({
        fields: ['@timestamp', '@log', 'service', 'level', 'eventName', 'message'],
        filterStatements: [`correlationId = "${CORRELATION_PLACEHOLDER}"`],
        sort: '@timestamp asc',
        limit: 500,
      }),
    });
  }
}
