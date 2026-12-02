import { ChangeDetectionStrategy, Component, EventEmitter, OnInit, Output } from '@angular/core';
import { Router } from '@angular/router';
import { ExternalReading } from '../external-reading';
import { WithingsService } from './withings.service';

type State = 'hidden' | 'disconnected' | 'connected';

/** Messages for the `?withings=` result the API's OAuth callback redirects back with. */
const CONNECT_RESULTS: Record<string, string> = {
  connected: 'Withings connected',
  cancelled: 'Connecting Withings was cancelled',
  failed: 'Connecting Withings failed',
};

/**
 * "Fetch from Withings" for the entry form. Emits today's weigh-in as an ExternalReading; it
 * never saves anything. Hidden when Withings isn't set up for this user (the API answers 404),
 * and offers "Connect Withings" when the user isn't connected.
 */
@Component({
  selector: 'app-withings-fetch',
  templateUrl: './withings-fetch.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class WithingsFetchComponent implements OnInit {
  @Output() reading = new EventEmitter<ExternalReading>();

  state: State = 'hidden';
  busy = false;
  message: string | null = null;

  constructor(
    private withings: WithingsService,
    private router: Router,
  ) {}

  ngOnInit() {
    this.showConnectResult();
    this.withings.status().subscribe({
      next: (status) => (this.state = status.connected ? 'connected' : 'disconnected'),
      error: () => (this.state = 'hidden'),
    });
  }

  connect() {
    this.busy = true;
    this.message = null;
    this.withings.connect().subscribe({
      next: (response) => (window.location.href = response.url),
      error: () => {
        this.busy = false;
        this.message = 'Could not start connecting Withings';
      },
    });
  }

  fetch() {
    this.busy = true;
    this.message = null;
    this.withings.latest().subscribe({
      next: (response) => {
        this.busy = false;
        const reading = response.body;
        if (!reading || !isToday(new Date(reading.date))) {
          this.message = 'No Withings data for today';
          return;
        }
        this.reading.emit({
          weightKg: reading.weightKg,
          fatPercent: reading.fatPercent,
          boneKg: reading.boneKg,
        });
        const time = new Date(reading.date).toLocaleTimeString([], { hour: '2-digit', minute: '2-digit' });
        this.message = `Filled in from Withings (${time})`;
      },
      error: (error) => {
        this.busy = false;
        if (error.status === 409) {
          this.state = 'disconnected';
          this.message = 'Withings needs connecting again';
        } else {
          this.message = 'Could not fetch from Withings';
        }
      },
    });
  }

  /** Shows the result of a connect attempt once, then drops `?withings=` from the URL. */
  private showConnectResult() {
    const result = new URLSearchParams(window.location.search).get('withings');
    if (result == null) {
      return;
    }
    this.message = CONNECT_RESULTS[result] ?? null;
    this.router.navigate([], {
      queryParams: { withings: null },
      queryParamsHandling: 'merge',
      replaceUrl: true,
    });
  }
}

/** Whether `date` falls on today's date in the browser's time zone. */
function isToday(date: Date): boolean {
  const now = new Date();
  return (
    date.getFullYear() === now.getFullYear() &&
    date.getMonth() === now.getMonth() &&
    date.getDate() === now.getDate()
  );
}
