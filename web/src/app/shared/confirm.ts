import { Component, ElementRef, Injectable, effect, inject, signal, viewChild } from '@angular/core';
import { Icon } from './icon';

export interface ConfirmOptions {
  title: string;
  message: string;
  /** The confirming button's text, e.g. "Delete". */
  ok: string;
  /** A destructive action: the confirming button is red. */
  danger?: boolean;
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
          </div>
          <div class="actions">
            <button #no class="btn" type="button" (click)="confirm.close(false)">Cancel</button>
            <button class="btn ok" [class.primary]="!o.danger" type="button" (click)="confirm.close(true)">{{ o.ok }}</button>
          </div>
        </div>
      }
    </dialog>
  `,
  styles: `
    dialog { padding: 0; border: 1px solid var(--border); border-radius: var(--radius); background: var(--surface-solid); color: var(--text);
             box-shadow: var(--shadow-lg); width: min(440px, calc(100vw - 32px)); }
    dialog::backdrop { background: rgba(15, 23, 42, .45); backdrop-filter: blur(2px); }
    dialog[open] { animation: pop .14s ease-out; }
    @keyframes pop { from { opacity: 0; transform: translateY(6px) scale(.98); } }
    .box { display: grid; grid-template-columns: auto 1fr; gap: 14px; padding: 20px; }
    .mark { display: grid; place-items: center; width: 38px; height: 38px; border-radius: 50%; background: var(--accent-soft); color: var(--accent-strong); }
    .danger .mark { background: var(--bad-soft, rgba(192, 38, 45, .12)); color: var(--bad); }
    h2 { margin: 2px 0 6px; font-size: 16px; }
    p { margin: 0; color: var(--text-2); font-size: 14px; line-height: 1.45; }
    .actions { grid-column: 1 / -1; display: flex; justify-content: flex-end; gap: 10px; margin-top: 6px; }
    .danger .ok { background: var(--bad); border-color: transparent; color: #fff; }
    .danger .ok:hover { color: #fff; filter: brightness(1.08); }
  `,
})
export class ConfirmDialog {
  confirm = inject(Confirm);
  private dlg = viewChild.required<ElementRef<HTMLDialogElement>>('dlg');
  private no = viewChild<ElementRef<HTMLButtonElement>>('no');

  constructor() {
    effect(() => {
      const d = this.dlg().nativeElement;
      if (this.confirm.open()) {
        if (!d.open) d.showModal();
        queueMicrotask(() => this.no()?.nativeElement.focus()); // Cancel first: Enter does not delete by accident
      } else if (d.open) d.close();
    });
  }

  /** A click on the backdrop lands on the dialog element itself. */
  outside(e: MouseEvent): void { if (e.target === this.dlg().nativeElement) this.confirm.close(false); }
}
