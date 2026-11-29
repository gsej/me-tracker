import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject, Observable } from 'rxjs';
import { tap } from 'rxjs/operators';
import { SettingsService } from '../settings/settings.service';
import { WeightReportService } from './weight-report.service';
import { WeightSummaryService } from './weight-summary.service';

export interface WeightRecord {
  weightId: string;
  date: string;
  weight: number;
  comment?: string;
  /** The comment is important (red on the chart). Only meaningful with a comment. */
  important: boolean;
  /** Body fat in kg; null/absent when not measured. */
  fatKg?: number | null;
  /** Bone mass in kg (an occasional reading); null/absent when not measured. */
  boneKg?: number | null;
}

export interface WeightsCollection {
  weightRecords: WeightRecord[];
}

@Injectable({
  providedIn: 'root'
})
export class WeightService {

  private weightRecordsSubject = new BehaviorSubject<WeightRecord[]>([]);
  public weightRecords$ = this.weightRecordsSubject.asObservable();

  private isLoadingSubject = new BehaviorSubject<boolean>(false);
  public isLoading$ = this.isLoadingSubject.asObservable();

  private errorSubject = new BehaviorSubject<string | null>(null);
  public error$ = this.errorSubject.asObservable();

  private apiUrl: string;

  constructor(
    private http: HttpClient,
    private settingsService: SettingsService,
    private weightReportService: WeightReportService,
    private weightSummaryService: WeightSummaryService
  ) {
    this.apiUrl = this.settingsService.settings.apiUrl;
  }

  /** Reloads everything built from the weights: the records list, the chart's report and the summary. */
  private refreshAll(): void {
    this.loadWeightRecords();
    this.weightReportService.loadWeightReport();
    this.weightSummaryService.loadWeightSummary();
  }

  loadWeightRecords(): void {
    this.isLoadingSubject.next(true);
    this.errorSubject.next(null);

    this.http.get<WeightsCollection>(`${this.apiUrl}/api/weights`)
      .subscribe({
        next: (data) => {

          const sortedRecords = [...data.weightRecords].sort((a, b) => {
            return new Date(b.date).getTime() - new Date(a.date).getTime();
          });

          const formattedRecords = sortedRecords.map(record => ({
            weightId: record.weightId,
            date: new Date(record.date).toLocaleDateString(),
            weight: record.weight,
            comment: record.comment,
            important: record.important ?? false,
            fatKg: record.fatKg ?? null,
            boneKg: record.boneKg ?? null
          }));
          this.weightRecordsSubject.next(formattedRecords);
          this.isLoadingSubject.next(false);
        },
        error: (error) => {
          console.error('Error fetching weight records:', error);
          this.errorSubject.next(error.status === 401 ? 'Error: 401 - API key must be supplied' : `Error: ${error.status || 'Unknown'}`);
          this.isLoadingSubject.next(false);
        }
      });
  }

  addWeightRecord(weight: number, comment?: string, important = false, bodyFatPercent?: number, boneKg?: number): Observable<void> {
    const payload = {
      weight: weight,
      date: new Date(),
      comment: comment,
      important: !!comment && important,
      bodyFatPercent: bodyFatPercent ?? null,
      boneKg: boneKg ?? null
    };

    return this.http.post<void>(`${this.apiUrl}/api/weight`, payload)
      .pipe(
        tap(() => {
          // After a successful change, refresh the list, chart and summary
          this.refreshAll();
        })
      );
  }

  updateComment(weightId: string, comment: string | null, important: boolean): Observable<void> {
    return this.http.put<void>(`${this.apiUrl}/api/weight/${weightId}`, {
      comment,
      important: comment != null && important,
    })
      .pipe(
        tap(() => {
          // After a successful change, refresh the list, chart and summary
          this.refreshAll();
        })
      );
  }

  deleteWeightRecord(weightId: string): Observable<void> {
    return this.http.delete<void>(`${this.apiUrl}/api/weight/${weightId}`)
      .pipe(
        tap(() => {
          // After a successful change, refresh the list, chart and summary
          this.refreshAll();
        })
      );
  }
}
