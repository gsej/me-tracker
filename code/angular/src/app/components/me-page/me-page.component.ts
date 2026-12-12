import { ChangeDetectionStrategy, Component, Input } from '@angular/core';
import { UserDetails } from '../../services/current-user.service';

/**
 * The 4th page for non-admins: the caller's own details from /api/me, read-only. Admins get
 * the Users page in this slot instead, which already includes their own row.
 */
@Component({
  selector: 'app-me-page',
  templateUrl: './me-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class MePageComponent {
  @Input() user: UserDetails | null = null;
}
