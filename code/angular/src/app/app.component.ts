import {
  Component,
  ViewChild,
  ElementRef,
  AfterViewInit,
  HostListener,
  ChangeDetectionStrategy,
} from '@angular/core';
import { Router, ActivatedRoute } from '@angular/router';
import { ReactiveFormsModule } from '@angular/forms';
import { HttpErrorResponse } from '@angular/common/http';

import { SettingsService } from './settings/settings.service';
import { HealthService } from './services/health.service';
import { PiComponent } from './components/pi/pi.component';
import { UpdateBannerComponent } from './components/update-banner/update-banner.component';
import { InputPageComponent } from './components/input-page/input-page.component';
import { HistoryPageComponent } from './components/history-page/history-page.component';
import { ChartPageComponent } from './components/chart-page/chart-page.component';
import { AdminPageComponent } from './components/admin-page/admin-page.component';
import { MePageComponent } from './components/me-page/me-page.component';
import { ActAsComponent } from './components/act-as/act-as.component';
import { CurrentUserService, MeDetails } from './services/current-user.service';
import { ActAsService } from './services/act-as.service';
import { AuthService } from './services/auth.service';

@Component({
  selector: 'app-root',
  imports: [
    ReactiveFormsModule,
    InputPageComponent,
    HistoryPageComponent,
    ChartPageComponent,
    AdminPageComponent,
    MePageComponent,
    ActAsComponent,
    PiComponent,
    UpdateBannerComponent,
  ],
  templateUrl: './app.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrl: './app.component.scss',
})
export class AppComponent implements AfterViewInit {
  title = 'me-tracker';
  public gitHash: string = 'not set';
  public apiGitHash: string = '…';

  currentPage: number = 0;
  totalPages: number = 3;
  startX: number = 0;

  // The horizontally-scrollable element (if any) under the finger when a swipe starts.
  // While it still has room to scroll in the swipe direction we let it scroll instead of
  // changing page, so e.g. scrolling the report table's columns no longer flips the page.
  private horizontalScroller: HTMLElement | null = null;

  // True when the current touch began inside an element marked [data-no-page-swipe] (e.g. the
  // settings modal). Such touches never change page.
  private swipeDisabled = false;

  isInitialLoad: boolean = true;

  pageNames: string[] = ['input', 'history', 'chart'];

  // Set from /api/me. Admins get a 4th page, 'admin', at the end; everyone else gets 'me'.
  // While acting as a managed user these describe that user (never an admin page), and
  // realUserId is the user who is signed in.
  currentUser: MeDetails | null = null;
  currentUserId = '';
  isAdmin = false;
  realUserId = '';
  actingAs: string | null = null;

  @ViewChild('pagesContainer') pagesContainer!: ElementRef;

  public swaggerUrl: string = '';

  constructor(
    settingsService: SettingsService,
    healthService: HealthService,
    currentUserService: CurrentUserService,
    private actAsService: ActAsService,
    public auth: AuthService,
    private router: Router,
    private route: ActivatedRoute,
  ) {
    this.gitHash = settingsService.settings.gitHash;
    this.swaggerUrl = settingsService.settings.apiUrl + '/swagger/index.html';

    healthService.getApiGitHash().subscribe({
      next: (hash) => (this.apiGitHash = hash),
      error: () => (this.apiGitHash = 'unknown'),
    });

    currentUserService.load().subscribe({
      next: (user) => {
        this.currentUser = user;
        this.currentUserId = user.userId;
        this.realUserId = user.realUserId ?? user.userId;
        this.actingAs = user.realUserId ? user.userId : null;
        // The API refuses admin endpoints while acting as someone, so no Users page then.
        this.isAdmin = user.isAdmin && !this.actingAs;
        this.addFourthPage(this.isAdmin ? 'admin' : 'me');
      },
      error: (error: HttpErrorResponse) => {
        // Acting as someone we no longer manage: go back to being ourselves.
        if (error.status === 403 && actAsService.get()) {
          actAsService.switchTo(null);
        }
        // Otherwise not signed in (see showSignIn), or the API is unreachable: just the normal pages.
      },
    });
  }

  /** The API refused us and signing in can fix it: covers the pages, but not π. */
  get showSignIn(): boolean {
    return this.auth.canSignIn && this.auth.signedOut();
  }

  /** The API sends the browser back to /?signin=failed when a sign-in doesn't work. */
  get signInFailed(): boolean {
    return this.route.snapshot.queryParamMap.get('signin') === 'failed';
  }

  stopActingAs() {
    this.actAsService.switchTo(null);
  }

  private addFourthPage(name: 'admin' | 'me') {
    this.pageNames = [...this.pageNames, name];
    this.totalPages = this.pageNames.length;
    // A deep link to ?page=admin or ?page=me arrived before we knew who the user is.
    if (this.route.snapshot.queryParamMap.get('page') === name) {
      this.currentPage = this.pageNames.indexOf(name);
      // Wait for the page to render before moving to it.
      setTimeout(() => {
        this.disableTransitionTemporarily();
        this.updatePagePosition();
      });
    }
  }

