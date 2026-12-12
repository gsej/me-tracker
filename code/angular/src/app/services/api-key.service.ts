import { Injectable } from '@angular/core';
import { WITHINGS_STATE_KEY } from '../integrations/withings/withings.service';
import { ActAsService } from './act-as.service';

/** Single owner of the API key stored in localStorage. */
@Injectable({ providedIn: 'root' })
export class ApiKeyService {
  private readonly storageKey = 'api_key';

  get(): string | null {
    return localStorage.getItem(this.storageKey);
  }

  /**
   * Also forgets the cached Withings state and who we were acting as, which belonged to the
   * previous key's user.
   */
  set(value: string): void {
    localStorage.setItem(this.storageKey, value);
    localStorage.removeItem(WITHINGS_STATE_KEY);
    localStorage.removeItem(ActAsService.storageKey);
  }
}
