import { Component, ChangeDetectionStrategy } from '@angular/core';

import { WeightReportComponent } from '../weight-report/weight-report.component';

@Component({
  selector: 'app-report-page',
  imports: [WeightReportComponent],
  templateUrl: './report-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./report-page.component.scss'],
})
export class ReportPageComponent {
  // This component now only acts as a container
}
