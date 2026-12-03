import { Injectable } from '@angular/core';

import { CommentFilter } from '../components/weight-chart/weight-chart.component';

const COMMENT_FILTERS: readonly CommentFilter[] = ['all', 'important', 'none'];

/** Remembers the chart page's choices (comment filter, time range) in localStorage. */
@Injectable({ providedIn: 'root' })
export class ChartPreferencesService {
  private readonly commentFilterKey = 'chart_comment_filter';
  private readonly rangeKey = 'chart_range';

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
}
