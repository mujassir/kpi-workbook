import { Component, ElementRef, Injectable, effect, inject, signal, viewChild } from '@angular/core';
import { Icon } from './icon';

export interface ConfirmOptions {
  title: string;
  message: string;
  /** The confirming button's text, e.g. "Delete". */
  ok: string;
  /** A destructive action: the confirming button is red. */
  danger?: boolean;
  /** For what cannot be undone: the confirming button stays off until this text is typed (capitals and spaces at the ends ignored). */
  typeToConfirm?: string;
}
interface Open extends ConfirmOptions { resolve: (yes: boolean) => void; }

/** A confirm prompt in the app's theme: `if (!await confirm.ask({ … })) return;` */
@Injectable({ providedIn: 'root' })
export class Confirm {
  readonly open = signal<Open | null>(null);

  ask(o: ConfirmOptions): Promise<boolean> {
    this.open()?.resolve(false); // a newer prompt replaces one still open
    return new Promise(resolve => this.open.set({ ...o, resolve }));
  }

  close(yes: boolean): void {
    const o = this.open();
    if (!o) return;
    this.open.set(null);
    o.resolve(yes);
  }
}

/** Rendered once, in the app root. Esc, Cancel or a click outside answer no. */
@Component({
  selector: 'v-confirm',
  imports: [Icon],
  template: `
    <dialog #dlg (cancel)="$event.preventDefault(); confirm.close(false)" (click)="outside($event)"
            [attr.aria-labelledby]="'confirm-title'" [attr.aria-describedby]="'confirm-text'">
      @if (confirm.open(); as o) {
        <div class="box" [class.danger]="o.danger">
          <span class="mark"><v-icon [name]="o.danger ? 'trash' : 'info'" [size]="20" /></span>
          <div class="body">
            <h2 id="confirm-title">{{ o.title }}</h2>
            <p id="confirm-text">{{ o.message }}</p>
            @if (o.typeToConfirm) {
              <label class="type"><span>Type <strong>{{ o.typeToConfirm }}</strong> to confirm</span>
                <input type="text" autocomplete="off" spellcheck="false" [value]="typed()" (input)="typed.set($any($event.target).value)"
                       (keydown.enter)="matches(o) && confirm.close(true)" /></label>
            }
          </div>
          <div class="actions">
            <button #no class="btn" type="button" (click)="confirm.close(false)">Cancel</button>
            <button class="btn ok" [class.primary]="!o.danger" type="button" [disabled]="!matches(o)" (click)="confirm.close(true)">{{ o.ok }}</button>
          </div>
        </div>
      }
    </dialog>
  `,
  styles: `
    dialog { padding: 0; border: 1px solid var(--border); border-radius: var(--radius-lg); background: var(--surface-solid); color: var(--text);
             box-shadow: var(--shadow-lg); width: min(440px, calc(100vw - 32px)); }
    dialog::backdrop { background: var(--scrim); backdrop-filter: blur(3px); }
    dialog[open] { animation: pop .18s var(--ease); }
    @keyframes pop { from { opacity: 0; transform: translateY(6px) scale(.98); } }
    .box { display: grid; grid-template-columns: auto 1fr; gap: 16px; padding: 22px 22px 18px; }
    .mark { display: grid; place-items: center; width: 40px; height: 40px; border-radius: 12px; background: var(--accent-soft); color: var(--accent-strong); }
    .danger .mark { background: var(--bad-soft, rgba(192, 38, 45, .12)); color: var(--bad); }
    h2 { margin: 2px 0 6px; font-size: 17px; }
    p { margin: 0; color: var(--text-2); font-size: 14px; line-height: 1.45; }
    .actions { grid-column: 1 / -1; display: flex; justify-content: flex-end; gap: 10px; margin: 6px -22px -18px; padding: 14px 22px; background: var(--surface-2); border-top: 1px solid var(--border); border-radius: 0 0 var(--radius-lg) var(--radius-lg); }
    .danger .ok { background: var(--bad); border-color: transparent; color: var(--on-bad); }
    .danger .ok:hover { background: var(--bad); color: var(--on-bad); filter: brightness(1.08); }
    .ok:disabled { opacity: .5; cursor: not-allowed; filter: none; }
    .type { display: grid; gap: 6px; margin-top: 12px; font-size: 13px; color: var(--text-2); }
    .type input { width: 100%; box-sizing: border-box; }
  `,
})
export class ConfirmDialog {
  confirm = inject(Confirm);
  private dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');
  private no = viewChild<ElementRef<HTMLButtonElement>>('no');
  /** What was typed in the type-to-confirm box of the open prompt. */
  typed = signal('');
  matches(o: ConfirmOptions): boolean { return !o.typeToConfirm || this.typed().trim().toUpperCase() === o.typeToConfirm.trim().toUpperCase(); }

  constructor() {
    effect(() => {
      const d = this.dlg().nativeElement;
      if (this.confirm.open()) {
        this.typed.set('');
        if (!d.open) d.showModal();
        queueMicrotask(() => this.no()?.nativeElement.focus()); // Cancel first: Enter does not delete by accident
      } else if (d.open) d.close();
    });
  }

  /** A click on the backdrop lands on the dialog element itself. */
  outside(e: MouseEvent): void { if (e.target === this.dlg().nativeElement) this.confirm.close(false); }
}
