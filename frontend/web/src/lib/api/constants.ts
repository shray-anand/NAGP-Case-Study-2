// Every API path and page size the app uses (FR-022, conventions rule 8), one place per service.

/** Identity (contracts/openapi/identity.yaml). */
export const IDENTITY_PATH = '/api/identity';

/** Habit (contracts/openapi/habit.yaml). */
export const HABITS_PATH = '/api/habits';

/** Event Tracking (contracts/openapi/tracking.yaml). */
export const TRACKING_PATH = '/api/tracking';

/** Challenge (contracts/openapi/challenge.yaml). */
export const CHALLENGES_PATH = '/api/challenges';

/** Insight (contracts/openapi/insight.yaml). */
export const INSIGHTS_PATH = '/api/insights';

/** The largest page a list operation returns: used to read every page of a list. */
export const MAX_PAGE_SIZE = 100;

/** The administration lists' page size. */
export const ADMIN_PAGE_SIZE = 20;

/** The header that carries the correlation ID of a response. */
export const CORRELATION_HEADER = 'x-correlation-id';
