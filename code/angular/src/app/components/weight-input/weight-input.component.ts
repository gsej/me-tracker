import { Component, ChangeDetectionStrategy } from '@angular/core';
import {
  FormBuilder,
  FormGroup,
  Validators,
  ReactiveFormsModule,
} from '@angular/forms';
import { CommonModule } from '@angular/common';
import { WeightService } from '../../services/weight.service';
import { ExternalReading } from '../../integrations/external-reading';
import { WithingsFetchComponent } from '../../integrations/withings/withings-fetch.component';

@Component({
  selector: 'app-weight-input',
  templateUrl: './weight-input.component.html',
  styleUrls: ['./weight-input.component.scss'],
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [CommonModule, ReactiveFormsModule, WithingsFetchComponent],
})
export class WeightInputComponent {
  weightForm: FormGroup;
  status: string | null = null;
  errorStatusCode: string | null = null;
  showMore = false;
  private successTimer: any;

  constructor(
    private fb: FormBuilder,
    private weightService: WeightService,
  ) {
    this.weightForm = this.fb.group({
      weight: ['', [Validators.required, Validators.min(0)]],
      comment: ['', [Validators.maxLength(200)]],
      important: [false],
      bodyFat: ['', [Validators.min(1), Validators.max(75)]],
      boneKg: ['', [Validators.min(0.5), Validators.max(10)]],
    });
  }

  /** Shows or hides the note and bone mass fields. Hiding clears them, so nothing unseen is submitted. */
  toggleMore() {
    this.showMore = !this.showMore;
    if (!this.showMore) {
      this.weightForm.patchValue({ comment: '', important: false, boneKg: '' });
    }
  }

  /**
   * Fills in the form from an outside reading (e.g. a smart scale). Only the values it has are
   * set; bone mass opens "Show more" so it's visible. Nothing is submitted.
   */
  applyReading(reading: ExternalReading) {
    this.weightForm.patchValue({ weight: reading.weightKg });
    if (reading.fatPercent != null) {
      this.weightForm.patchValue({ bodyFat: reading.fatPercent });
    }
    if (reading.boneKg != null) {
      this.showMore = true;
      this.weightForm.patchValue({ boneKg: reading.boneKg });
    }
  }

  /** An optional numeric field's value, or undefined when left empty. */
  private optionalNumber(value: unknown): number | undefined {
    return value === '' || value == null ? undefined : Number(value);
  }

  private clearStatusAfterDelay() {
    if (this.successTimer) {
      clearTimeout(this.successTimer);
    }
    this.successTimer = setTimeout(() => {
      this.status = null;
    }, 3000);
  }

  onSubmit() {
    if (this.weightForm.valid) {
      const weight = this.weightForm.value.weight;
      const comment = this.weightForm.value.comment?.trim() || undefined;
      const important = !!this.weightForm.value.important;
      const bodyFat = this.optionalNumber(this.weightForm.value.bodyFat);
      const boneKg = this.optionalNumber(this.weightForm.value.boneKg);

      this.weightService.addWeightRecord(weight, comment, important, bodyFat, boneKg).subscribe({
        next: () => {
          this.status = 'Success';
          this.errorStatusCode = null;
          this.weightForm.reset();
          this.showMore = false;
          this.clearStatusAfterDelay();
        },
        error: (error) => {
          console.error('Error submitting weight:', error);
          this.status = 'Error';
          this.errorStatusCode = error.status != null ? String(error.status) : 'Unknown';
          this.clearStatusAfterDelay();
        },
      });
    }
  }
}
