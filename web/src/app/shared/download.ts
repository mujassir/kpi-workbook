import { HttpClient, HttpErrorResponse, HttpResponse } from '@angular/common/http';
import { Component, inject, input, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { toApiError } from '../core/auth';
import { Icon } from './icon';

/**
 * A download button with a loader while the server prepares the file.
 * The file is fetched here and saved under the name the server gives (Content-Disposition).
 */
@Component({
  selector: 'v-download',
  imports: [Icon],
  template: `
    <div class="dl">
      <button class="btn primary" type="button" (click)="start()" [disabled]="busy()" [attr.aria-busy]="busy()">
        @if (busy()) { <span class="spin" aria-hidden="true"></span> {{ preparing() }} }
        @else { <v-icon name="download" [size]="16" /> {{ label() }} }
      </button>
      @if (error()) { <p class="err" role="alert">{{ error() }}</p> }
    </div>
  `,
  styles: `
    :host { display: inline-block; }
    .dl { display: grid; gap: 6px; justify-items: end; }
    .btn { justify-content: center; min-width: min(230px, 100%); }
    .btn:disabled { opacity: .85; cursor: progress; }
    .spin { width: 14px; height: 14px; border-radius: 50%; border: 2px solid color-mix(in srgb, currentColor 40%, transparent); border-top-color: currentColor; animation: spin .8s linear infinite; }
    @keyframes spin { to { transform: rotate(360deg); } }
    @media (prefers-reduced-motion: reduce) { .spin { animation-duration: 2s; } }
    .err { margin: 0; font-size: 12px; color: var(--bad); max-width: 320px; text-align: right; }
  `,
})
export class Download {
  private http = inject(HttpClient);
  /** The file's URL, e.g. /api/kpi/weeks/{id}/export. */
  url = input.required<string>();
  label = input('Download');
  /** Shown with the loader while the file is prepared. */
  preparing = input('Preparing…');
  /** Used when the server gives no file name. */
  fallbackName = input('download');

  busy = signal(false);
  error = signal<string | null>(null);

  async start(): Promise<void> {
    this.error.set(null); this.busy.set(true);
    try {
      this.save(await firstValueFrom(this.http.get(this.url(), { responseType: 'blob', observe: 'response' })));
    } catch (err) {
      // An error body arrives as a Blob here: read it so the API's message shows.
      if (err instanceof HttpErrorResponse && err.error instanceof Blob) {
        try { err = new HttpErrorResponse({ error: JSON.parse(await err.error.text()), status: err.status, statusText: err.statusText, url: err.url ?? undefined }); }
        catch { /* not JSON */ }
      }
      this.error.set(toApiError(err).message);
    } finally { this.busy.set(false); }
  }

  private save(res: HttpResponse<Blob>): void {
    const a = document.createElement('a');
    a.href = URL.createObjectURL(res.body!);
    a.download = fileName(res.headers.get('Content-Disposition')) ?? this.fallbackName();
    document.body.appendChild(a); a.click(); a.remove();
    setTimeout(() => URL.revokeObjectURL(a.href), 10_000);
  }
}

/** The file name from Content-Disposition: filename*=UTF-8''… first, then filename="…". */
function fileName(cd: string | null): string | null {
  if (!cd) return null;
  const star = /filename\*\s*=\s*(?:UTF-8|utf-8)''([^;]+)/.exec(cd);
  if (star) { try { return decodeURIComponent(star[1].trim()); } catch { /* fall through */ } }
  const plain = /filename\s*=\s*"?([^";]+)"?/.exec(cd);
  return plain ? plain[1].trim() : null;
}
