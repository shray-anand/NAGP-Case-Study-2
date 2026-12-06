// tp-confirm-dialog's defaults (contracts/ui-components.md).
import type { DialogTone } from './types';

/** An ordinary confirmation unless the app marks it dangerous. */
export const DEFAULT_TONE: DialogTone = 'default';

/** The key that cancels the dialog. */
export const CANCEL_KEY = 'Escape';

/** The prefix of each dialog's heading id. */
export const HEADING_ID_PREFIX = 'tp-confirm-dialog-heading-';
