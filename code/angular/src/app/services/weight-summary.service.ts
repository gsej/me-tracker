import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject } from 'rxjs';
import { SettingsService } from '../settings/settings.service';

/** One measure: its latest value and its change over 1/2/4/12 weeks. Null means no data. */
export interface SummaryRow {
  now: number | null;
  oneWeekChange: number | null;
  twoWeekChange: number | null;
  fourWeekChange: number | null;
  twelveWeekChange: number | null;
}

/** The latest figures and recent changes. The *Percent rows are % of average weight (changes in points). */
export interface WeightSummary {
  date: string;
  weight: SummaryRow;
  bmi: SummaryRow;
  fatKg: SummaryRow;
  muscleKg: SummaryRow;
  boneKg: SummaryRow;
  fatPercent: SummaryRow;
  musclePercent: SummaryRow;
  bonePercent: SummaryRow;
}

@Injectable({
  providedIn: 'root'
})
export class WeightSummaryService {

  private weightSummarySubject = new BehaviorSubject<WeightSummary | null>(null);
  public weightSummary$ = this.weightSummarySubject.asObservable();

  private isLoadingSubject = new BehaviorSubject<boolean>(false);
  public isLoading$ = this.isLoadingSubject.asObservable();

  private errorSubject = new BehaviorSubject<string | null>(null);
  public error$ = this.errorSubject.asObservable();

  private apiUrl: string;

  constructor(
    private http: HttpClient,
    private settingsService: SettingsService
  ) {
    this.apiUrl = this.settingsService.settings.apiUrl;
  }

  loadWeightSummary(): void {
    this.isLoadingSubject.next(true);
    this.errorSubject.next(null);

    // 204 No Content (no weights yet) arrives as a null body.
    this.http.get<WeightSummary | null>(`${this.apiUrl}/api/report/summary`)
      .subscribe({
        next: (data) => {
          this.weightSummarySubject.next(data);
          this.isLoadingSubject.next(false);
        },
        error: (error) => {
          console.error('Error fetching weight summary:', error);
          this.errorSubject.next(error.status === 401 ? 'Error: 401 - API key must be supplied' : `Error: ${error.status || 'Unknown'}`);
          this.isLoadingSubject.next(false);
        }
      });
  }
}
