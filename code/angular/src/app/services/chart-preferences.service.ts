import { Injectable } from '@angular/core';

import { ChartMeasure, CommentFilter } from '../components/weight-chart/weight-chart.component';

const COMMENT_FILTERS: readonly CommentFilter[] = ['all', 'important', 'none'];
const MEASURES: readonly ChartMeasure[] = ['weight', 'composition'];

/** Whether the summary shows fat, muscle and bone as kg or as % of weight. */
export type Units = 'kg' | '%';
const UNITS: readonly Units[] = ['kg', '%'];

/**
 * Remembers the chart page's choices (measure, comment filter, time range, summary units)
 * in localStorage.
 */
@Injectable({ providedIn: 'root' })
export class ChartPreferencesService {
  private readonly commentFilterKey = 'chart_comment_filter';
  private readonly rangeKey = 'chart_range';
  private readonly summaryUnitsKey = 'chart_summary_units';
  private readonly measureKey = 'chart_measure';

  /** The saved measure, or 'weight' if none (or an unknown one) is saved. */
  getMeasure(): ChartMeasure {
    const value = localStorage.getItem(this.measureKey);
    return MEASURES.find((m) => m === value) ?? 'weight';
  }

  setMeasure(value: ChartMeasure): void {
    localStorage.setItem(this.measureKey, value);
  }

  /** The saved comment filter, or 'important' if none (or an unknown one) is saved. */
  getCommentFilter(): CommentFilter {
    const value = localStorage.getItem(this.commentFilterKey);
    return COMMENT_FILTERS.find((f) => f === value) ?? 'important';
  }

  setCommentFilter(value: CommentFilter): void {
    localStorage.setItem(this.commentFilterKey, value);
  }

  /** The saved range label (e.g. '3M'), or null. The caller checks it against its options. */
  getRangeLabel(): string | null {
    return localStorage.getItem(this.rangeKey);
  }

  setRangeLabel(label: string): void {
    localStorage.setItem(this.rangeKey, label);
  }

  /** The saved summary units, or 'kg' if none (or an unknown one) is saved. */
  getSummaryUnits(): Units {
    const value = localStorage.getItem(this.summaryUnitsKey);
    return UNITS.find((u) => u === value) ?? 'kg';
  }

  setSummaryUnits(value: Units): void {
    localStorage.setItem(this.summaryUnitsKey, value);
  }
}
