import { Component, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NavigationEnd, Router } from '@angular/router';
import { TranslateService } from '@ngx-translate/core';
import { filter } from 'rxjs';
import { AuthFacadeService } from '../../../core/services/auth/auth-facade.service';
import { ExpiryAlertBadgeService } from '../../../core/services/expiry-alert-badge.service';

@Component({
  selector: 'app-admin-layout',
  standalone: false,
  templateUrl: './admin-layout.component.html',
  styleUrl: './admin-layout.component.scss'
})
export class AdminLayoutComponent {
  private translate = inject(TranslateService);
  auth = inject(AuthFacadeService);

  /**
   * Polica (#16): the number on the bell in the sidebar header (unacknowledged, open expiry alerts). The template reads
   * alertBadge.count(); the refresh happens below.
   */
  readonly alertBadge = inject(ExpiryAlertBadgeService);
  private readonly router = inject(Router);

  currentLang: string;

  languages = [
    { code: 'bs', name: 'Bosanski', flag: '🇧🇦' },
    { code: 'en', name: 'English', flag: '🇬🇧' }
  ];

  constructor() {
    this.currentLang = this.translate.currentLang || 'bs';

    // Polica (#16): load the alert count when the shell opens, and again after every navigation, so the bell is fresh
    // whenever the user moves to another page (one cheap COUNT query each time). takeUntilDestroyed ends the
    // subscription when the layout is destroyed (logout). The job runs hourly on the server, so this is fresh enough
    // without a timer.
    this.alertBadge.refresh();
    this.router.events
      .pipe(
        filter((event) => event instanceof NavigationEnd),
        takeUntilDestroyed()
      )
      .subscribe(() => this.alertBadge.refresh());
  }

  switchLanguage(langCode: string): void {
    this.currentLang = langCode;
    this.translate.use(langCode);
    localStorage.setItem('language', langCode);
  }

  getCurrentLanguage() {
    return this.languages.find(lang => lang.code === this.currentLang);
  }
}
