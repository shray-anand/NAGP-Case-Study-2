// tp-week-ribbon (FR-009 to FR-012, research R3): seven days of one habit, today last. Days form a
// roving-tabindex radio group; the selected day's Done and Missed log it through events, and the
// app performs the request, so the component holds no API code.
import { Component, Event, Host, Prop, State, h, type EventEmitter, type VNode } from '@stencil/core';
import { formatDayOfMonth, formatWeekday } from '../../utils/dates';
import { nextIndex, tabIndexFor } from '../../utils/keyboard';
import { LOGGED_STATUSES, SELECT_KEYS } from './constants';
import { announce, dayName, selectedIndex } from './days';
import { Mark } from './mark';
import { weekRibbonMessages as messages } from './messages';
import type {
  AnnouncementText,
  LoggedStatus,
  RibbonDay,
  RibbonLogDetail,
  RibbonMark,
  RibbonSelectDetail,
  RibbonStatusLabels,
} from './types';

/** A habit's week, logged a day at a time. */
@Component({
  tag: 'tp-week-ribbon',
  styleUrl: 'tp-week-ribbon.css',
  scoped: true,
})
export class TpWeekRibbon {
  /** The day buttons, for moving focus. */
  private buttons: HTMLButtonElement[] = [];

  /** The day that takes Tab focus; null follows the selected day. */
  @State() focused: number | null = null;

  /** Seven days, oldest first, today last. Set as a property. */
  @Prop() days: RibbonDay[] = [];

  /** The day Done and Missed log; null selects today. */
  @Prop({ mutable: true }) selectedDay: string | null = null;

  /** The day being logged: the action row is disabled until it settles. */
  @Prop() pendingDay: string | null = null;

  /** The outcome of the last log, shown in an alert. */
  @Prop() message: string | null = null;

  /** Shows the retry button with the message. */
  @Prop() canRetry = false;

  /** Every day shown and announced, none logged: an archived habit (FR-011). */
  @Prop() readOnly = false;

  /** The group's name, for example the habit's name. */
  @Prop() label!: string;

  /** The action row's buttons and the retry. */
  @Prop() doneLabel: string = messages.done;
  @Prop() missedLabel: string = messages.missed;
  @Prop() retryLabel: string = messages.retry;

  /** Notes added to a day's announcement. */
  @Prop() todayLabel: string = messages.today;
  @Prop() unavailableLabel: string = messages.unavailable;

  /** Each status's words in a day's announcement. Set as a property. */
  @Prop() statusLabels: RibbonStatusLabels = messages.statuses;

  /** The member logged the selected day. */
  @Event() tpLog!: EventEmitter<RibbonLogDetail>;

  /** The member asked to repeat the last log. */
  @Event() tpRetry!: EventEmitter<void>;

  /** The member selected a day. */
  @Event() tpSelectDay!: EventEmitter<RibbonSelectDetail>;

  /** Renders the days, the selected day's actions and the message. */
  render(): VNode {
    const selected = selectedIndex(this.days, this.selectedDay);
    const active = this.focused !== null && this.focused < this.days.length ? this.focused : selected;
    const day = this.days[selected];
    return (
      <Host>
        <div
          class="days"
          role="radiogroup"
          aria-label={this.label}
          onKeyDown={(event: KeyboardEvent) => this.keyDown(event, active)}
        >
          {this.days.map((item, index) => this.renderDay(item, index, index === selected, active))}
        </div>
        {day && this.available(day) ? this.renderActions(day) : null}
        {this.message ? (
          <div class="message" role="alert">
            <p>{this.message}</p>
            {this.canRetry ? (
              <tp-button size="sm">
                <button type="button" disabled={this.pendingDay !== null} onClick={() => this.tpRetry.emit()}>
                  {this.retryLabel}
                </button>
              </tp-button>
            ) : null}
          </div>
        ) : null}
      </Host>
    );
  }

  /** One day: weekday, mark and date, announced in full. */
  private renderDay(day: RibbonDay, index: number, selected: boolean, active: number): VNode {
    const available = this.available(day);
    const mark: RibbonMark = day.status === 'unlogged' && !available ? 'unavailable' : day.status;
    return (
      <button
        type="button"
        role="radio"
        class={{ day: true, [`band-${day.band}`]: true, today: day.isToday }}
        aria-checked={String(selected && available)}
        aria-disabled={available ? null : 'true'}
        aria-current={day.isToday ? 'date' : null}
        aria-label={announce(day, available, this.announcementText())}
        tabIndex={tabIndexFor(index, active)}
        ref={(element) => (this.buttons[index] = element as HTMLButtonElement)}
        onClick={() => this.select(index)}
      >
        <span class="weekday" aria-hidden="true">
          {formatWeekday(day.date)}
        </span>
        <span class="track" aria-hidden="true">
          <span class="band before" />
          <span class="band under" />
          <span class="band after" />
          <Mark mark={mark} />
        </span>
        <span class="date tp-numeric" aria-hidden="true">
          {formatDayOfMonth(day.date)}
        </span>
      </button>
    );
  }

  /** Done and Missed for the selected day, with the stored status pressed. */
  private renderActions(day: RibbonDay): VNode {
    const labels: Record<LoggedStatus, string> = { done: this.doneLabel, missed: this.missedLabel };
    return (
      <div class="actions" role="group" aria-label={messages.actions(this.label, dayName(day, this.todayLabel))}>
        {LOGGED_STATUSES.map((status) => (
          <tp-button key={status} size="sm" variant={day.status === status ? 'primary' : 'secondary'}>
            <button
              type="button"
              aria-pressed={String(day.status === status)}
              disabled={this.pendingDay !== null}
              onClick={() => this.tpLog.emit({ day: day.date, status })}
            >
              {labels[status]}
            </button>
          </tp-button>
        ))}
      </div>
    );
  }

  /** The texts a day's announcement uses. */
  private announcementText(): AnnouncementText {
    return { today: this.todayLabel, unavailable: this.unavailableLabel, statuses: this.statusLabels };
  }

  /** Whether the day can be selected and logged. */
  private available(day: RibbonDay): boolean {
    return day.selectable && !this.readOnly;
  }

  /** Focuses a day and selects it when it is available. */
  private select(index: number): void {
    const day = this.days[index];
    this.focused = index;
    if (!day || !this.available(day) || day.date === this.selectedDay) {
      return;
    }
    this.selectedDay = day.date;
    this.tpSelectDay.emit({ day: day.date });
  }

  /** Arrows, Home and End move between days, selecting available ones; Enter and Space select. */
  private keyDown(event: KeyboardEvent, active: number): void {
    if (SELECT_KEYS.includes(event.key)) {
      event.preventDefault();
      this.select(this.buttons.indexOf(event.target as HTMLButtonElement));
      return;
    }
    const next = nextIndex(event.key, active, this.days.length);
    if (next === null) {
      return;
    }
    event.preventDefault();
    this.select(next);
    this.buttons[next]?.focus();
  }
}
