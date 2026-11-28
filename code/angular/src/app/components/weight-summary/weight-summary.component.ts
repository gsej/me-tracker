import { Component, OnInit, ChangeDetectionStrategy, inject } from '@angular/core';
import { CommonModule } from '@angular/common';
import { SummaryRow, WeightSummary, WeightSummaryService } from '../../services/weight-summary.service';

type Units = 'kg' | '%';

interface DisplayRow {
  label: string;
  row: SummaryRow;
}

@Component({
  selector: 'app-weight-summary',
  imports: [CommonModule],
  templateUrl: './weight-summary.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./weight-summary.component.scss'],
})
export class WeightSummaryComponent implements OnInit {
  private readonly weightSummaryService = inject(WeightSummaryService);

  readonly weightSummary$ = this.weightSummaryService.weightSummary$;
  readonly isLoading$ = this.weightSummaryService.isLoading$;
  readonly error$ = this.weightSummaryService.error$;

  /** Whether fat, muscle and bone show as kg or as % of weight. Weight and BMI are unaffected. */
  units: Units = 'kg';

  ngOnInit(): void {
    this.loadWeightSummary();
  }

  loadWeightSummary(): void {
    this.weightSummaryService.loadWeightSummary();
  }

  onRetry(): void {
    this.loadWeightSummary();
  }

  rows(summary: WeightSummary): DisplayRow[] {
    const pct = this.units === '%';
    const unit = `(${this.units})`;
    return [
      { label: 'Weight (kg)', row: summary.weight },
      { label: 'BMI', row: summary.bmi },
      { label: `Fat ${unit}`, row: pct ? summary.fatPercent : summary.fatKg },
      { label: `Muscle ${unit}`, row: pct ? summary.musclePercent : summary.muscleKg },
      { label: `Bone ${unit}`, row: pct ? summary.bonePercent : summary.boneKg },
    ];
  }

  changes(row: SummaryRow): (number | null)[] {
    return [row.oneWeekChange, row.twoWeekChange, row.fourWeekChange, row.twelveWeekChange];
  }

  formatDate(date: string): string {
    return new Date(date).toLocaleDateString();
  }
}
