// The custom EventBridge bus `teampulse` (D4, R10), which the outboxes publish to.
import { EventBus } from 'aws-cdk-lib/aws-events';
import { Construct } from 'constructs';
import { BUS_NAME } from '../../config/names.ts';

/** The bus. */
export class TeamPulseEventBus extends Construct {
  /** The bus `teampulse`. */
  readonly bus: EventBus;

  /** Creates the bus. */
  constructor(scope: Construct, id: string) {
    super(scope, id);
    this.bus = new EventBus(this, 'Bus', { eventBusName: BUS_NAME });
  }
}
