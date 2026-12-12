import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { Observable } from 'rxjs';
import { SettingsService } from '../../settings/settings.service';
import { UserDetails } from '../../services/current-user.service';

/** The admin-only /api/users endpoints (the API answers 403 for anyone else). */
@Injectable({ providedIn: 'root' })
export class AdminUsersService {
  private baseUrl: string;

  constructor(
    private http: HttpClient,
    settingsService: SettingsService,
  ) {
    this.baseUrl = `${settingsService.settings.apiUrl}/api/users`;
  }

  getAll(): Observable<UserDetails[]> {
    return this.http.get<UserDetails[]>(this.baseUrl);
  }

  update(
    userId: string,
    heightInCm: number,
    isAdmin: boolean,
    withingsEnabled: boolean,
  ): Observable<UserDetails> {
    return this.http.put<UserDetails>(`${this.baseUrl}/${encodeURIComponent(userId)}`, {
      heightInCm,
      isAdmin,
      withingsEnabled,
    });
  }

  /** Makes managerId manage managedId; returns the manager. */
  addManages(managerId: string, managedId: string): Observable<UserDetails> {
    return this.http.put<UserDetails>(this.managesUrl(managerId, managedId), null);
  }

  /** Stops managerId managing managedId; returns the manager. */
  removeManages(managerId: string, managedId: string): Observable<UserDetails> {
    return this.http.delete<UserDetails>(this.managesUrl(managerId, managedId));
  }

  private managesUrl(managerId: string, managedId: string): string {
    return `${this.baseUrl}/${encodeURIComponent(managerId)}/manages/${encodeURIComponent(managedId)}`;
  }
}
