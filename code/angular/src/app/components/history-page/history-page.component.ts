import { Component, ChangeDetectionStrategy } from '@angular/core';

import { WeightRecordsComponent } from '../weight-records/weight-records.component';

@Component({
  selector: 'app-history-page',
  imports: [WeightRecordsComponent],
  templateUrl: './history-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./history-page.component.scss'],
})
export class HistoryPageComponent {
  // This component now only acts as a container
}
