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

/**
 * Calls the API's /api/withings endpoints. They answer 404 when Withings isn't set up for
 * this user, and `latest` answers 409 when the user needs to connect (again).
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
}
