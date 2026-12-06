// tp-week-ribbon's types (specs/009-ui-makeover-standards data-model.md section 1, R3).

/** A day's stored status; a day with no entry is `unlogged`. */
export type RibbonStatus = 'done' | 'missed' | 'unlogged';

/** The statuses a member can log. */
export type LoggedStatus = Exclude<RibbonStatus, 'unlogged'>;

/** A day's place in a run of 2 or more consecutive done days; a single done day is `none`. */
export type RibbonBand = 'none' | 'start' | 'middle' | 'end';

/** One day of the ribbon, built by the app from the habit and its entries. */
export interface RibbonDay {
  /** YYYY-MM-DD, the member's local day. */
  date: string;
  status: RibbonStatus;
  /** Whether the app offers Done and Missed for this day. */
  selectable: boolean;
  band: RibbonBand;
  /** The last day. */
  isToday: boolean;
}

/** `tpLog`'s detail. */
export interface RibbonLogDetail {
  day: string;
  status: LoggedStatus;
}

/** `tpSelectDay`'s detail. */
export interface RibbonSelectDetail {
  day: string;
}

/** The words for each status in a day's announcement. */
export type RibbonStatusLabels = Readonly<Record<RibbonStatus, string>>;

/** The mark drawn for a day: its status, or `unavailable` for an unlogged day that can't be logged. */
export type RibbonMark = RibbonStatus | 'unavailable';

/** The mark component's properties. */
export interface MarkProps {
  mark: RibbonMark;
}

/** The text a day's announcement is built from. */
export interface AnnouncementText {
  today: string;
  unavailable: string;
  statuses: RibbonStatusLabels;
}
