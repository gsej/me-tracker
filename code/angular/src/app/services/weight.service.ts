import { Injectable } from '@angular/core';
import { HttpClient } from '@angular/common/http';
import { BehaviorSubject, Observable, concat, of } from 'rxjs';
import { catchError, finalize, map, tap } from 'rxjs/operators';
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

/** A reading taken earlier, to be saved with its own date (see addPastReadings). */
export interface PastReading {
  date: string;
  weightKg: number;
  fatPercent: number | null;
  boneKg: number | null;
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
          this.errorSubject.next(error.status === 401 ? "You're not signed in" : `Error: ${error.status || 'Unknown'}`);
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

  /** The records as the API holds them (UTC dates), without touching what the pages show. */
  getWeightRecords(): Observable<WeightRecord[]> {
    return this.http
      .get<WeightsCollection>(`${this.apiUrl}/api/weights`)
      .pipe(map((data) => data.weightRecords));
  }

  /**
   * Saves readings with their own dates, one after another. Emits for each, in order, whether
   * it was saved; one failing doesn't stop the rest. The pages are refreshed once, at the end.
   */
  addPastReadings(readings: PastReading[]): Observable<boolean> {
    const saves = readings.map((reading) =>
      this.http
        .post<void>(`${this.apiUrl}/api/weight`, {
          date: reading.date,
          weight: reading.weightKg,
          bodyFatPercent: reading.fatPercent,
          boneKg: reading.boneKg,
        })
        .pipe(
          map(() => true),
          catchError((error) => {
            console.error('Error saving an older reading:', error);
            return of(false);
          }),
        ),
    );
    return concat(...saves).pipe(finalize(() => this.refreshAll()));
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
