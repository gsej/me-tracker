import { Component, ChangeDetectionStrategy } from '@angular/core';
import { WeightInputComponent } from '../weight-input/weight-input.component';

@Component({
  selector: 'app-input-page',
  imports: [WeightInputComponent],
  templateUrl: './input-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './input-page.component.scss',
})
export class InputPageComponent {}
