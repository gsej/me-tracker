import { Injectable } from '@angular/core';
import { HttpClient, HttpResponse } from '@angular/common/http';
import { Observable } from 'rxjs';
import { SettingsService } from '../../settings/settings.service';

/** A weigh-in as the API returns it. Fat and bone are null when the scale didn't measure them. */
export interface WithingsReading {
  date: string;
  weightKg: number;
  fatPercent: number | null;
  boneKg: number | null;
}

/** Whether Withings is set up for this user, and if so whether they have connected. */
export type WithingsState = 'hidden' | 'disconnected' | 'connected';
const STATES: readonly WithingsState[] = ['hidden', 'disconnected', 'connected'];

/** The localStorage key for the last known WithingsState. AuthService and ActAsService clear it. */
export const WITHINGS_STATE_KEY = 'withings_state';

/**
 * Calls the API's /api/withings endpoints. They answer 404 when Withings isn't set up for
 * this user, and `latest` and `readings` answer 409 when the user needs to connect (again).
 * Also remembers the last known state in localStorage, so the UI can show it before
 * `status` answers.
 */
@Injectable({ providedIn: 'root' })
export class WithingsService {
  private baseUrl: string;

  constructor(
    private http: HttpClient,
    settingsService: SettingsService,
  ) {
    this.baseUrl = `${settingsService.settings.apiUrl}/api/withings`;
  }

  status(): Observable<{ connected: boolean }> {
    return this.http.get<{ connected: boolean }>(`${this.baseUrl}/status`);
  }

  /** The Withings page that asks the user to allow access. */
  connect(): Observable<{ url: string }> {
    return this.http.get<{ url: string }>(`${this.baseUrl}/connect`);
  }

  /** The latest weigh-in from the last 48 hours; the body is null (204) when there is none. */
  latest(): Observable<HttpResponse<WithingsReading | null>> {
    return this.http.get<WithingsReading | null>(`${this.baseUrl}/latest`, { observe: 'response' });
  }

  /** Every weigh-in from the last 30 days, newest first. */
  readings(): Observable<WithingsReading[]> {
    return this.http.get<WithingsReading[]>(`${this.baseUrl}/readings`);
  }

  /** The last known state, or 'hidden' if none (or an unknown one) is saved. */
  getCachedState(): WithingsState {
    const value = localStorage.getItem(WITHINGS_STATE_KEY);
    return STATES.find((s) => s === value) ?? 'hidden';
  }

  setCachedState(state: WithingsState): void {
    localStorage.setItem(WITHINGS_STATE_KEY, state);
  }
}

/** Whether `date` falls on today's date in the browser's time zone. */
export function isToday(date: Date): boolean {
  return date.toDateString() === new Date().toDateString();
}
