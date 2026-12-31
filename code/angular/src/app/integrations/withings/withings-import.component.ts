import {
  AfterViewInit,
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  EventEmitter,
  OnInit,
  Output,
  ViewChild,
} from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { forkJoin } from 'rxjs';
import { WeightRecord, WeightService } from '../../services/weight.service';
import { WithingsReading, WithingsService, isToday } from './withings.service';

interface Row {
  reading: WithingsReading;
  /** e.g. "Wed 30 Dec, 07:42", in the browser's time zone. */
  when: string;
  /** The weights me-tracker already has for that day, e.g. "64.6 kg". Empty if none. */
  existing: string;
  selected: boolean;
  result: 'saved' | 'failed' | null;
}

/**
 * The window for importing weigh-ins that were missed: the last 30 days from Withings, apart
 * from today's (which "Fetch from Withings" handles). The ticked ones are saved straight away
 * with their own date and time. me-tracker doesn't record where an entry came from, so days that
 * already have one are only pointed out.
 */
@Component({
  selector: 'app-withings-import',
  imports: [DecimalPipe],
  templateUrl: './withings-import.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class WithingsImportComponent implements OnInit, AfterViewInit {
  /** Every ticked reading was saved; how many were, including before a retry. */
  @Output() imported = new EventEmitter<number>();
  /** Withings no longer accepts the connection. */
  @Output() reconnect = new EventEmitter<void>();
  @Output() closed = new EventEmitter<void>();

  @ViewChild('dialog') private dialog!: ElementRef<HTMLDialogElement>;

  rows: Row[] | null = null;
  error: string | null = null;
  saving = false;

  constructor(
    private withings: WithingsService,
    private weightService: WeightService,
  ) {}

  ngOnInit() {
    // Both are needed: without the existing entries, duplicates wouldn't be pointed out.
    forkJoin([this.withings.readings(), this.weightService.getWeightRecords()]).subscribe({
      next: ([readings, records]) => (this.rows = this.buildRows(readings, records)),
      error: (error) => {
        if (error.status === 409) {
          this.reconnect.emit();
        } else {
          this.error = 'Could not fetch older readings';
        }
      },
    });
  }

  ngAfterViewInit() {
    // A native modal dialog, so it covers the whole app although it's inside the sliding pages.
    this.dialog.nativeElement.showModal();
  }

  get selected(): Row[] {
    return (this.rows ?? []).filter((row) => row.selected);
  }

  import() {
    const rows = this.selected;
    let done = 0;
    this.saving = true;
    this.weightService.addPastReadings(rows.map((row) => row.reading)).subscribe({
      next: (saved) => {
        const row = rows[done++];
        row.result = saved ? 'saved' : 'failed';
        // A failed one stays ticked, ready to try again.
        row.selected = !saved;
      },
      complete: () => {
        this.saving = false;
        if (rows.every((row) => row.result === 'saved')) {
          this.imported.emit((this.rows ?? []).filter((row) => row.result === 'saved').length);
        }
      },
    });
  }

  close() {
    if (!this.saving) {
      this.closed.emit();
    }
  }

  /** A click on the dialog element itself, not its contents, is a click on the backdrop. */
  onDialogClick(event: MouseEvent) {
    if (event.target === this.dialog.nativeElement) {
      this.close();
    }
  }

  /** Escape. The parent removes the dialog, so the browser needn't close it. */
  onCancel(event: Event) {
    event.preventDefault();
    this.close();
  }

  private buildRows(readings: WithingsReading[], records: WeightRecord[]): Row[] {
    const weightsByDay = new Map<string, string[]>();
    for (const record of records) {
      const day = new Date(record.date).toDateString();
      const weight = record.weight.toLocaleString([], { minimumFractionDigits: 1, maximumFractionDigits: 2 });
      weightsByDay.set(day, [...(weightsByDay.get(day) ?? []), `${weight} kg`]);
    }

    return readings
      .map((reading) => ({ reading, date: new Date(reading.date) }))
      .filter(({ date }) => !isToday(date))
      .map(({ reading, date }) => ({
        reading,
        when: date.toLocaleString([], {
          weekday: 'short',
          day: 'numeric',
          month: 'short',
          hour: '2-digit',
          minute: '2-digit',
        }),
        existing: (weightsByDay.get(date.toDateString()) ?? []).join(', '),
        selected: false,
        result: null,
      }));
  }
}
