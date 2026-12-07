import { ChangeDetectionStrategy, Component, Input, OnInit } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';
import { UserDetails } from '../../services/current-user.service';
import { AdminUsersService } from './admin-users.service';

/**
 * The admin page (only shown to admins): every user, and a form to change the selected
 * user's height, admin flag and Withings access. Users can't be created here; they appear once they have
 * used the app with their API key.
 */
@Component({
  selector: 'app-admin-page',
  imports: [FormsModule],
  templateUrl: './admin-page.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
})
export class AdminPageComponent implements OnInit {
  /** The signed-in admin, who can't remove their own admin rights. */
  @Input() currentUserId = '';

  users: UserDetails[] = [];
  selected: UserDetails | null = null;
  heightInCm = 0;
  isAdmin = false;
  withingsEnabled = false;
  busy = false;
  message: string | null = null;

  constructor(private adminUsers: AdminUsersService) {}

  ngOnInit() {
    this.load();
  }

  load() {
    this.adminUsers.getAll().subscribe({
      next: (users) => {
        this.users = users;
        if (this.selected) {
          this.selected = users.find((u) => u.userId === this.selected!.userId) ?? null;
        }
      },
      error: () => (this.message = 'Could not load users'),
    });
  }

  select(user: UserDetails) {
    this.selected = user;
    this.heightInCm = user.heightInCm;
    this.isAdmin = user.isAdmin;
    this.withingsEnabled = user.withingsEnabled;
    this.message = null;
  }

  get isSelf(): boolean {
    return this.selected?.userId === this.currentUserId;
  }

  save() {
    if (!this.selected) {
      return;
    }
    this.busy = true;
    this.message = null;
    this.adminUsers
      .update(this.selected.userId, this.heightInCm, this.isAdmin, this.withingsEnabled)
      .subscribe({
        next: (user) => {
          this.busy = false;
          this.users = this.users.map((u) => (u.userId === user.userId ? user : u));
          this.selected = user;
          this.message = `Saved ${user.userId}`;
        },
        error: (error: HttpErrorResponse) => {
          this.busy = false;
          this.message =
            error.status === 400 && typeof error.error === 'string'
              ? error.error
              : 'Could not save';
        },
      });
  }
}
