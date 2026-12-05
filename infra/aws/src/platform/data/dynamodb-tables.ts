// The DynamoDB tables, exactly as infra/local/dynamodb/tables.json defines them (D33, R9): on demand,
// TTL on `expiresAt`, deleted with the stack.
import { RemovalPolicy } from 'aws-cdk-lib';
import { AttributeType, BillingMode, Table, TableEncryption, type ITable } from 'aws-cdk-lib/aws-dynamodb';
import { Construct } from 'constructs';
import type { TableEntry } from '../../config/shared-files.ts';

/** One table per `tables.json` entry. */
export class DynamoDbTables extends Construct {
  /** The tables by name. */
  readonly byName: ReadonlyMap<string, ITable>;

  /** Creates the tables from the file's entries. */
  constructor(scope: Construct, id: string, entries: readonly TableEntry[]) {
    super(scope, id);
    const tables = new Map<string, ITable>();
    for (const entry of entries) {
      const key = (type: 'HASH' | 'RANGE') => {
        const name = entry.KeySchema.find((k) => k.KeyType === type)?.AttributeName;
        if (name === undefined) {
          return undefined;
        }
        const attributeType = entry.AttributeDefinitions.find((a) => a.AttributeName === name)?.AttributeType;
        return { name, type: attributeType === 'N' ? AttributeType.NUMBER : attributeType === 'B' ? AttributeType.BINARY : AttributeType.STRING };
      };
      tables.set(
        entry.TableName,
        new Table(this, entry.TableName, {
          tableName: entry.TableName,
          partitionKey: key('HASH')!,
          sortKey: key('RANGE'),
          billingMode: BillingMode.PAY_PER_REQUEST,
          timeToLiveAttribute: entry.timeToLiveAttribute,
          encryption: TableEncryption.DEFAULT,
          pointInTimeRecoverySpecification: { pointInTimeRecoveryEnabled: false },
          removalPolicy: RemovalPolicy.DESTROY,
        }),
      );
    }
    this.byName = tables;
  }

  /** The table named `name`; throws when `tables.json` has none, so a typo fails synthesis. */
  table(name: string): ITable {
    const table = this.byName.get(name);
    if (table === undefined) {
      throw new Error(`infra/local/dynamodb/tables.json has no table ${name}`);
    }
    return table;
  }
}
