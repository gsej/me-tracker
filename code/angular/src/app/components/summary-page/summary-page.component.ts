import { Component, ChangeDetectionStrategy } from '@angular/core';

import { WeightSummaryComponent } from '../weight-summary/weight-summary.component';

@Component({
  selector: 'app-summary-page',
  imports: [WeightSummaryComponent],
  templateUrl: './summary-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./summary-page.component.scss'],
})
export class SummaryPageComponent {}
