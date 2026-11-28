import { Component, ChangeDetectionStrategy } from '@angular/core';

import { WeightChartComponent, ChartRange } from '../weight-chart/weight-chart.component';
import { WeightSummaryComponent } from '../weight-summary/weight-summary.component';

@Component({
  selector: 'app-chart-page',
  imports: [WeightChartComponent, WeightSummaryComponent],
  templateUrl: './chart-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./chart-page.component.scss'],
})
export class ChartPageComponent {
  readonly rangeOptions: { label: string; range: ChartRange }[] = [
    { label: '1W', range: { days: 7 } },
    { label: '1M', range: { months: 1 } },
    { label: '3M', range: { months: 3 } },
    { label: '1Y', range: { months: 12 } },
    { label: 'All', range: null },
  ];

  /** 3M is the default selection. */
  selected = this.rangeOptions[2];

  /** Show only important comment markers; untick for all of them. On each time the app opens. */
  importantOnly = true;
}