  ngAfterViewInit() {
    this.route.queryParams.subscribe((params) => {
      const page = params['page'];
      if (page !== undefined) {
        const pageIndex = this.pageNames.indexOf(page);
        if (pageIndex !== -1) {
          this.currentPage = pageIndex;
        }
      }

      if (this.isInitialLoad) {
        this.disableTransitionTemporarily();
        this.updatePagePosition();
        this.isInitialLoad = false;
      } else {
        this.updatePagePosition();
      }
    });
  }

  onTouchStart(event: TouchEvent) {
    this.startX = event.touches[0].clientX;
    this.horizontalScroller = this.findHorizontalScroller(
      event.target as HTMLElement | null,
    );
    const target = event.target as Element | null;
    this.swipeDisabled = target?.closest('[data-no-page-swipe]') != null;
  }

  onTouchMove(event: TouchEvent) {
    if (this.swipeDisabled) {
      return;
    }
    const currentX = event.touches[0].clientX;
    const diff = this.startX - currentX;

    if (Math.abs(diff) <= 100) {
      return;
    }

    // If the swipe started inside something that can still scroll horizontally in this
    // direction, let it scroll rather than changing page. Only once it's at the edge
    // (or there's no such scroller) does the swipe fall through to page navigation.
    if (this.horizontalScroller) {
      const scroller = this.horizontalScroller;
      const maxScrollLeft = scroller.scrollWidth - scroller.clientWidth;
      const atStart = scroller.scrollLeft <= 0;
      const atEnd = scroller.scrollLeft >= maxScrollLeft - 1;

      if (diff > 0 && !atEnd) {
        // Swiping left with columns still to reveal on the right.
        return;
      }
      if (diff < 0 && !atStart) {
        // Swiping right with columns still to reveal on the left.
        return;
      }
    }

    if (diff > 0 && this.currentPage < this.totalPages - 1) {
      // Swipe left
      this.goToPage(this.currentPage + 1);
    } else if (diff < 0 && this.currentPage > 0) {
      // Swipe right
      this.goToPage(this.currentPage - 1);
    }
    this.startX = currentX;
  }

  // Walk up from the touch target to the paging container, returning the first ancestor
  // that actually overflows horizontally and is allowed to scroll (overflow-x auto/scroll).
  private findHorizontalScroller(
    element: HTMLElement | null,
  ): HTMLElement | null {
    const container = this.pagesContainer?.nativeElement as
      | HTMLElement
      | undefined;

    while (element && element !== container) {
      if (element.scrollWidth > element.clientWidth) {
        const overflowX = getComputedStyle(element).overflowX;
        if (overflowX === 'auto' || overflowX === 'scroll') {
          return element;
        }
      }
      element = element.parentElement;
    }

    return null;
  }

  // Left/right arrow keys change page on a laptop, unless the user is typing in a field,
  // holding a modifier (Alt+Left is browser Back), or a modal (e.g. settings) is open.
  @HostListener('document:keydown', ['$event'])
  onKeyDown(event: KeyboardEvent) {
    if (event.key !== 'ArrowLeft' && event.key !== 'ArrowRight') {
      return;
    }
    if (
      event.defaultPrevented ||
      event.altKey ||
      event.ctrlKey ||
      event.metaKey ||
      event.shiftKey
    ) {
      return;
    }
    const target = event.target as HTMLElement | null;
    if (
      target?.closest('input, textarea, select, [contenteditable]') != null ||
      document.querySelector('[aria-modal="true"]') != null
    ) {
      return;
    }

    const next =
      event.key === 'ArrowRight' ? this.currentPage + 1 : this.currentPage - 1;
    if (next >= 0 && next < this.totalPages) {
      event.preventDefault();
      this.goToPage(next);
    }
  }

  @HostListener('window:resize')
  onResize() {
    this.updatePagePosition();
  }

  goToPage(pageIndex: number) {
    if (pageIndex >= 0 && pageIndex < this.totalPages) {
      this.currentPage = pageIndex;
      // Update URL with the current page name
      this.router.navigate([], {
        relativeTo: this.route,
        queryParams: { page: this.pageNames[pageIndex] },
        queryParamsHandling: 'merge',
      });
      this.updatePagePosition();
    }
  }

  // Temporarily disable the transition effect
  private disableTransitionTemporarily() {
    if (this.pagesContainer) {
      const containerElement = this.pagesContainer.nativeElement;
      containerElement.classList.remove('transition-transform');

      // Re-enable the transition after position is set
      setTimeout(() => {
        containerElement.classList.add('transition-transform');
      }, 50);
    }
  }

  private updatePagePosition() {
    if (this.pagesContainer) {
      const containerElement = this.pagesContainer.nativeElement;
      const containerWidth = containerElement.offsetWidth;
      containerElement.style.transform = `translateX(-${this.currentPage * containerWidth}px)`;
    }
  }
}
