import { Component, ChangeDetectionStrategy, inject } from '@angular/core';

import {
  WeightChartComponent,
  ChartMeasure,
  ChartRange,
  CommentFilter,
} from '../weight-chart/weight-chart.component';
import { ChartPreferencesService } from '../../services/chart-preferences.service';
import { WeightSummaryComponent } from '../weight-summary/weight-summary.component';

@Component({
  selector: 'app-chart-page',
  imports: [WeightChartComponent, WeightSummaryComponent],
  templateUrl: './chart-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./chart-page.component.scss'],
})
export class ChartPageComponent {
  private readonly preferences = inject(ChartPreferencesService);

  readonly measureOptions: { label: string; value: ChartMeasure }[] = [
    { label: 'Weight', value: 'weight' },
    { label: 'Composition', value: 'composition' },
  ];

  /** What the chart plots; remembered between visits. */
  measure: ChartMeasure = this.preferences.getMeasure();

  readonly rangeOptions: { label: string; range: ChartRange }[] = [
    { label: '1W', range: { days: 7 } },
    { label: '1M', range: { months: 1 } },
    { label: '3M', range: { months: 3 } },
    { label: '1Y', range: { months: 12 } },
    { label: 'All', range: null },
  ];

  /** The saved range, or 3M if none (or an unknown one) is saved. */
  selected =
    this.rangeOptions.find((o) => o.label === this.preferences.getRangeLabel()) ??
    this.rangeOptions[2];

  readonly commentFilterOptions: { label: string; value: CommentFilter }[] = [
    { label: 'None', value: 'none' },
    { label: 'Important', value: 'important' },
    { label: 'All', value: 'all' },
  ];

  /** Which comment markers the chart shows; remembered between visits. */
  commentFilter: CommentFilter = this.preferences.getCommentFilter();

  setMeasure(value: ChartMeasure): void {
    this.measure = value;
    this.preferences.setMeasure(value);
  }

  selectRange(opt: { label: string; range: ChartRange }): void {
    this.selected = opt;
    this.preferences.setRangeLabel(opt.label);
  }

  setCommentFilter(value: CommentFilter): void {
    this.commentFilter = value;
    this.preferences.setCommentFilter(value);
  }
}
