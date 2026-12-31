import { Injectable, inject, signal } from '@angular/core';
import { ActAsService } from './act-as.service';
import { WITHINGS_STATE_KEY } from '../integrations/withings/withings.service';
import { SettingsService } from '../settings/settings.service';

/**
 * Signing in and out through Keycloak. The API does the work and sets an HttpOnly session
 * cookie, so this only navigates to it and tracks whether the API has refused us.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly apiUrl = inject(SettingsService).settings.apiUrl;

  /**
   * The cookie only works when the API shares the frontend's origin (apiUrl ''), as it does
   * when deployed. Local development uses an API key instead (see apiInterceptor).
   */
  readonly canSignIn = this.apiUrl === '';

  private readonly signedOutSignal = signal(false);
  /** True once the API has answered 401: no session, or an expired one. */
  readonly signedOut = this.signedOutSignal.asReadonly();

  constructor() {
    // The API key that earlier versions kept here; nothing uses it now.
    localStorage.removeItem('api_key');
  }

  markSignedOut(): void {
    this.signedOutSignal.set(true);
  }

  signIn(): void {
    this.forgetUser();
    location.assign(`${this.apiUrl}/api/auth/login`);
  }

  signOut(): void {
    this.forgetUser();
    location.assign(`${this.apiUrl}/api/auth/logout`);
  }

  /** Who we were acting as and the cached Withings state belong to the user who was signed in. */
  private forgetUser(): void {
    localStorage.removeItem(ActAsService.storageKey);
    localStorage.removeItem(WITHINGS_STATE_KEY);
  }
}
