import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject } from 'rxjs';
import { SettingsService } from '../settings/settings.service';

/** A comment on one of the day's weighings. */
export interface ReportComment {
  text: string;
  important: boolean;
}

export interface WeightReportEntry {
  date: string;
  recordedWeight: number;
  averageWeight: number;
  bmi: number;
  oneWeekChange: number;
  twoWeekChange: number;
  fourWeekChange: number;
  twelveWeekChange: number;
  /** Comments from that day's weighings (empty if none). */
  comments: ReportComment[];
  /** That day's body fat %; null on days without a fat reading. */
  recordedFatPercent: number | null;
  /** Moving average body fat (kg); null before the first fat reading. */
  averageFatKg: number | null;
}

export interface WeightReport {
  entries: WeightReportEntry[];
}

@Injectable({
  providedIn: 'root'
})
export class WeightReportService {

  private weightReportSubject = new BehaviorSubject<WeightReport | null>(null);
  public weightReport$ = this.weightReportSubject.asObservable();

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

  loadWeightReport(): void {
    this.isLoadingSubject.next(true);
    this.errorSubject.next(null);

    this.http.get<WeightReport>(`${this.apiUrl}/api/report`)
      .subscribe({
        next: (data) => {
          const sortedEntries = [...data.entries].sort((a, b) => {
            return new Date(b.date).getTime() - new Date(a.date).getTime();
          });

          this.weightReportSubject.next({ entries: sortedEntries });
          this.isLoadingSubject.next(false);
        },
        error: (error) => {
          console.error('Error fetching weight report:', error);
          this.errorSubject.next(error.status === 401 ? 'Error: 401 - API key must be supplied' : `Error: ${error.status || 'Unknown'}`);
          this.isLoadingSubject.next(false);
        }
      });
  }
}
