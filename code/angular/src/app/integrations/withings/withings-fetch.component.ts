import { ChangeDetectionStrategy, Component, EventEmitter, OnInit, Output } from '@angular/core';
import { Router } from '@angular/router';
import { ExternalReading } from '../external-reading';
import { WithingsImportComponent } from './withings-import.component';
import { WithingsService, WithingsState, isToday } from './withings.service';

/** Messages for the `?withings=` result the API's OAuth callback redirects back with. */
const CONNECT_RESULTS: Record<string, string> = {
  connected: 'Withings connected',
  cancelled: 'Connecting Withings was cancelled',
  failed: 'Connecting Withings failed',
};

/**
 * "Fetch from Withings" for the entry form. Emits today's weigh-in as an ExternalReading; it
 * never saves anything itself. After a fetch it also offers to import older readings
 * (WithingsImportComponent). Hidden when Withings isn't set up for this user (the API answers 404),
 * and offers "Connect Withings" when the user isn't connected. Starts from the last known
 * state (localStorage) so the button doesn't wait for `status`, then corrects it.
 */
@Component({
  selector: 'app-withings-fetch',
  imports: [WithingsImportComponent],
  templateUrl: './withings-fetch.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class WithingsFetchComponent implements OnInit {
  @Output() reading = new EventEmitter<ExternalReading>();

  state: WithingsState;
  busy = false;
  message: string | null = null;
  /** Offer older readings: once a fetch has worked, whether or not it found one for today. */
  offerImport = false;
  importOpen = false;

  constructor(
    private withings: WithingsService,
    private router: Router,
  ) {
    this.state = withings.getCachedState();
  }

  ngOnInit() {
    this.showConnectResult();
    this.withings.status().subscribe({
      next: (status) => this.setState(status.connected ? 'connected' : 'disconnected'),
      error: (error) => {
        // 404: Withings isn't set up for this user. Anything else (offline, 5xx) is
        // probably temporary, so keep the last known state.
        if (error.status === 404) {
          this.setState('hidden');
        }
      },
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
        this.offerImport = true;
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
          this.needsReconnecting();
        } else {
          this.message = 'Could not fetch from Withings';
        }
      },
    });
  }

  onImported(count: number) {
    this.importOpen = false;
    this.message = `Imported ${count} older ${count === 1 ? 'reading' : 'readings'}`;
  }

  /** Withings no longer accepts the connection: back to "Connect Withings". */
  needsReconnecting() {
    this.importOpen = false;
    this.offerImport = false;
    this.setState('disconnected');
    this.message = 'Withings needs connecting again';
  }

  private setState(state: WithingsState) {
    this.state = state;
    this.withings.setCachedState(state);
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
